using System.Numerics;

namespace Rldc.Inference.Gguf;

internal sealed class LayaGgufDecisionHead
{
    private const int AttentionHeadWidth = 64;
    private readonly IReadOnlyDictionary<string, float[]> _weights;
    private readonly int _hiddenSize;
    private readonly int _attentionHeadCount;
    private readonly int _layerCount;

    public LayaGgufDecisionHead(string safetensorsPath, int hiddenSize, int layerCount)
    {
        var tensorFile = SafeTensorFile.Load(safetensorsPath, readFloat32Tensors: true);
        _hiddenSize = hiddenSize;
        _attentionHeadCount = hiddenSize / AttentionHeadWidth;
        _layerCount = layerCount;
        _weights = tensorFile.Tensors.ToDictionary(
            item => item.Key,
            item => item.Value.Float32Values
                ?? throw new InvalidDataException($"Laya head tensor '{item.Key}' is not float32."),
            StringComparer.Ordinal);
        if (!_weights.TryGetValue("type_emb.weight", out var typeEmbeddings) ||
            typeEmbeddings.Length != 3 * _hiddenSize)
            throw new InvalidDataException("Laya head type embedding has an unsupported shape.");
    }

    public float[] Score(
        IReadOnlyList<float[]> tokenEmbeddings,
        IReadOnlyList<int> markerPositions,
        int questionType,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tokenEmbeddings);
        ArgumentNullException.ThrowIfNull(markerPositions);
        if (tokenEmbeddings.Count == 0 || markerPositions.Count == 0 || questionType is < 0 or > 2)
            throw new InvalidDataException("Laya head received an empty sequence, no options, or invalid question type.");
        if (tokenEmbeddings.Any(embedding => embedding.Length != _hiddenSize))
            throw new InvalidDataException("Laya embeddings do not match the decision head hidden size.");
        if (markerPositions.Any(position => position < 0 || position >= tokenEmbeddings.Count))
            throw new InvalidDataException("Laya option marker is outside the embeddings sequence.");

