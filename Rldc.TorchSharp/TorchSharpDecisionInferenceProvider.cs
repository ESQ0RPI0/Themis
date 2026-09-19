using System.Collections;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.ML.Tokenizers;
using Rldc.Common;
using Rldc.Core;
using static TorchSharp.torch;
using TorchJitModule = TorchSharp.torch.jit.ScriptModule;
using TorchTensor = TorchSharp.torch.Tensor;

namespace Rldc.TorchSharp;

/// <summary>Runs typed decisions against a validated converted TorchScript bundle.</summary>
public sealed class TorchSharpDecisionInferenceProvider : IDecisionInferenceProvider, IDisposable
{
    private readonly TorchSharpArtifactBundle _bundle;
    private readonly TorchJitModule _module;
    private readonly BpeTokenizer _tokenizer;
    private bool _disposed;

    /// <summary>Loads a converted TorchScript model bundle and its BPE tokenizer.</summary>
    /// <param name="bundlePath">Path to a bundle directory containing <c>manifest.json</c>.</param>
    public TorchSharpDecisionInferenceProvider(string bundlePath)
        : this(new TorchSharpArtifactBundleLoader().Load(bundlePath))
    {
    }

    /// <summary>Loads TorchScript and tokenizer resources from a validated bundle.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    public TorchSharpDecisionInferenceProvider(TorchSharpArtifactBundle bundle)
    {
        _bundle = bundle ?? throw new ArgumentNullException(nameof(bundle));
        try
        {
            _module = jit.load(_bundle.GetArtifactPath(_bundle.Manifest.ScriptedModelFile));
            _tokenizer = CreateTokenizer(_bundle.GetArtifactPath(_bundle.Manifest.TokenizerFile));
        }
        catch (Exception exception) when (exception is not InvalidDataException and not NotSupportedException)
        {
            _bundle.Dispose();
            throw new InvalidDataException(
                $"TorchScript bundle '{_bundle.RootPath}' could not be loaded by TorchSharp.",
                exception);
        }
    }

    /// <summary>Gets the validated model identifier.</summary>
    public string ModelId => _bundle.Manifest.ModelId;

    /// <summary>Runs tokenization, TorchScript inference, and typed answer mapping.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="model">Model identifier requested by the router.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The typed decision response produced by the scripted model.</returns>
    public Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        cancellationToken.ThrowIfCancellationRequested();
        if (!model.Equals(ModelId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Model '{model}' does not match bundle modelId '{ModelId}'.");
        ValidateTypedRequest(request);

        var texts = request.Questions
            .Select(question => $"{request.State}\n{question.Value.Instructions}")
            .ToArray();
        var inputIds = texts.Select(Tokenize).ToArray();
        var sequenceLength = _bundle.Manifest.ScriptedModelContract.SequenceLength;
        var ids = new long[texts.Length * sequenceLength];
        var masks = new long[ids.Length];
        for (var row = 0; row < inputIds.Length; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tokens = inputIds[row].Take(sequenceLength).ToArray();
            for (var column = 0; column < tokens.Length; column++)
            {
                ids[row * sequenceLength + column] = tokens[column];
                masks[row * sequenceLength + column] = 1;
            }
        }

        using var tokenTensor = tensor(ids, new long[] { texts.Length, sequenceLength }, ScalarType.Int64);
        using var maskTensor = tensor(masks, new long[] { texts.Length, sequenceLength }, ScalarType.Int64);
        using var tokenTypeTensor = _bundle.Manifest.ScriptedModelContract.TokenTypeIdsInput is null
            ? null
            : tensor(new long[ids.Length], new long[] { texts.Length, sequenceLength }, ScalarType.Int64);
        using var guard = no_grad();
        var inputs = _bundle.Manifest.ScriptedModelContract.TokenTypeIdsInput is null
            ? new object[] { tokenTensor, maskTensor }
            : [tokenTensor, maskTensor, tokenTypeTensor!];
        var output = _module.call(inputs);
        var logits = ExtractTensors(output);
        if (logits.Count < 3)
            throw new InvalidDataException("TorchScript output must contain choice, score, and noul logits in contract order.");

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        var questionIds = request.Questions.Keys.ToArray();
        for (var index = 0; index < questionIds.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var question = request.Questions[questionIds[index]];
            answers[questionIds[index]] = CreateAnswer(
                question,
                logits,
                index,
                questionIds[index]);
        }

        return Task.FromResult(new DecisionResponse(
            answers,
            ModelId,
            new(ids.Length, request.Questions.Count)));
    }

    /// <summary>Releases TorchScript, tokenizer, and bundle resources.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _module.Dispose();
        _bundle.Dispose();
        _disposed = true;
    }

    private long[] Tokenize(string text)
    {
        var encoded = _tokenizer.EncodeToIds(text, false, false);
        return encoded.ToArray().Select(static id => (long)id).ToArray();
    }

