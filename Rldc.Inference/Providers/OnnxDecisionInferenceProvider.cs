using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;
using System.Diagnostics;
using Rldc.Common;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core.Interfaces;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Onnx;
using Rldc.Inference.Tokenizers;

namespace Rldc.Inference.Providers;

/// <summary>Runs typed decisions against a validated ONNX model bundle.</summary>
/// <remarks>
/// The provider owns its ONNX session and bundle, then dispatches by the manifest's ONNX contract.
/// Transformers sequence-classification is a private contract path that shares the ONNX runtime and BPE components.
/// </remarks>
public sealed class OnnxDecisionInferenceProvider : IDecisionInferenceProvider, IDisposable
{
    private const string DirectMlExecutionProviderName = "DmlExecutionProvider";
    private readonly InferenceArtifactBundle _bundle;
    private readonly string _modelPath;
    private readonly IInferenceRuntimeInitializer _runtimeInitializer;
    private readonly InferenceRuntimeConfiguration _runtimeConfiguration;
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly SemaphoreSlim _directMlRunGate = new(1, 1);
    private readonly BpeTokenizer? _tokenizer;
    private readonly LayaTokenizer? _layaTokenizer;

    private readonly RunOptions _runOptions;
    private InferenceSession? _session;
    private bool _usesDirectMl;
    private bool _disposed;

