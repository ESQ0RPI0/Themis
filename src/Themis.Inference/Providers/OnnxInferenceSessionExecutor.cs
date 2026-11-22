using Microsoft.ML.OnnxRuntime;
using Microsoft.Extensions.Logging;
using Themis.Core.Interfaces;
using System.Diagnostics;
using Themis.Common.Exceptions;

namespace Themis.Inference.Providers;

/// <summary>Creates and executes an ONNX session using the configured runtime provider.</summary>
internal sealed class OnnxInferenceSessionExecutor : IOnnxInferenceSessionRunner, IDisposable
{
    private static readonly ActivitySource DiagnosticActivities = new("Themis.Inference.Onnx");
    private readonly string _modelPath;
    private readonly IInferenceRuntimeInitializer _runtimeInitializer;
    private readonly InferenceRuntimeConfiguration _runtimeConfiguration;
    private readonly IReadOnlyDictionary<string, long> _freeDimensionOverrides;
    private readonly IReadOnlyDictionary<string, IOnnxExecutionProviderPolicy> _executionProviderPolicies;
    private readonly RunOptions _runOptions;
    private readonly string _modelId;
    private readonly ILogger<OnnxInferenceSessionExecutor> _logger;
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly SemaphoreSlim _serializedRunGate = new(1, 1);
    private InferenceSession? _session;
    private IOnnxExecutionProviderPolicy? _executionProviderPolicy;
    private string _executionProviderName = "RuntimeDefault";
    private bool _disposed;

    /// <summary>Initializes a session executor for a validated model path.</summary>
    /// <param name="modelPath">Path to the ONNX model file.</param>
    /// <param name="runOptions">Options for ONNX session runs. Ownership transfers to the executor.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before creating the session.</param>
    /// <param name="runtimeConfiguration">Device-selection and profiling configuration.</param>
    /// <param name="freeDimensionOverrides">Optional model dimensions used by a selected provider policy.</param>
    /// <param name="modelId">Identifier used for structured runtime events.</param>
    /// <param name="logger">Logger for session lifecycle and execution events.</param>
    /// <param name="executionProviderPolicies">Optional provider-specific session and run policies.</param>
    public OnnxInferenceSessionExecutor(
        string modelPath,
        RunOptions runOptions,
        IInferenceRuntimeInitializer runtimeInitializer,
        InferenceRuntimeConfiguration runtimeConfiguration,
        IReadOnlyDictionary<string, long>? freeDimensionOverrides,
        string modelId,
        ILogger<OnnxInferenceSessionExecutor> logger,
        IEnumerable<IOnnxExecutionProviderPolicy>? executionProviderPolicies = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        _modelPath = modelPath;
        _runOptions = runOptions ?? throw new ArgumentNullException(nameof(runOptions));
        _runtimeInitializer = runtimeInitializer ?? throw new ArgumentNullException(nameof(runtimeInitializer));
        _runtimeConfiguration = runtimeConfiguration ?? throw new ArgumentNullException(nameof(runtimeConfiguration));
        if (_runtimeConfiguration.RequiredExecutionProviderName is { } requiredExecutionProviderName)
            ArgumentException.ThrowIfNullOrWhiteSpace(
                requiredExecutionProviderName,
                nameof(runtimeConfiguration.RequiredExecutionProviderName));
        _modelId = string.IsNullOrWhiteSpace(modelId)
            ? throw new ArgumentException("A model identifier is required.", nameof(modelId))
            : modelId;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _freeDimensionOverrides = freeDimensionOverrides is null
            ? new Dictionary<string, long>(StringComparer.Ordinal)
            : new Dictionary<string, long>(freeDimensionOverrides, StringComparer.Ordinal);
        var policies = new Dictionary<string, IOnnxExecutionProviderPolicy>(StringComparer.OrdinalIgnoreCase);
        foreach (var policy in executionProviderPolicies ?? [])
        {
            ArgumentNullException.ThrowIfNull(policy);
            ArgumentException.ThrowIfNullOrWhiteSpace(policy.ExecutionProviderName);
            if (!policies.TryAdd(policy.ExecutionProviderName, policy))
                throw new ArgumentException(
                    $"More than one policy was registered for execution provider '{policy.ExecutionProviderName}'.",
                    nameof(executionProviderPolicies));
        }

        policies.TryAdd(
            DirectMlOnnxExecutionProviderPolicy.ProviderName,
            new DirectMlOnnxExecutionProviderPolicy());
        _executionProviderPolicies = policies;
        if (_freeDimensionOverrides.Any(static dimension =>
                string.IsNullOrWhiteSpace(dimension.Key) || dimension.Value <= 0))
            throw new ArgumentException(
                "Free-dimension overrides require non-empty names and positive sizes.",
                nameof(freeDimensionOverrides));
    }