    private static BpeTokenizer CreateTokenizer(string tokenizerPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(tokenizerPath));
        var model = document.RootElement.GetProperty("model");
        var vocabulary = model.GetProperty("vocab").GetRawText();
        var merges = model.GetProperty("merges").GetRawText();
        using var vocabularyStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(vocabulary));
        using var mergesStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(merges));
        return BpeTokenizer.Create(vocabularyStream, mergesStream);
    }

    private static IReadOnlyList<TorchTensor> ExtractTensors(object output)
    {
        if (output is TorchTensor tensor)
            return [tensor];
        if (output is IEnumerable enumerable)
        {
            var tensors = enumerable.Cast<object>()
                .SelectMany(ExtractTensors)
                .ToArray();
            if (tensors.Length > 0)
                return tensors;
        }
        if (output is ITuple tuple)
        {
            var tensors = Enumerable.Range(0, tuple.Length)
                .SelectMany(index => tuple[index] is null ? [] : ExtractTensors(tuple[index]!))
                .ToArray();
            if (tensors.Length > 0)
                return tensors;
        }
        throw new InvalidDataException($"Unsupported TorchScript output type '{output.GetType().FullName}'.");
    }

    private static DecisionAnswer CreateAnswer(
        QuestionDefinition question,
        IReadOnlyList<TorchTensor> logits,
        int row,
        string questionId)
    {
        return question.Type switch
        {
            QuestionType.Choice => CreateChoice(question, logits[0], row),
            QuestionType.Score => CreateScore(question, logits[1], row),
            QuestionType.Noul => CreateNoul(logits[2], row),
            _ => throw new InvalidDataException($"Question '{questionId}' has unsupported type '{question.Type}'.")
        };
    }

    private static ChoiceAnswer CreateChoice(QuestionDefinition question, TorchTensor tensor, int row)
    {
        var values = ReadRow(tensor, row);
        var labels = ExtractLabels(question.Criteria);
        if (values.Length != labels.Count)
            throw new InvalidDataException($"Choice logits contain {values.Length} values; criteria declares {labels.Count} labels.");
        var probabilities = Softmax(values).Select((value, index) => (labels[index], value))
            .ToDictionary(item => item.Item1, item => item.value, StringComparer.Ordinal);
        var selected = probabilities.MaxBy(item => item.Value).Key;
        return new ChoiceAnswer(selected, probabilities, probabilities[selected]);
    }

    private static ScoreAnswer CreateScore(QuestionDefinition question, TorchTensor tensor, int row)
    {
        var values = ReadRow(tensor, row);
        var legend = ExtractLabels(question.Criteria).ToArray();
        if (values.Length != legend.Length)
            throw new InvalidDataException($"Score logits contain {values.Length} values; criteria declares {legend.Length} labels.");
        var probabilities = Softmax(values).Select((value, index) => (legend[index], value))
            .ToDictionary(item => item.Item1, item => item.value, StringComparer.Ordinal);
        var selected = probabilities.MaxBy(item => item.Value).Key;
        var score = Array.IndexOf(legend, selected);
        var expected = probabilities.Sum(item => item.Value * Array.IndexOf(legend, item.Key));
        return new ScoreAnswer(score, expected, probabilities, legend, probabilities[selected]);
    }

    private static NoulAnswer CreateNoul(TorchTensor tensor, int row)
    {
        var values = ReadRow(tensor, row);
        if (values.Length != 1)
            throw new InvalidDataException($"Noul logits must contain one value per row; found {values.Length}.");
        var probability = 1d / (1d + Math.Exp(-values[0]));
        return new NoulAnswer(probability, probability, Math.Max(probability, 1d - probability));
    }

    private static float[] ReadRow(TorchTensor tensor, int row)
    {
        var shape = tensor.shape;
        if (shape.Length == 1)
            return tensor.data<float>().ToArray();
        if (shape.Length != 2 || row >= shape[0])
            throw new InvalidDataException($"Expected rank-one or rank-two logits tensor, received shape [{string.Join(", ", shape)}].");
        using var rowTensor = tensor[row];
        return rowTensor.data<float>().ToArray();
    }

    private static double[] Softmax(IReadOnlyList<float> values)
    {
        var maximum = values.Max();
        var exponentials = values.Select(value => Math.Exp(value - maximum)).ToArray();
        var total = exponentials.Sum();
        return exponentials.Select(value => value / total).ToArray();
    }

    private void ValidateTypedRequest(DecisionRequest request)
    {
        foreach (var (id, question) in request.Questions)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new InvalidDataException("Decision question identifiers cannot be empty.");
            var head = question.Type switch
            {
                QuestionType.Choice => "choice",
                QuestionType.Score => "score",
                QuestionType.Noul => "noul",
                _ => throw new InvalidDataException($"Question '{id}' has unsupported type '{question.Type}'.")
            };
            if (!_bundle.Manifest.OutputShapes.ContainsKey(head))
                throw new InvalidDataException($"Bundle does not declare the required '{head}' output shape for question '{id}'.");
        }
    }

    private static IReadOnlyList<string> ExtractLabels(JsonElement criteria)
    {
        return criteria.ValueKind switch
        {
            JsonValueKind.Object => criteria.EnumerateObject().Select(property => property.Name).ToArray(),
            JsonValueKind.Array => criteria.EnumerateArray().Select(value => value.GetString() ?? value.ToString()).ToArray(),
            _ => throw new InvalidDataException("Typed decision criteria must declare labels.")
        };
    }
}
