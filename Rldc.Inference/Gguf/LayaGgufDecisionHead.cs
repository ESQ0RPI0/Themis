using System.Numerics;

namespace Rldc.Inference.Gguf;

/// <summary>Evaluates Laya's transformer decision head from its serialized weight tensors.</summary>
internal sealed class LayaGgufDecisionHead
{
    /// <summary>Per-head query/key width used by the exported Laya decision head.</summary>
    private const int AttentionHeadWidth = 64;
    /// <summary>Number of question-type embedding rows in the model.</summary>
    private const int QuestionTypeCount = 3;
    /// <summary>Number of concatenated query, key, and value projections.</summary>
    private const int QueryKeyValueProjectionFactor = 3;
    /// <summary>Number of query and key projections before the value projection in the QKV tensor.</summary>
    private const int QueryAndKeyProjectionFactor = 2;
    /// <summary>Feed-forward expansion ratio used by each transformer layer.</summary>
    private const int FeedForwardExpansionFactor = 4;
    /// <summary>Number of output logits produced for each option marker.</summary>
    private const int ScoreLogitWidth = 1;
    /// <summary>Small variance offset that keeps layer normalization defined for near-constant vectors.</summary>
    private const float LayerNormalizationEpsilon = 1e-5f;
    /// <summary>Square-root-of-two factor in the erf-based GELU formula.</summary>
    private const float GeluSqrtTwo = 1.41421356237f;
    /// <summary>Scale coefficient in the erf approximation used by GELU.</summary>
    private const float ErfApproximationP = 0.3275911f;
    /// <summary>First polynomial coefficient in the erf approximation used by GELU.</summary>
    private const float ErfApproximationA1 = 0.254829592f;
    /// <summary>Second polynomial coefficient in the erf approximation used by GELU.</summary>
    private const float ErfApproximationA2 = -0.284496736f;
    /// <summary>Third polynomial coefficient in the erf approximation used by GELU.</summary>
    private const float ErfApproximationA3 = 1.421413741f;
    /// <summary>Fourth polynomial coefficient in the erf approximation used by GELU.</summary>
    private const float ErfApproximationA4 = -1.453152027f;
    /// <summary>Fifth polynomial coefficient in the erf approximation used by GELU.</summary>
    private const float ErfApproximationA5 = 1.061405429f;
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
            typeEmbeddings.Length != QuestionTypeCount * _hiddenSize)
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
        if (tokenEmbeddings.Count == 0 ||
            markerPositions.Count == 0 ||
            questionType < 0 ||
            questionType >= QuestionTypeCount)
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
                ScoreLogitWidth,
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
            _hiddenSize * QueryKeyValueProjectionFactor,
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
            _hiddenSize * FeedForwardExpansionFactor,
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
            _hiddenSize * FeedForwardExpansionFactor,
            cancellationToken);
        return Add(residual, feedForward);
    }

    /// <summary>Computes scaled dot-product attention independently for each transformer head.</summary>
    private float[][] SelfAttention(float[][] qkv, CancellationToken cancellationToken)
    {
        var sequenceLength = qkv.Length;
        var headSize = _hiddenSize / _attentionHeadCount;
        var result = new float[sequenceLength][];
        // Scale query-key dot products by sqrt(head width) before softmax to control their magnitude.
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

                // Subtract the row maximum before exponentiation to keep softmax numerically stable.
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
                    var valueOffset = _hiddenSize * QueryAndKeyProjectionFactor + headOffset;
                    for (var dimension = 0; dimension < headSize; dimension++)
                        output[headOffset + dimension] += weight * qkv[keyIndex][valueOffset + dimension];
                }
            }

            result[queryIndex] = output;
        }

        return result;
    }

    /// <summary>Normalizes each hidden vector, then applies its learned scale and bias.</summary>
    /// <remarks>
    /// Uses population variance across the hidden dimensions and computes
    /// <c>(value - mean) / sqrt(variance + epsilon) * scale + bias</c>.
    /// </remarks>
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
            var inverseStandardDeviation = 1f / MathF.Sqrt(variance + LayerNormalizationEpsilon);
            var normalized = new float[_hiddenSize];
            for (var index = 0; index < _hiddenSize; index++)
                normalized[index] = (values[index] - mean) * inverseStandardDeviation * scale[index] + bias[index];
            output[row] = normalized;
        }

        return output;
    }

    /// <summary>Applies a row-major affine projection to each input row.</summary>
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

    /// <summary>Calculates a vector dot product using SIMD lanes and a scalar tail.</summary>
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

    /// <summary>Adds two equally shaped row-major tensors element by element.</summary>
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

    /// <summary>Approximates GELU as x times the standard-normal cumulative distribution.</summary>
    private static float Gelu(float value)
    {
        var scaled = value / GeluSqrtTwo;
        var absolute = MathF.Abs(scaled);
        var t = 1f / (1f + ErfApproximationP * absolute);
        var error = 1f - (((((ErfApproximationA5 * t + ErfApproximationA4) * t) + ErfApproximationA3) * t
                          + ErfApproximationA2) * t + ErfApproximationA1) * t * MathF.Exp(-absolute * absolute);
        if (scaled < 0)
            error = -error;
        return 0.5f * value * (1f + error);
    }

    private float[] GetWeight(string name) =>
        _weights.TryGetValue(name, out var weights)
            ? weights
            : throw new InvalidDataException($"Laya head is missing tensor '{name}'.");
}