    /// <summary>Gets the selected execution-provider name, or the runtime-default marker before session creation.</summary>
    public string ExecutionProviderName => _executionProviderName;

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
        activity?.SetTag("execution_provider", _executionProviderName);
        activity?.SetTag("input_count", inputs.Count);
        return await RunWithExecutionProviderPolicyAsync(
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
        activity?.SetTag("execution_provider", _executionProviderName);
        activity?.SetTag("input_count", inputNames.Count);
        activity?.SetTag("output_count", outputNames.Count);
        await RunWithExecutionProviderPolicyAsync(
            () =>
            {
                RunIntoOutputValues(session, inputNames, inputValues, outputNames, outputValues);
                return true;
            },
            cancellationToken,
            forceWorkerThread: true).ConfigureAwait(false);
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
                        _serializedRunGate.Dispose();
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
        var requiredExecutionProviderName = _runtimeConfiguration.RequiredExecutionProviderName;
        if (_runtimeConfiguration.ProfileFilePrefix is not null)
        {
            sessionOptions.ProfileOutputPathPrefix = _runtimeConfiguration.ProfileFilePrefix;
            sessionOptions.EnableProfiling = true;
        }

        if (_runtimeConfiguration.ExecutionPreference is InferenceExecutionPreference.RuntimeDefault &&
            requiredExecutionProviderName is null)
            return new InferenceSession(_modelPath, sessionOptions);

        var ortEnvironment = OrtEnv.Instance();
        var availableDevices = ortEnvironment.GetEpDevices();
        var selectedDevice = availableDevices
            .Where(device =>
                requiredExecutionProviderName is null ||
                device.EpName.Equals(requiredExecutionProviderName, StringComparison.OrdinalIgnoreCase))
            .Where(device => GetPolicy(device.EpName)?.IsDeviceEligible(device) ?? true)
            .Where(device =>
                _runtimeConfiguration.ExecutionPreference is InferenceExecutionPreference.RuntimeDefault ||
                IsEligibleDevice(device, _runtimeConfiguration.ExecutionPreference))
            .OrderByDescending(device => GetPolicy(device.EpName)?.GetSelectionPriority(device) ?? 0)
            .ThenByDescending(static device => device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
            .FirstOrDefault();

        if (selectedDevice is null)
        {
            if (requiredExecutionProviderName is not null)
            {
                var registeredDevices = string.Join(
                    ", ",
                    availableDevices.Select(static device => $"{device.EpName}:{device.HardwareDevice.Type}"));
                throw new ThemisException(
                    $"No ONNX Runtime device matches the required execution provider " +
                    $"'{requiredExecutionProviderName}' and execution preference " +
                    $"'{_runtimeConfiguration.ExecutionPreference}' and provider policy. " +
                    $"Registered devices: [{registeredDevices}].");
            }

            if (_runtimeConfiguration.ExecutionPreference is InferenceExecutionPreference.PreferAccelerator)
            {
                _logger.LogWarning(
                    "No accelerator was available for {ModelId}; using the runtime-default execution provider",
                    _modelId);
                return new InferenceSession(_modelPath, sessionOptions);
            }

            throw new ThemisException(
                $"The inference runtime requires an accelerator, but no execution provider is available for " +
                $"'{_runtimeConfiguration.ExecutionPreference}'.");
        }

        var executionProviderPolicy = GetPolicy(selectedDevice.EpName);
        var executionProviderDevices = new List<OrtEpDevice> { selectedDevice };
        var fallbackProviderNames = executionProviderPolicy is null
            ? Array.Empty<string>()
            : executionProviderPolicy.GetFallbackExecutionProviderNames()
                ?? throw new ThemisException(
                    $"Policy for execution provider '{selectedDevice.EpName}' returned null fallbacks.");
        var appendedProviderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            selectedDevice.EpName
        };
        foreach (var fallbackProviderName in fallbackProviderNames)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(fallbackProviderName);
            if (!appendedProviderNames.Add(fallbackProviderName))
                throw new ThemisException(
                    $"Execution-provider policy for '{selectedDevice.EpName}' repeats provider " +
                    $"'{fallbackProviderName}' in its fallback order.");

            var fallbackDevices = availableDevices
                .Where(device =>
                    device.EpName.Equals(fallbackProviderName, StringComparison.OrdinalIgnoreCase) &&
                    device.HardwareDevice.Type is OrtHardwareDeviceType.GPU &&
                    device.HardwareDevice.VendorId == selectedDevice.HardwareDevice.VendorId &&
                    device.HardwareDevice.DeviceId == selectedDevice.HardwareDevice.DeviceId)
                .ToArray();
            if (fallbackDevices.Length != 1)
                throw new ThemisException(
                    $"Execution-provider policy for '{selectedDevice.EpName}' requires exactly one " +
                    $"'{fallbackProviderName}' GPU device matching vendor {selectedDevice.HardwareDevice.VendorId} " +
                    $"and device {selectedDevice.HardwareDevice.DeviceId}; found {fallbackDevices.Length}.");

            executionProviderDevices.Add(fallbackDevices[0]);
        }