    /// <summary>Initializes an ONNX provider using the default ONNX Runtime setup.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    public OnnxDecisionInferenceProvider(InferenceArtifactBundle bundle, RunOptions runOptions)
        : this(bundle, runOptions, new OnnxInferenceRuntimeInitializer())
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
    {
        _bundle = bundle ?? throw new ArgumentNullException(nameof(bundle));
        if (!_bundle.Manifest.Runtime.Equals("onnx", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("OnnxDecisionInferenceProvider requires an onnx manifest runtime.");
        _runOptions = runOptions ?? throw new ArgumentNullException(nameof(runOptions));
        _runtimeInitializer = runtimeInitializer ?? throw new ArgumentNullException(nameof(runtimeInitializer));
        _runtimeConfiguration = _runtimeInitializer.Configuration
            ?? throw new InvalidOperationException("The inference runtime returned a null configuration.");
        if (_runtimeConfiguration.ProfileFilePrefix is { } profileFilePrefix)
            ArgumentException.ThrowIfNullOrWhiteSpace(profileFilePrefix, nameof(profileFilePrefix));

        try
        {
            var tokenizerPath = _bundle.GetArtifactPath(_bundle.Manifest.TokenizerFile);
            _modelPath = _bundle.GetArtifactPath(_bundle.Manifest.OnnxModelFile!);
            if (_bundle.Manifest.ContractType.Equals("laya-v1", StringComparison.OrdinalIgnoreCase))
            {
                _tokenizer = null;
                _layaTokenizer = LayaTokenizer.Load(tokenizerPath);
            }
            else
            {
                _tokenizer = BpeTokenizerLoader.Load(tokenizerPath);
                _layaTokenizer = null;
            }
        }
        catch (Exception exception)
        {
            _runOptions.Dispose();
            _bundle.Dispose();

            if (exception is InvalidDataException or NotSupportedException)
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
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);

        cancellationToken.ThrowIfCancellationRequested();
        if (!model.Equals(_bundle.Manifest.ModelId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Model '{model}' does not match bundle modelId '{_bundle.Manifest.ModelId}'.");

        var session = await EnsureSessionAsync(cancellationToken).ConfigureAwait(false);
        var stopwatch = Stopwatch.StartNew();
        if (_bundle.Manifest.ContractType.Equals("laya-v1", StringComparison.OrdinalIgnoreCase))
            return WithLatency(await InferLayaAsync(request, session, cancellationToken), stopwatch);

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

        using var results = await RunAsync(session, inputs, cancellationToken).ConfigureAwait(false);
        var choice = OnnxTensorOutputReader.ReadOutput(results, contract.ChoiceLogitsOutput);
        var score = OnnxTensorOutputReader.ReadOutput(results, contract.ScoreLogitsOutput);
        var noul = OnnxTensorOutputReader.ReadOutput(results, contract.NoulLogitsOutput);
        var answers = OnnxDecisionAnswerMapper.MapTypedHeads(request, choice, score, noul);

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

        await RunAsync(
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
        var answers = OnnxDecisionAnswerMapper.MapSequenceClassification(request, logits);

        return new DecisionResponse(
            answers,
            _bundle.Manifest.ModelId,
            new(batch.InputTokens, request.Questions.Count));
    }

    /// <summary>Runs inference for the Laya typed-decision contract.</summary>
    /// <remarks>The ONNX session uses preallocated OrtValue inputs and output. DirectML runs use a serialized synchronous invocation.</remarks>
    private async ValueTask<DecisionResponse> InferLayaAsync(
        DecisionRequest request,
        InferenceSession session,
        CancellationToken cancellationToken)
    {
        if (request.Questions.Count == 1 || _usesDirectMl)
            return await InferLayaBatchAsync(request, session, cancellationToken).ConfigureAwait(false);

        // The CPU graph's optimized Gemm reshape assumes a single question despite the dynamic batch input.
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
            var response = await InferLayaBatchAsync(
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

    private async ValueTask<DecisionResponse> InferLayaBatchAsync(
        DecisionRequest request,
        InferenceSession session,
        CancellationToken cancellationToken)
    {
        var contract = _bundle.Manifest.LayaModelContract
            ?? throw new InvalidDataException("Laya ONNX manifests require layaModelContract.");
        var tokenizer = _layaTokenizer
            ?? throw new InvalidDataException("Laya ONNX tokenizer was not initialized.");
        var batch = LayaOnnxInputBuilder.CreateBatch(request, contract, tokenizer, cancellationToken);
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

        await RunAsync(
            session,
            inputNames,
            inputValues,
            [contract.DecisionLogitsOutput],
            [output],
            cancellationToken).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        var logits = OnnxTensorOutputReader.ReadOrtOutput(
            output,
            contract.DecisionLogitsOutput,
            outputShape,
            outputMetadata.ElementDataType);
        var answers = OnnxDecisionAnswerMapper.MapLaya(request, logits, contract);

        return new DecisionResponse(
            answers,
            _bundle.Manifest.ModelId,
            new(batch.InputTokens, request.Questions.Count));
    }

    private async Task<InferenceSession> EnsureSessionAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var session = Volatile.Read(ref _session);
        if (session is not null)
            return session;

        await _initializationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            session = Volatile.Read(ref _session);
            if (session is not null)
                return session;

            await _runtimeInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            session = CreateSession();
            Volatile.Write(ref _session, session);
            return session;
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    private InferenceSession CreateSession()
    {
        using var sessionOptions = new SessionOptions();
        if (_runtimeConfiguration.ProfileFilePrefix is not null)
        {
            sessionOptions.ProfileOutputPathPrefix = _runtimeConfiguration.ProfileFilePrefix;
            sessionOptions.EnableProfiling = true;
        }

        if (_runtimeConfiguration.ExecutionPreference is InferenceExecutionPreference.RuntimeDefault)
            return new InferenceSession(_modelPath, sessionOptions);

        var ortEnvironment = OrtEnv.Instance();
        var selectedDevice = ortEnvironment.GetEpDevices()
            .Where(device => IsEligibleDevice(device, _runtimeConfiguration.ExecutionPreference))
            .OrderByDescending(static device =>
                device.EpName.Equals(DirectMlExecutionProviderName, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(static device => device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
            .FirstOrDefault();

        if (selectedDevice is null)
        {
            if (_runtimeConfiguration.ExecutionPreference is InferenceExecutionPreference.PreferAccelerator)
                return new InferenceSession(_modelPath, sessionOptions);

            throw new InvalidOperationException(
                $"The inference runtime requires an accelerator, but no execution provider is available for " +
                $"'{_runtimeConfiguration.ExecutionPreference}'.");
        }

        var usesDirectMl = selectedDevice.EpName.Equals(
            DirectMlExecutionProviderName,
            StringComparison.OrdinalIgnoreCase);
        if (usesDirectMl)
        {
            // DirectML requires sequential execution and disabled memory patterns.
            sessionOptions.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL;
            sessionOptions.EnableMemoryPattern = false;
        }

        sessionOptions.AppendExecutionProvider(
            ortEnvironment,
            [selectedDevice],
            new Dictionary<string, string>());
        var session = new InferenceSession(_modelPath, sessionOptions);
        _usesDirectMl = usesDirectMl;
        return session;
    }

    private async Task<IDisposableReadOnlyCollection<DisposableNamedOnnxValue>> RunAsync(
        InferenceSession session,
        IReadOnlyCollection<NamedOnnxValue> inputs,
        CancellationToken cancellationToken)
    {
        if (!_usesDirectMl)
            return session.Run(inputs);

        return await RunDirectMlSyncAsync(
            () => session.Run(inputs),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task RunAsync(
        InferenceSession session,
        IReadOnlyCollection<string> inputNames,
        IReadOnlyCollection<OrtValue> inputValues,
        IReadOnlyCollection<string> outputNames,
        IReadOnlyCollection<OrtValue> outputValues,
        CancellationToken cancellationToken)
    {
        if (!_usesDirectMl)
        {
            await session.RunAsync(
                _runOptions,
                inputNames,
                inputValues,
                outputNames,
                outputValues).ConfigureAwait(false);
            return;
        }

        await RunDirectMlSyncAsync(
            () =>
            {
                session.Run(_runOptions, inputNames, inputValues, outputNames, outputValues);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<T> RunDirectMlSyncAsync<T>(Func<T> run, CancellationToken cancellationToken)
    {
        await _directMlRunGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(run, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _directMlRunGate.Release();
        }
    }

    private static bool IsEligibleDevice(
        OrtEpDevice device,
        InferenceExecutionPreference executionPreference) =>
        executionPreference switch
        {
            InferenceExecutionPreference.PreferAccelerator or
                InferenceExecutionPreference.RequireAccelerator =>
                device.HardwareDevice.Type is OrtHardwareDeviceType.GPU or OrtHardwareDeviceType.NPU,
            InferenceExecutionPreference.RequireGpu =>
                device.HardwareDevice.Type is OrtHardwareDeviceType.GPU,
            _ => false
        };

    /// <summary>Releases the ONNX session, run options, tokenizer, and bundle.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        try
        {
            _session?.Dispose();
        }
        finally
        {
            try
            {
                _runOptions.Dispose();
            }
            finally
            {
                _bundle.Dispose();
                _initializationGate.Dispose();
                _directMlRunGate.Dispose();
                _disposed = true;
            }
        }
    }
}
