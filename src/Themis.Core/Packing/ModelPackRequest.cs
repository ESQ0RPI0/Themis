namespace Themis.Core.Packing;

/// <summary>Contains common inputs for a model-packing operation.</summary>
public sealed record ModelPackRequest
{
    /// <summary>Gets the source repository URL or owner/name.</summary>
    public required string Source { get; init; }

    /// <summary>Gets the output bundle directory.</summary>
    public required string OutputDirectory { get; init; }

    /// <summary>Gets the model-data root that contains the output bundle.</summary>
    public string? ModelRootDirectory { get; init; }

    /// <summary>Gets the model file path in the source repository.</summary>
    public string ModelFile { get; init; } = "laya.onnx";

    /// <summary>Gets the tokenizer file path in the source repository.</summary>
    public string TokenizerFile { get; init; } = "tokenizer.json";

    /// <summary>Gets the optional calibration/configuration file.</summary>
    public string ConfigFile { get; init; } = "laya_config.json";

    /// <summary>Gets explicitly selected external data files.</summary>
    public IReadOnlyList<string> ExternalDataFiles { get; init; } = [];

    /// <summary>Gets the exported sequence length.</summary>
    public int SequenceLength { get; init; } = 512;

    /// <summary>Gets the maximum number of options.</summary>
    public int MaxOptions { get; init; } = 32;

    /// <summary>Gets the source revision.</summary>
    public string Revision { get; init; } = "main";

    /// <summary>Gets whether this packing operation may download remote model files.</summary>
    public bool AllowDownload { get; init; }
}
