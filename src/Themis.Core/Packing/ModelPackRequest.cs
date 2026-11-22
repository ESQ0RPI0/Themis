namespace Themis.Core.Packing;

/// <summary>Contains common inputs for a model-packing operation.</summary>
public sealed record ModelPackRequest
{
    /// <summary>Gets the source repository URL or owner/name.</summary>
    public string Source { get; init; } = string.Empty;

    /// <summary>Gets the output bundle directory.</summary>
    public required string OutputDirectory { get; init; }

    /// <summary>Gets the model-data root that contains the output bundle.</summary>
    public string? ModelRootDirectory { get; init; }

    /// <summary>Gets the model file path in the source repository.</summary>
    public string ModelFile { get; init; } = string.Empty;

    /// <summary>Gets the tokenizer file path in the source repository.</summary>
    public string TokenizerFile { get; init; } = string.Empty;

    /// <summary>Gets the optional calibration/configuration file.</summary>
    public string ConfigFile { get; init; } = string.Empty;

    /// <summary>Gets the repository-relative path to an optional JSON file containing supported manifest overrides.</summary>
    public string? ManifestTemplateFile { get; init; }

    /// <summary>Gets the optional decision-head file used by formats that require one.</summary>
    public string? HeadFile { get; init; }

    /// <summary>Gets explicitly selected external data files.</summary>
    public IReadOnlyList<string> ExternalDataFiles { get; init; } = [];

    /// <summary>Gets additional files required by the selected model contract.</summary>
    public IReadOnlyList<string> AdditionalRequiredFiles { get; init; } = [];

    /// <summary>Gets the optional exported sequence length for formats that require one.</summary>
    public int? SequenceLength { get; init; }

    /// <summary>Gets the optional maximum number of options for formats that require one.</summary>
    public int? MaxOptions { get; init; }

    /// <summary>Gets the source revision.</summary>
    public string Revision { get; init; } = string.Empty;

    /// <summary>Gets whether this packing operation may download remote model files.</summary>
    public bool AllowDownload { get; init; }

    /// <summary>Gets the optional allowed file names or repository paths.</summary>
    public IReadOnlyList<string> IncludeFileNames { get; init; } = [];

    /// <summary>Gets the optional excluded file names or repository paths.</summary>
    public IReadOnlyList<string> ExcludeFileNames { get; init; } = [];

    /// <summary>Gets the optional allowed file extensions.</summary>
    public IReadOnlyList<string> IncludeExtensions { get; init; } = [];

    /// <summary>Gets the optional excluded file extensions.</summary>
    public IReadOnlyList<string> ExcludeExtensions { get; init; } = [];
}
