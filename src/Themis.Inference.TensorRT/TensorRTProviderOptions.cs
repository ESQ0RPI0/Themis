namespace Themis.Inference.Extensions;

/// <summary>Configures optional ONNX Runtime TensorRT provider settings such as persistent caches and FP16 precision.</summary>
public sealed record TensorRTProviderOptions
{
    /// <summary>Gets or sets whether TensorRT engine caching is enabled.</summary>
    public bool EnableEngineCache { get; init; }

    /// <summary>Gets or sets the absolute directory path used for TensorRT engine cache files.</summary>
    public string? EngineCachePath { get; init; }

    /// <summary>Gets or sets whether TensorRT timing caching is enabled.</summary>
    public bool EnableTimingCache { get; init; }

    /// <summary>Gets or sets the absolute directory path used for TensorRT timing cache files.</summary>
    public string? TimingCachePath { get; init; }

    /// <summary>Gets or sets whether TensorRT FP16 precision is enabled.</summary>
    public bool EnableFp16 { get; init; }

    /// <summary>Validates cache settings and required absolute directory paths.</summary>
    internal void Validate()
    {
        if (EngineCachePath is not null)
            ValidateAbsolutePath(EngineCachePath, nameof(EngineCachePath));

        if (TimingCachePath is not null)
            ValidateAbsolutePath(TimingCachePath, nameof(TimingCachePath));

        if (EnableEngineCache && string.IsNullOrWhiteSpace(EngineCachePath))
        {
            throw new ArgumentException(
                "An absolute EngineCachePath must be provided when EnableEngineCache is true.",
                nameof(EngineCachePath));
        }

        if (EnableTimingCache &&
            string.IsNullOrWhiteSpace(TimingCachePath) &&
            string.IsNullOrWhiteSpace(EngineCachePath))
        {
            throw new ArgumentException(
                "An absolute TimingCachePath or EngineCachePath must be provided when EnableTimingCache is true.",
                nameof(TimingCachePath));
        }
    }

    private static void ValidateAbsolutePath(string path, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path))
        {
            throw new ArgumentException(
                $"TensorRT {parameterName} must be a non-empty absolute path.",
                parameterName);
        }
    }
}