        foreach (var executionProviderDevice in executionProviderDevices)
        {
            var policy = GetPolicy(executionProviderDevice.EpName);
            policy?.ConfigureSessionOptions(
                executionProviderDevice,
                sessionOptions,
                _freeDimensionOverrides);
            var executionProviderOptions = policy is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : policy.GetExecutionProviderOptions(executionProviderDevice)
                    ?? throw new ThemisException(
                        $"Policy for execution provider '{executionProviderDevice.EpName}' returned null options.");

            sessionOptions.AppendExecutionProvider(
                ortEnvironment,
                [executionProviderDevice],
                new Dictionary<string, string>(executionProviderOptions, StringComparer.Ordinal));
        }

        var session = new InferenceSession(_modelPath, sessionOptions);
        _executionProviderPolicy = executionProviderPolicy;
        _executionProviderName = selectedDevice.EpName;
        return session;
    }

    private IOnnxExecutionProviderPolicy? GetPolicy(string executionProviderName) =>
        _executionProviderPolicies.GetValueOrDefault(executionProviderName);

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

    private async Task<T> RunWithExecutionProviderPolicyAsync<T>(
        Func<T> run,
        CancellationToken cancellationToken,
        bool forceWorkerThread = false)
    {
        var policy = _executionProviderPolicy;
        var runOnWorkerThread = forceWorkerThread || policy?.RunOnWorkerThread is true;
        var serializeRuns = policy?.SerializeRuns is true;
        if (!serializeRuns)
        {
            return runOnWorkerThread
                ? await Task.Run(run, cancellationToken).ConfigureAwait(false)
                : run();
        }

        await _serializedRunGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return runOnWorkerThread
                ? await Task.Run(run, cancellationToken).ConfigureAwait(false)
                : run();
        }
        finally
        {
            _serializedRunGate.Release();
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
