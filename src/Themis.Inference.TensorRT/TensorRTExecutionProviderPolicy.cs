using Microsoft.ML.OnnxRuntime;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Configures TensorRT-first execution with CUDA handling unsupported graph partitions.</summary>
internal sealed class TensorRTExecutionProviderPolicy : IOnnxExecutionProviderPolicy
{
    /// <summary>Gets the ONNX Runtime TensorRT provider name.</summary>
    internal const string ProviderName = "TensorrtExecutionProvider";
    private const string CudaProviderName = "CUDAExecutionProvider";
    private readonly TensorRTProviderOptions _options;

    /// <summary>Initializes the TensorRT execution-provider policy.</summary>
    /// <param name="options">Optional TensorRT cache and precision settings.</param>
    public TensorRTExecutionProviderPolicy(TensorRTProviderOptions? options = null)
    {
        _options = options ?? new TensorRTProviderOptions();
        _options.Validate();
    }

    /// <inheritdoc />
    public string ExecutionProviderName => ProviderName;

    /// <inheritdoc />
    public int GetSelectionPriority(OrtEpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return 250;
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> GetExecutionProviderOptions(OrtEpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        var providerOptions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["trt_engine_cache_enable"] = _options.EnableEngineCache ? "1" : "0",
            ["trt_timing_cache_enable"] = _options.EnableTimingCache ? "1" : "0"
        };

        if (_options.EnableEngineCache && !string.IsNullOrWhiteSpace(_options.EngineCachePath))
            providerOptions["trt_engine_cache_path"] = Path.GetFullPath(_options.EngineCachePath);

        if (_options.EnableTimingCache)
        {
            var timingCachePath = !string.IsNullOrWhiteSpace(_options.TimingCachePath)
                ? _options.TimingCachePath
                : _options.EngineCachePath;
            if (!string.IsNullOrWhiteSpace(timingCachePath))
                providerOptions["trt_timing_cache_path"] = Path.GetFullPath(timingCachePath);
        }

        if (_options.EnableFp16)
            providerOptions["trt_fp16_enable"] = "1";

        return providerOptions;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> GetFallbackExecutionProviderNames() => [CudaProviderName];
}
