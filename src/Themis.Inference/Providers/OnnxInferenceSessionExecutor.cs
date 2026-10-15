using Microsoft.ML.OnnxRuntime;
using Microsoft.Extensions.Logging;
using Themis.Core.Interfaces;
using System.Diagnostics;

namespace Themis.Inference.Providers;

/// <summary>Creates and executes an ONNX session using the configured runtime provider.</summary>
internal sealed class OnnxInferenceSessionExecutor : IDisposable
{
    private const string DirectMlExecutionProviderName = "DmlExecutionProvider";
    private static readonly ActivitySource DiagnosticActivities = new("Themis.Inference.Onnx");
    private readonly string _modelPath;
    private readonly IInferenceRuntimeInitializer _runtimeInitializer;
    private readonly InferenceRuntimeConfiguration _runtimeConfiguration;
    private readonly IReadOnlyDictionary<string, long> _freeDimensionOverrides;
    private readonly RunOptions _runOptions;
    private readonly string _modelId;
    private readonly ILogger<OnnxInferenceSessionExecutor> _logger;
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly SemaphoreSlim _directMlRunGate = new(1, 1);
    private InferenceSession? _session;
    private bool _usesDirectMl;
    private string _executionProviderName = "RuntimeDefault";
    private bool _disposed;

    /// <summary>Initializes a session executor for a validated model path.</summary>
    /// <param name="modelPath">Path to the ONNX model file.</param>
    /// <param name="runOptions">Options for ONNX session runs. Ownership transfers to the executor.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before creating the session.</param>
    /// <param name="runtimeConfiguration">Device-selection and profiling configuration.</param>
    /// <param name="freeDimensionOverrides">Optional named dimensions fixed for DirectML session creation.</param>
    /// <param name="modelId">Identifier used for structured runtime events.</param>
    /// <param name="logger">Logger for session lifecycle and execution events.</param>
    public OnnxInferenceSessionExecutor(
        string modelPath,
        RunOptions runOptions,
        IInferenceRuntimeInitializer runtimeInitializer,
        InferenceRuntimeConfiguration runtimeConfiguration,
        IReadOnlyDictionary<string, long>? freeDimensionOverrides,
        string modelId,
        ILogger<OnnxInferenceSessionExecutor> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        _modelPath = modelPath;
        _runOptions = runOptions ?? throw new ArgumentNullException(nameof(runOptions));
        _runtimeInitializer = runtimeInitializer ?? throw new ArgumentNullException(nameof(runtimeInitializer));
        _runtimeConfiguration = runtimeConfiguration ?? throw new ArgumentNullException(nameof(runtimeConfiguration));
        _modelId = string.IsNullOrWhiteSpace(modelId)
            ? throw new ArgumentException("A model identifier is required.", nameof(modelId))
            : modelId;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _freeDimensionOverrides = freeDimensionOverrides is null
            ? new Dictionary<string, long>(StringComparer.Ordinal)
            : new Dictionary<string, long>(freeDimensionOverrides, StringComparer.Ordinal);
        if (_freeDimensionOverrides.Any(static dimension =>
                string.IsNullOrWhiteSpace(dimension.Key) || dimension.Value <= 0))
            throw new ArgumentException(
                "Free-dimension overrides require non-empty names and positive sizes.",
                nameof(freeDimensionOverrides));
    }

    /// <summary>Gets whether the session is using the DirectML execution provider.</summary>
    public bool UsesDirectMl => _usesDirectMl;

    /// <summary>Gets whether an ONNX session has been created.</summary>
    public bool HasSession => _session is not null;