        var states = tokenEmbeddings.Select(static embedding => (float[])embedding.Clone()).ToArray();
        var typeOffset = questionType * _hiddenSize;
        var typeEmbedding = GetWeight("type_emb.weight");
        foreach (var state in states)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var dimension = 0; dimension < _hiddenSize; dimension++)
                state[dimension] += typeEmbedding[typeOffset + dimension];
        }

        for (var layer = 0; layer < _layerCount; layer++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            states = ApplyTransformerLayer(states, layer, cancellationToken);
        }

        var logits = new float[markerPositions.Count];
        for (var marker = 0; marker < markerPositions.Count; marker++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var state = LayerNorm(
                [states[markerPositions[marker]]],
                GetWeight("scorer.0.weight"),
                GetWeight("scorer.0.bias"),
                cancellationToken)[0];
            var hidden = Linear(
                [state],
                GetWeight("scorer.1.weight"),
                GetWeight("scorer.1.bias"),
                _hiddenSize,
                _hiddenSize,
                cancellationToken)[0];
            for (var dimension = 0; dimension < hidden.Length; dimension++)
                hidden[dimension] = Gelu(hidden[dimension]);
            logits[marker] = Linear(
                [hidden],
                GetWeight("scorer.3.weight"),
                GetWeight("scorer.3.bias"),
                1,
                _hiddenSize,
                cancellationToken)[0][0];
        }

        return logits;
    }

    private float[][] ApplyTransformerLayer(
        float[][] states,
        int layerIndex,
        CancellationToken cancellationToken)
    {
        var prefix = $"head.layers.{layerIndex}.";
        var normalized = LayerNorm(
            states,
            GetWeight(prefix + "norm1.weight"),
            GetWeight(prefix + "norm1.bias"),
            cancellationToken);
        var qkv = Linear(
            normalized,
            GetWeight(prefix + "self_attn.in_proj_weight"),
            GetWeight(prefix + "self_attn.in_proj_bias"),
            _hiddenSize * 3,
            _hiddenSize,
            cancellationToken);
        var attended = SelfAttention(qkv, cancellationToken);
        var projected = Linear(
            attended,
            GetWeight(prefix + "self_attn.out_proj.weight"),
            GetWeight(prefix + "self_attn.out_proj.bias"),
            _hiddenSize,
            _hiddenSize,
            cancellationToken);

        var residual = Add(states, projected);
        normalized = LayerNorm(
            residual,
            GetWeight(prefix + "norm2.weight"),
            GetWeight(prefix + "norm2.bias"),
            cancellationToken);
        var feedForward = Linear(
            normalized,
            GetWeight(prefix + "linear1.weight"),
            GetWeight(prefix + "linear1.bias"),
            _hiddenSize * 4,
            _hiddenSize,
            cancellationToken);
        for (var row = 0; row < feedForward.Length; row++)
        {
            var hidden = feedForward[row];
            for (var index = 0; index < hidden.Length; index++)
                hidden[index] = Math.Max(0, hidden[index]);
        }

        feedForward = Linear(
            feedForward,
            GetWeight(prefix + "linear2.weight"),
            GetWeight(prefix + "linear2.bias"),
            _hiddenSize,
            _hiddenSize * 4,
            cancellationToken);
        return Add(residual, feedForward);
    }

    private float[][] SelfAttention(float[][] qkv, CancellationToken cancellationToken)
    {
        var sequenceLength = qkv.Length;
        var headSize = _hiddenSize / _attentionHeadCount;
        var result = new float[sequenceLength][];
        var scale = 1f / MathF.Sqrt(headSize);
        for (var queryIndex = 0; queryIndex < sequenceLength; queryIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var output = new float[_hiddenSize];
            for (var head = 0; head < _attentionHeadCount; head++)
            {
                var headOffset = head * headSize;
                var scores = new float[sequenceLength];
                var maximum = float.NegativeInfinity;
                for (var keyIndex = 0; keyIndex < sequenceLength; keyIndex++)
                {
                    var query = qkv[queryIndex].AsSpan(headOffset, headSize);
                    var key = qkv[keyIndex].AsSpan(_hiddenSize + headOffset, headSize);
                    var score = DotProduct(query, key) * scale;
                    scores[keyIndex] = score;
                    maximum = Math.Max(maximum, score);
                }

                var sum = 0f;
                for (var keyIndex = 0; keyIndex < sequenceLength; keyIndex++)
                {
                    scores[keyIndex] = MathF.Exp(scores[keyIndex] - maximum);
                    sum += scores[keyIndex];
                }

                var denominator = Math.Max(sum, float.Epsilon);
                for (var keyIndex = 0; keyIndex < sequenceLength; keyIndex++)
                {
                    var weight = scores[keyIndex] / denominator;
                    var valueOffset = _hiddenSize * 2 + headOffset;
                    for (var dimension = 0; dimension < headSize; dimension++)
                        output[headOffset + dimension] += weight * qkv[keyIndex][valueOffset + dimension];
                }
            }

            result[queryIndex] = output;
        }

        return result;
    }

    private float[][] LayerNorm(
        float[][] input,
        float[] scale,
        float[] bias,
        CancellationToken cancellationToken)
    {
        var output = new float[input.Length][];
        for (var row = 0; row < input.Length; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = input[row];
            var mean = 0f;
            for (var index = 0; index < _hiddenSize; index++)
                mean += values[index];
            mean /= _hiddenSize;
            var variance = 0f;
            for (var index = 0; index < _hiddenSize; index++)
            {
                var difference = values[index] - mean;
                variance += difference * difference;
            }
            variance /= _hiddenSize;
            var inverseStandardDeviation = 1f / MathF.Sqrt(variance + 1e-5f);
            var normalized = new float[_hiddenSize];
            for (var index = 0; index < _hiddenSize; index++)
                normalized[index] = (values[index] - mean) * inverseStandardDeviation * scale[index] + bias[index];
            output[row] = normalized;
        }

        return output;
    }

    private static float[][] Linear(
        float[][] input,
        float[] weights,
        float[] bias,
        int outputSize,
        int inputSize,
        CancellationToken cancellationToken)
    {
        var output = new float[input.Length][];
        for (var row = 0; row < input.Length; row++)
            output[row] = new float[outputSize];
        Parallel.For(
            0,
            outputSize,
            new ParallelOptions { CancellationToken = cancellationToken },
            outputIndex =>
            {
                var weightOffset = outputIndex * inputSize;
                var weightRow = weights.AsSpan(weightOffset, inputSize);
                for (var row = 0; row < input.Length; row++)
                    output[row][outputIndex] = DotProduct(input[row], weightRow) + bias[outputIndex];
            });
        return output;
    }

    private static float DotProduct(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        var vectorWidth = Vector<float>.Count;
        var index = 0;
        var sum = Vector<float>.Zero;
        for (; index <= left.Length - vectorWidth; index += vectorWidth)
            sum += new Vector<float>(left.Slice(index, vectorWidth)) *
                   new Vector<float>(right.Slice(index, vectorWidth));
        var total = Vector.Sum(sum);
        for (; index < left.Length; index++)
            total += left[index] * right[index];
        return total;
    }

    private static float[][] Add(float[][] left, float[][] right)
    {
        var result = new float[left.Length][];
        for (var row = 0; row < left.Length; row++)
        {
            var values = new float[left[row].Length];
            for (var dimension = 0; dimension < values.Length; dimension++)
                values[dimension] = left[row][dimension] + right[row][dimension];
            result[row] = values;
        }

        return result;
    }

    private static float Gelu(float value)
    {
        var scaled = value / MathF.Sqrt(2f);
        var absolute = MathF.Abs(scaled);
        var t = 1f / (1f + 0.3275911f * absolute);
        var error = 1f - (((((1.061405429f * t - 1.453152027f) * t) + 1.421413741f) * t
                          - 0.284496736f) * t + 0.254829592f) * t * MathF.Exp(-absolute * absolute);
        if (scaled < 0)
            error = -error;
        return 0.5f * value * (1f + error);
    }

    private float[] GetWeight(string name) =>
        _weights.TryGetValue(name, out var weights)
            ? weights
            : throw new InvalidDataException($"Laya head is missing tensor '{name}'.");
}
