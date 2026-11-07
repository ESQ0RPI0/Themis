using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Core.Configuration;
using Themis.Inference.Artifacts;
using Themis.Inference.Decisions;
using Themis.Inference.Onnx;
using Themis.Inference.Tokenizers;
using System.Diagnostics;
using Themis.Common.Exceptions;

namespace Themis.Inference.Providers;

/// <summary>Runs themis against a validated ONNX model bundle.</summary>
/// <remarks>
/// The provider owns its artifact bundle and delegates session lifecycle and execution to a session executor.
/// Transformers sequence-classification is a private contract path that shares the ONNX runtime and BPE components.
/// </remarks>
public sealed class OnnxDecisionInferenceProvider :
    IDecisionInferenceProvider,
    IDecisionInferenceBatchInitializer,
    IDisposable
{
    private static readonly ActivitySource DiagnosticActivities = new("Themis.Inference.Onnx");
    private readonly InferenceArtifactBundle _bundle;
    private readonly OnnxInferenceSessionExecutor _sessionExecutor;
    private readonly ILogger<OnnxDecisionInferenceProvider> _logger;
    private readonly object _lifecycleLock = new();
    private readonly BpeTokenizer? _tokenizer;
    private readonly ThemisRlcdTokenizer? _rlcdTokenizer;
    private readonly RlcdInputOptions _rlcdInputOptions;

    private int _activeInferenceCount;
    private bool _disposeStarted;
    private bool _disposed;

    /// <summary>Gets the model identifier declared by the loaded bundle.</summary>
    public string ModelId => _bundle.Manifest.ModelId;

    /// <summary>Initializes an ONNX provider using the default ONNX Runtime setup.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    public OnnxDecisionInferenceProvider(InferenceArtifactBundle bundle, RunOptions runOptions)
        : this(bundle, runOptions, new OnnxInferenceRuntimeInitializer(), null, null, null)
    {
    }

    /// <summary>Initializes an ONNX provider with a selected runtime initializer.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the session is created.</param>
    public OnnxDecisionInferenceProvider(
        InferenceArtifactBundle bundle,
        RunOptions runOptions,
        IInferenceRuntimeInitializer runtimeInitializer)
        : this(bundle, runOptions, runtimeInitializer, null, null, null)
    {
    }

    /// <summary>Initializes an ONNX provider and creates category-specific loggers from the supplied factory.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the session is created.</param>
    /// <param name="loggerFactory">Optional factory used to create provider and session loggers.</param>
    public OnnxDecisionInferenceProvider(
        InferenceArtifactBundle bundle,
        RunOptions runOptions,
        IInferenceRuntimeInitializer runtimeInitializer,
        ILoggerFactory? loggerFactory)
        : this(bundle, runOptions, runtimeInitializer, loggerFactory, null, null)
    {
    }

    /// <summary>Initializes an ONNX provider with additional execution-provider policies.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the session is created.</param>
    /// <param name="loggerFactory">Optional factory used to create provider and session loggers.</param>
    /// <param name="executionProviderPolicies">Optional provider-specific selection, session, and run policies.</param>
    public OnnxDecisionInferenceProvider(
        InferenceArtifactBundle bundle,
        RunOptions runOptions,
        IInferenceRuntimeInitializer runtimeInitializer,
        ILoggerFactory? loggerFactory,
        IEnumerable<IOnnxExecutionProviderPolicy>? executionProviderPolicies)
        : this(bundle, runOptions, runtimeInitializer, loggerFactory, executionProviderPolicies, null)
    {
    }

    /// <summary>Initializes an ONNX provider with additional execution-provider policies.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the session is created.</param>
    /// <param name="loggerFactory">Optional factory used to create provider and session loggers.</param>
    /// <param name="executionProviderPolicies">Optional provider-specific selection, session, and run policies.</param>
    /// <param name="rlcdInputOptions">Optional token-budget policy for RLCD input preprocessing.</param>
    /// <param name="providerConfiguration">Optional provider-specific artifact path overrides.</param>
    public OnnxDecisionInferenceProvider(
        InferenceArtifactBundle bundle,
        RunOptions runOptions,
        IInferenceRuntimeInitializer runtimeInitializer,
        ILoggerFactory? loggerFactory,
        IEnumerable<IOnnxExecutionProviderPolicy>? executionProviderPolicies,
        RlcdInputOptions? rlcdInputOptions,
        ThemisProviderConfiguration? providerConfiguration = null)
    {
        _bundle = bundle ?? throw new ArgumentNullException(nameof(bundle));
        _rlcdInputOptions = rlcdInputOptions ?? new RlcdInputOptions();
        _logger = loggerFactory?.CreateLogger<OnnxDecisionInferenceProvider>()
            ?? NullLogger<OnnxDecisionInferenceProvider>.Instance;
        if (!_bundle.Manifest.Runtime.Equals("onnx", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("OnnxDecisionInferenceProvider requires an onnx manifest runtime.");
        ArgumentNullException.ThrowIfNull(runOptions);
        ArgumentNullException.ThrowIfNull(runtimeInitializer);
        var runtimeConfiguration = runtimeInitializer.Configuration
            ?? throw new ThemisException("The inference runtime returned a null configuration.");
        if (runtimeConfiguration.ProfileFilePrefix is { } profileFilePrefix)
            ArgumentException.ThrowIfNullOrWhiteSpace(profileFilePrefix, nameof(profileFilePrefix));

        try
        {
            var rlcdModelContract = GetRlcdModelContract();
            if (rlcdModelContract is not null)
                _rlcdInputOptions.ValidateForSequenceLength(rlcdModelContract.SequenceLength);

            var tokenizerPath = ResolveArtifactPath(
                _bundle,
                _bundle.Manifest.TokenizerFile,
                providerConfiguration,
                "tokenizerFile");
            var modelPath = ResolveArtifactPath(
                _bundle,
                _bundle.Manifest.OnnxModelFile!,
                providerConfiguration,
                "onnxModelFile");
            var freeDimensionOverrides = rlcdModelContract is { SupportsQuestionBatching: false }
                ? new Dictionary<string, long>(StringComparer.Ordinal)
                {
                    ["batch_size"] = 1
                }
                : null;
            if (IsRlcdContract(_bundle.Manifest.RlcdContractType ?? _bundle.Manifest.ContractType))
            {
                _tokenizer = null;
                _rlcdTokenizer = ThemisRlcdTokenizer.Load(tokenizerPath);
            }
            else
            {
                _tokenizer = BpeTokenizerLoader.Load(tokenizerPath);
                _rlcdTokenizer = null;
            }

            _sessionExecutor = new OnnxInferenceSessionExecutor(
                modelPath,
                runOptions,
                runtimeInitializer,
                runtimeConfiguration,
                freeDimensionOverrides,
                ModelId,
                loggerFactory?.CreateLogger<OnnxInferenceSessionExecutor>()
                    ?? NullLogger<OnnxInferenceSessionExecutor>.Instance,
                executionProviderPolicies);
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Loaded ONNX inference bundle {ModelId} with contract {ContractType}",
                    ModelId,
                    _bundle.Manifest.ContractType);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to load ONNX inference bundle {ModelId}",
                _bundle.Manifest.ModelId);
            runOptions.Dispose();
            _bundle.Dispose();

            if (exception is InvalidDataException or NotSupportedException or ThemisConfigurationException)
                throw;
            throw new InvalidDataException(
                $"ONNX model bundle '{_bundle.RootPath}' could not be loaded.",
                exception);
        }
    }

    /// <summary>Runs ONNX inference and maps typed logits to decision answers.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="model">Model identifier requested by the router.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The typed decision response produced by the ONNX model.</returns>
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        BeginInference();
        try
        {
            var response = await InferCoreAsync(request, model, cancellationToken).ConfigureAwait(false);
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "ONNX inference completed for {ModelId} with {QuestionCount} questions, {InputTokens} input tokens, and {LatencyMilliseconds} ms",
                    model,
                    request.Questions.Count,
                    response.Usage.InputTokens,
                    response.Usage.LatencyMilliseconds);
            return response;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "ONNX inference failed for {ModelId} with {QuestionCount} questions",
                model,
                request.Questions.Count);
            throw;
        }
        finally
        {
            EndInference();
        }
    }

    /// <inheritdoc />
    public async Task PrepareBatchAsync(
        IReadOnlyList<string> models,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(models);
        if (models.Count == 0 ||
            !models.Any(model => ModelId.Equals(model, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        BeginInference();
        try
        {
            await _sessionExecutor.EnsureSessionAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            EndInference();
        }
    }

    private async Task<DecisionResponse> InferCoreAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        using var activity = DiagnosticActivities.StartActivity("Inference");
        activity?.SetTag("model", model);
        activity?.SetTag("question_count", request.Questions.Count);

        cancellationToken.ThrowIfCancellationRequested();
        if (!model.Equals(_bundle.Manifest.ModelId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Model '{model}' does not match bundle modelId '{_bundle.Manifest.ModelId}'.");

        var session = await _sessionExecutor.EnsureSessionAsync(cancellationToken).ConfigureAwait(false);
        var stopwatch = Stopwatch.StartNew();
        if (IsRlcdContract(_bundle.Manifest.RlcdContractType ?? _bundle.Manifest.ContractType))
            return WithLatency(await InferRlcdAsync(request, session, cancellationToken), stopwatch);

        if (_bundle.Manifest.ContractType.Equals("transformers-sequence-classification-v1", StringComparison.OrdinalIgnoreCase))
            return WithLatency(await InferTransformersAsync(request, session, cancellationToken), stopwatch);

        var contract = _bundle.Manifest.TypedHeadsModelContract
            ?? throw new InvalidDataException("Typed-head ONNX manifests require typedHeadsModelContract.");
        var tokenizer = _tokenizer
            ?? throw new InvalidDataException("Typed-head ONNX tokenizer was not initialized.");
        var batch = BpeOnnxInputBuilder.CreateBatch(
            request,
            contract.SequenceLength,
            tokenizer,
            contract.TokenTypeIdsInput is not null,
            cancellationToken);
        var inputShape = batch.Shape;
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor(
                contract.TokenIdsInput,
                new DenseTensor<long>(batch.TokenIds, inputShape)),
            NamedOnnxValue.CreateFromTensor(
                contract.AttentionMaskInput,
                new DenseTensor<long>(batch.AttentionMask, inputShape))
        };
        if (contract.TokenTypeIdsInput is not null)
        {
            inputs.Add(NamedOnnxValue.CreateFromTensor(
                contract.TokenTypeIdsInput,
                new DenseTensor<long>(
                    batch.TokenTypeIds ?? throw new InvalidDataException("Token type IDs were not initialized."),
                    inputShape)));
        }

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        using (var results = await _sessionExecutor.RunAndCollectAsync(
                   session,
                   inputs,
                   cancellationToken).ConfigureAwait(false))
        {
            var choice = OnnxTensorOutputReader.ReadOutput(results, contract.ChoiceLogitsOutput);
            var score = OnnxTensorOutputReader.ReadOutput(results, contract.ScoreLogitsOutput);
            var noul = OnnxTensorOutputReader.ReadOutput(results, contract.NoulLogitsOutput);

            answers = DecisionAnswerMapper.MapTypedHeads(request, choice, score, noul);
        }

        return WithLatency(new DecisionResponse(
            answers,
            _bundle.Manifest.ModelId,
            new(batch.InputTokens, request.Questions.Count)), stopwatch);
    }

    private static DecisionResponse WithLatency(DecisionResponse response, Stopwatch stopwatch)
    {
        stopwatch.Stop();
        return response with
        {
            Usage = response.Usage with { LatencyMilliseconds = stopwatch.Elapsed.TotalMilliseconds }
        };
    }

    /// <summary>Runs asynchronous inference for a Transformers sequence-classification contract.</summary>
    private async ValueTask<DecisionResponse> InferTransformersAsync(
        DecisionRequest request,
        InferenceSession session,
        CancellationToken cancellationToken)
    {
        var contract = _bundle.Manifest.TransformersModelContract
            ?? throw new InvalidDataException("Transformers ONNX manifests require transformersModelContract.");
        var tokenizer = _tokenizer
            ?? throw new InvalidDataException("Transformers ONNX tokenizer was not initialized.");
        var batch = BpeOnnxInputBuilder.CreateBatch(
            request,
            contract.SequenceLength,
            tokenizer,
            contract.TokenTypeIdsInput is not null,
            cancellationToken);

        var inputShape = new long[] { batch.Shape[0], batch.Shape[1] };
        using var tokenIds = OrtValue.CreateTensorValueFromMemory(batch.TokenIds, inputShape);
        using var attentionMask = OrtValue.CreateTensorValueFromMemory(batch.AttentionMask, inputShape);
        using var tokenTypeIds = batch.TokenTypeIds is null
            ? null
            : OrtValue.CreateTensorValueFromMemory(batch.TokenTypeIds, inputShape);
        var inputNames = new List<string>
        {
            contract.TokenIdsInput,
            contract.AttentionMaskInput
        };
        var inputValues = new List<OrtValue>
        {
            tokenIds,
            attentionMask
        };
        if (contract.TokenTypeIdsInput is not null)
        {
            var tokenTypeIdsValue = tokenTypeIds
                ?? throw new InvalidDataException("Token type IDs were not initialized.");
            inputNames.Add(contract.TokenTypeIdsInput);
            inputValues.Add(tokenTypeIdsValue);
        }

        var outputMetadata = session.OutputMetadata[contract.LogitsOutput];
        if (!outputMetadata.IsTensor || outputMetadata.Dimensions.Length != 2)
            throw new InvalidDataException($"ONNX output '{contract.LogitsOutput}' must be a rank-2 tensor.");
        var outputWidth = outputMetadata.Dimensions[1] > 0
            ? outputMetadata.Dimensions[1]
            : contract.LabelCount;
        var outputShape = new long[] { batch.Shape[0], outputWidth };
        using var output = OrtValue.CreateAllocatedTensorValue(
            OrtAllocator.DefaultInstance,
            outputMetadata.ElementDataType,
            outputShape);

        await _sessionExecutor.RunIntoOutputValuesAsync(
            session,
            inputNames,
            inputValues,
            [contract.LogitsOutput],
            [output],
            cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var logits = OnnxTensorOutputReader.ReadOrtOutput(
            output,
            contract.LogitsOutput,
            outputShape,
            outputMetadata.ElementDataType);
        var answers = DecisionAnswerMapper.MapSequenceClassification(request, logits);

        return new DecisionResponse(
            answers,
            _bundle.Manifest.ModelId,
            new(batch.InputTokens, request.Questions.Count));
    }

    /// <summary>Runs inference for the RLCD typed-decision contract.</summary>
    /// <remarks>The ONNX session uses preallocated OrtValue inputs and output. DirectML runs use a serialized synchronous invocation.</remarks>
    private async ValueTask<DecisionResponse> InferRlcdAsync(
        DecisionRequest request,
        InferenceSession session,
        CancellationToken cancellationToken)
    {
        if (request.Questions.Count == 1 ||
            ShouldBatchRlcdQuestions(
                GetRlcdModelContract()
                    ?? throw new InvalidDataException("RLCD ONNX manifests require an rlcdModelContract.")))
            return await InferRlcdBatchAsync(request, session, cancellationToken).ConfigureAwait(false);

        // Keep the request sequential unless the RLCD artifact declares validated question batching.
        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        var inputTokens = 0;
        foreach (var (questionId, question) in request.Questions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var singleQuestionRequest = request with
            {
                Questions = new Dictionary<string, QuestionDefinition>(StringComparer.Ordinal)
                {
                    [questionId] = question
                }
            };
            var response = await InferRlcdBatchAsync(
                singleQuestionRequest,
                session,
                cancellationToken).ConfigureAwait(false);
            answers.Add(questionId, response.Answers[questionId]);
            inputTokens += response.Usage.InputTokens;
        }

        return new DecisionResponse(
            answers,
            _bundle.Manifest.ModelId,
            new(inputTokens, request.Questions.Count));
    }

    internal static bool ShouldBatchRlcdQuestions(RlcdOnnxModelContract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        return contract.SupportsQuestionBatching;
    }

    private async ValueTask<DecisionResponse> InferRlcdBatchAsync(
        DecisionRequest request,
        InferenceSession session,
        CancellationToken cancellationToken)
    {
        var contract = GetRlcdModelContract()
            ?? throw new InvalidDataException("RLCD ONNX manifests require an rlcdModelContract.");
        var tokenizer = _rlcdTokenizer
            ?? throw new InvalidDataException("RLCD ONNX tokenizer was not initialized.");
        var batch = RlcdOnnxInputBuilder.CreateBatch(request, contract, tokenizer, _rlcdInputOptions, cancellationToken);
        using var tokenIds = OrtValue.CreateTensorValueFromMemory(batch.Ids, batch.InputShape);
        using var attentionMask = OrtValue.CreateTensorValueFromMemory(batch.Attention, batch.InputShape);
        using var markerPositionsValue = OrtValue.CreateTensorValueFromMemory(batch.MarkerPositions, batch.MarkerShape);
        using var markerMaskValue = OrtValue.CreateTensorValueFromMemory(batch.MarkerMask, batch.MarkerShape);
        using var questionTypes = OrtValue.CreateTensorValueFromMemory(batch.QuestionTypes, [request.Questions.Count]);
        var inputNames = new[]
        {
            contract.TokenIdsInput,
            contract.AttentionMaskInput,
            contract.MarkerPositionsInput,
            contract.MarkerMaskInput,
            contract.QuestionTypeInput
        };
        var inputValues = new[]
        {
            tokenIds,
            attentionMask,
            markerPositionsValue,
            markerMaskValue,
            questionTypes
        };
        var outputMetadata = session.OutputMetadata[contract.DecisionLogitsOutput];
        if (!outputMetadata.IsTensor || outputMetadata.Dimensions.Length != 2)
            throw new InvalidDataException($"ONNX output '{contract.DecisionLogitsOutput}' must be a rank-2 tensor.");
        // MaxOptions limits request cardinality; the exported graph can emit a wider padded logits tensor.
        var outputShape = new long[]
        {
            request.Questions.Count,
            outputMetadata.Dimensions[1] > 0 ? outputMetadata.Dimensions[1] : contract.MaxOptions
        };
        using var output = OrtValue.CreateAllocatedTensorValue(
            OrtAllocator.DefaultInstance,
            outputMetadata.ElementDataType,
            outputShape);
        // Older bundles can omit a separate action head or map both heads to the same output.
        var actionOutputMetadata = !contract.ActionLogitsOutput.Equals(
                                       contract.DecisionLogitsOutput,
                                       StringComparison.Ordinal) &&
                                   session.OutputMetadata.TryGetValue(
                                       contract.ActionLogitsOutput,
                                       out var declaredActionOutput)
            ? declaredActionOutput
            : null;
        if (actionOutputMetadata is not null &&
            (!actionOutputMetadata.IsTensor ||
             actionOutputMetadata.Dimensions.Length != 2 ||
             actionOutputMetadata.Dimensions[1] > 0 && actionOutputMetadata.Dimensions[1] != 2))
        {
            throw new InvalidDataException(
                $"ONNX action output '{contract.ActionLogitsOutput}' must be a rank-2 tensor with two logits.");
        }

        long[]? actionOutputShape = null;
        OrtValue? actionOutputValue = null;
        if (actionOutputMetadata is { } actionMetadata)
        {
            actionOutputShape =
            [
                request.Questions.Count,
                actionMetadata.Dimensions[1] > 0 ? actionMetadata.Dimensions[1] : 2
            ];
            actionOutputValue = OrtValue.CreateAllocatedTensorValue(
                OrtAllocator.DefaultInstance,
                actionMetadata.ElementDataType,
                actionOutputShape);
        }

        using var actionOutput = actionOutputValue;
        IReadOnlyCollection<string> outputNames = actionOutput is null
            ? [contract.DecisionLogitsOutput]
            : [contract.DecisionLogitsOutput, contract.ActionLogitsOutput];
        IReadOnlyCollection<OrtValue> outputValues = actionOutput is null
            ? [output]
            : [output, actionOutput];

        await _sessionExecutor.RunIntoOutputValuesAsync(
            session,
            inputNames,
            inputValues,
            outputNames,
            outputValues,
            cancellationToken).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        var logits = OnnxTensorOutputReader.ReadOrtOutput(
            output,
            contract.DecisionLogitsOutput,
            outputShape,
            outputMetadata.ElementDataType);
        float[][]? actionLogits = null;
        if (actionOutput is not null)
        {
            var metadata = actionOutputMetadata
                ?? throw new InvalidDataException("ONNX action output metadata was not initialized.");
            var shape = actionOutputShape
                ?? throw new InvalidDataException("ONNX action output shape was not initialized.");
            actionLogits = OnnxTensorOutputReader.ReadOrtOutput(
                actionOutput,
                contract.ActionLogitsOutput,
                shape,
                metadata.ElementDataType);
        }

        var answers = DecisionAnswerMapper.MapRlcd(
            request,
            logits,
            contract.Temperature,
            contract.TemperatureByOptions,
            actionLogits);

        return new DecisionResponse(
            answers,
            _bundle.Manifest.ModelId,
            new(batch.InputTokens, request.Questions.Count));
    }

    /// <summary>Releases the ONNX session, run options, tokenizer, and bundle.</summary>
    public void Dispose()
    {
        using var activity = DiagnosticActivities.StartActivity("Session.Dispose");
        lock (_lifecycleLock)
        {
            if (_disposed)
                return;
            if (_disposeStarted)
            {
                while (!_disposed)
                    Monitor.Wait(_lifecycleLock);
                return;
            }

            _disposeStarted = true;
            activity?.SetTag("active_inferences", _activeInferenceCount);
            while (_activeInferenceCount > 0)
                Monitor.Wait(_lifecycleLock);
        }

        activity?.SetTag("session_created", _sessionExecutor.HasSession);
        activity?.SetTag("execution_provider", _sessionExecutor.ExecutionProviderName);
        try
        {
            try
            {
                _sessionExecutor.Dispose();
            }
            finally
            {
                _bundle.Dispose();
            }
        }
        finally
        {
            lock (_lifecycleLock)
            {
                _disposed = true;
                Monitor.PulseAll(_lifecycleLock);
            }
        }
    }

    private void BeginInference()
    {
        lock (_lifecycleLock)
        {
            ObjectDisposedException.ThrowIf(_disposeStarted || _disposed, this);
            _activeInferenceCount++;
        }
    }

    private static bool IsRlcdContract(string contractType) =>
        contractType.Equals("rlcd-v1", StringComparison.OrdinalIgnoreCase);

    private static string ResolveArtifactPath(
        InferenceArtifactBundle bundle,
        string manifestPath,
        ThemisProviderConfiguration? providerConfiguration,
        string configurationProperty)
    {
        var configuredPath = providerConfiguration?.GetProperty<string>(configurationProperty);
        var relativePath = string.IsNullOrWhiteSpace(configuredPath)
            ? manifestPath
            : configuredPath;
        if (!bundle.Manifest.Files.Any(file => file.Path.Equals(relativePath, StringComparison.Ordinal)))
        {
            throw new ThemisConfigurationException(
                $"ONNX provider path '{relativePath}' for '{configurationProperty}' must name an artifact declared in the bundle manifest.");
        }

        return bundle.GetArtifactPath(relativePath);
    }

    private RlcdOnnxModelContract? GetRlcdModelContract() => _bundle.Manifest.RlcdModelContract;

    private void EndInference()
    {
        lock (_lifecycleLock)
        {
            _activeInferenceCount--;
            if (_activeInferenceCount == 0)
                Monitor.PulseAll(_lifecycleLock);
        }
    }
}