    /// <summary>Initializes the runtime and returns the lazily created inference session.</summary>
    /// <param name="cancellationToken">Token used to cancel initialization.</param>
    /// <returns>The initialized ONNX inference session.</returns>
    public async Task<InferenceSession> EnsureSessionAsync(CancellationToken cancellationToken)
    {
        using var activity = DiagnosticActivities.StartActivity("Session.Initialize");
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
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Created ONNX inference session for {ModelId} using {ExecutionProvider} with preference {ExecutionPreference}",
                    _modelId,
                    _executionProviderName,
                    _runtimeConfiguration.ExecutionPreference);
            return session;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to create ONNX inference session for {ModelId} with preference {ExecutionPreference}",
                _modelId,
                _runtimeConfiguration.ExecutionPreference);
            throw;
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    /// <summary>Runs a session and collects its named outputs.</summary>
    /// <param name="session">ONNX session to execute.</param>
    /// <param name="inputs">Named ONNX input values.</param>
    /// <param name="cancellationToken">Token used to cancel the run.</param>
    /// <returns>The named output values produced by ONNX Runtime.</returns>
    public async Task<IDisposableReadOnlyCollection<DisposableNamedOnnxValue>> RunAndCollectAsync(
        InferenceSession session,
        IReadOnlyCollection<NamedOnnxValue> inputs,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(inputs);
        using var activity = DiagnosticActivities.StartActivity("Session.RunAndCollect");
        activity?.SetTag("execution_provider", _usesDirectMl ? DirectMlExecutionProviderName : "CPU");
        activity?.SetTag("input_count", inputs.Count);
        if (!_usesDirectMl)
            return RunAndCollect(session, inputs);

        return await RunDirectMlSyncAsync(
            () => RunAndCollect(session, inputs),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs a session into caller-owned ONNX input and output values.</summary>
    /// <param name="session">ONNX session to execute.</param>
    /// <param name="inputNames">Names of the input values.</param>
    /// <param name="inputValues">Input values consumed by the session.</param>
    /// <param name="outputNames">Names of the requested outputs.</param>
    /// <param name="outputValues">Preallocated output values populated by the session.</param>
    /// <param name="cancellationToken">Token used to cancel the run.</param>
    /// <returns>A task that completes when all output values have been populated.</returns>
    public async Task RunIntoOutputValuesAsync(
        InferenceSession session,
        IReadOnlyCollection<string> inputNames,
        IReadOnlyCollection<OrtValue> inputValues,
        IReadOnlyCollection<string> outputNames,
        IReadOnlyCollection<OrtValue> outputValues,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(inputNames);
        ArgumentNullException.ThrowIfNull(inputValues);
        ArgumentNullException.ThrowIfNull(outputNames);
        ArgumentNullException.ThrowIfNull(outputValues);
        using var activity = DiagnosticActivities.StartActivity("Session.RunIntoOutputValues");
        activity?.SetTag("execution_provider", _usesDirectMl ? DirectMlExecutionProviderName : "CPU");
        activity?.SetTag("input_count", inputNames.Count);
        activity?.SetTag("output_count", outputNames.Count);
        if (!_usesDirectMl)
        {
            await Task.Run(
                () => RunIntoOutputValues(session, inputNames, inputValues, outputNames, outputValues),
                cancellationToken).ConfigureAwait(false);
            return;
        }

        await RunDirectMlSyncAsync(
            () =>
            {
                RunIntoOutputValues(session, inputNames, inputValues, outputNames, outputValues);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Disposes the session, run options, and synchronization gates.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        try
        {
            try
            {
                using var sessionActivity = DiagnosticActivities.StartActivity("InferenceSession.Dispose");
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
                    try
                    {
                        _initializationGate.Dispose();
                    }
                    finally
                    {
                        _directMlRunGate.Dispose();
                    }
                }
            }
        }
        finally
        {
            _disposed = true;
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
            {
                _logger.LogWarning(
                    "No accelerator was available for {ModelId}; using the runtime-default execution provider",
                    _modelId);
                return new InferenceSession(_modelPath, sessionOptions);
            }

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
            sessionOptions.GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_BASIC;
            sessionOptions.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL;
            sessionOptions.EnableMemoryPattern = false;
            foreach (var (name, size) in _freeDimensionOverrides)
                sessionOptions.AddFreeDimensionOverrideByName(name, size);
        }

        sessionOptions.AppendExecutionProvider(
            ortEnvironment,
            [selectedDevice],
            new Dictionary<string, string>());
        var session = new InferenceSession(_modelPath, sessionOptions);
        _usesDirectMl = usesDirectMl;
        _executionProviderName = selectedDevice.EpName;
        return session;
    }

    private static IDisposableReadOnlyCollection<DisposableNamedOnnxValue> RunAndCollect(
        InferenceSession session,
        IReadOnlyCollection<NamedOnnxValue> inputs)
    {
        using var activity = DiagnosticActivities.StartActivity("InferenceSession.Run");
        return session.Run(inputs);
    }

    private void RunIntoOutputValues(
        InferenceSession session,
        IReadOnlyCollection<string> inputNames,
        IReadOnlyCollection<OrtValue> inputValues,
        IReadOnlyCollection<string> outputNames,
        IReadOnlyCollection<OrtValue> outputValues)
    {
        using var activity = DiagnosticActivities.StartActivity("InferenceSession.Run");
        session.Run(_runOptions, inputNames, inputValues, outputNames, outputValues);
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
}
