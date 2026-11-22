using Themis.Common.Exceptions;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;

namespace Themis.Inference.Onnx;

/// <summary>Resolves ONNX packing requests, configured defaults, and local artifact paths.</summary>
internal static class RlcdOnnxPackSettingsResolver
{
    /// <summary>Resolves request values before configured ONNX packer defaults.</summary>
    /// <param name="request">Values supplied for this packing operation.</param>
    /// <param name="options">Configured packer defaults.</param>
    /// <param name="contractOptions">Configured tensor-name defaults.</param>
    /// <returns>The resolved source, artifact paths, model limits, filters, and contract-name defaults.</returns>
    internal static RlcdOnnxPackSettings Resolve(
        ModelPackRequest request,
        RlcdOnnxPackerOptions options,
        RlcdOnnxContractOptions contractOptions)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(contractOptions);
        ValidateConfiguredName(contractOptions.DefaultTokenIdsInput, nameof(contractOptions.DefaultTokenIdsInput));
        ValidateConfiguredName(contractOptions.DefaultAttentionMaskInput, nameof(contractOptions.DefaultAttentionMaskInput));
        ValidateConfiguredName(contractOptions.DefaultMarkerPositionsInput, nameof(contractOptions.DefaultMarkerPositionsInput));
        ValidateConfiguredName(contractOptions.DefaultMarkerMaskInput, nameof(contractOptions.DefaultMarkerMaskInput));
        ValidateConfiguredName(contractOptions.DefaultQuestionTypeInput, nameof(contractOptions.DefaultQuestionTypeInput));
        ValidateConfiguredName(contractOptions.DefaultDecisionLogitsOutput, nameof(contractOptions.DefaultDecisionLogitsOutput));
        ValidateConfiguredName(contractOptions.DefaultActionLogitsOutput, nameof(contractOptions.DefaultActionLogitsOutput));

        return new(
            ResolveString(request.Source, options.DefaultRepository) ?? string.Empty,
            ResolveRevision(request.Revision, options.DefaultRevision),
            ResolveString(request.ModelFile, options.DefaultModelFile) ?? string.Empty,
            ResolveString(request.TokenizerFile, options.DefaultTokenizerFile) ?? string.Empty,
            ResolveString(request.ConfigFile, options.DefaultConfigFile) ?? string.Empty,
            ResolveString(request.ManifestTemplateFile, options.DefaultManifestTemplateFile),
            contractOptions.DefaultTokenIdsInput,
            contractOptions.DefaultAttentionMaskInput,
            contractOptions.DefaultMarkerPositionsInput,
            contractOptions.DefaultMarkerMaskInput,
            contractOptions.DefaultQuestionTypeInput,
            contractOptions.DefaultDecisionLogitsOutput,
            contractOptions.DefaultActionLogitsOutput,
            request.SequenceLength ?? options.DefaultSequenceLength,
            request.MaxOptions ?? options.DefaultMaxOptions,
            ResolveList(request.ExternalDataFiles, options.ExternalDataFiles),
            ResolveList(request.IncludeFileNames, options.IncludeFileNames),
            ResolveList(request.IncludeExtensions, options.IncludeExtensions),
            ResolveList(request.ExcludeFileNames, options.ExcludeFileNames),
            ResolveList(request.ExcludeExtensions, options.ExcludeExtensions));
    }

    /// <summary>Validates required source and artifact values before model acquisition begins.</summary>
    /// <param name="source">The resolved source.</param>
    /// <param name="outputDirectory">The output bundle directory.</param>
    /// <param name="modelFile">The resolved ONNX model file.</param>
    /// <param name="tokenizerFile">The resolved tokenizer file.</param>
    /// <param name="sequenceLength">The resolved sequence length.</param>
    /// <param name="maxOptions">The resolved maximum option count.</param>
    internal static void ValidateRequest(
        string source,
        string outputDirectory,
        string modelFile,
        string tokenizerFile,
        int sequenceLength,
        int maxOptions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenizerFile);
        if (sequenceLength <= 0 || maxOptions < 2)
            throw new ArgumentException(
                "Sequence length must be positive and max options must be at least two.",
                nameof(sequenceLength));
    }

    /// <summary>Finds a configured or unambiguous local artifact matching the requested role.</summary>
    /// <param name="configuredPath">The configured repository-relative path.</param>
    /// <param name="repositoryFiles">Files found in the local source.</param>
    /// <param name="role">The artifact role used in errors.</param>
    /// <param name="extension">The expected file extension.</param>
    /// <param name="preferredFileName">The conventional file name.</param>
    /// <param name="allowUniqueExtensionFallback">Whether a single file with the expected extension is sufficient.</param>
    /// <returns>The selected repository-relative artifact path.</returns>
    internal static string ResolveLocalArtifact(
        string configuredPath,
        IReadOnlyCollection<string> repositoryFiles,
        string role,
        string extension,
        string preferredFileName,
        bool allowUniqueExtensionFallback)
    {
        var normalizedConfiguredPath = ModelArtifactFileSelection.NormalizeRepositoryPath(configuredPath);
        var normalizedFiles = repositoryFiles
            .Select(ModelArtifactFileSelection.NormalizeRepositoryPath)
            .ToArray();
        if (normalizedFiles.Contains(normalizedConfiguredPath, StringComparer.Ordinal))
            return normalizedConfiguredPath;

        var candidates = normalizedFiles
            .Where(path => Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToArray();
        var preferredCandidates = candidates
            .Where(path => Path.GetFileName(path).Equals(preferredFileName, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (preferredCandidates.Length == 1)
            return preferredCandidates[0];

        var selectedCandidates = preferredCandidates.Length > 0
            ? preferredCandidates
            : allowUniqueExtensionFallback ? candidates : [];
        if (selectedCandidates.Length == 1)
            return selectedCandidates[0];
        if (selectedCandidates.Length == 0)
        {
            throw new InvalidDataException(
                $"Local ONNX model directory does not contain the configured {role} '{configuredPath}' " +
                $"or a discoverable '{preferredFileName}'.");
        }

        throw new ThemisConfigurationException(
            $"Local ONNX model directory contains multiple possible {role} files: " +
            $"{string.Join(", ", selectedCandidates)}. Configure the {role} filename in RlcdOnnxPackerOptions.");
    }

    /// <summary>Selects explicitly requested external files or a matching conventional sidecar.</summary>
    /// <param name="modelFile">The model file path.</param>
    /// <param name="externalDataFiles">Configured external data paths.</param>
    /// <param name="repositoryFiles">Files found in the source.</param>
    /// <returns>The external data files to include.</returns>
    internal static IReadOnlyList<string> SelectExternalDataFiles(
        string modelFile,
        IReadOnlyList<string> externalDataFiles,
        IReadOnlyCollection<string> repositoryFiles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelFile);
        ArgumentNullException.ThrowIfNull(externalDataFiles);
        ArgumentNullException.ThrowIfNull(repositoryFiles);
        if (externalDataFiles.Count > 0)
            return externalDataFiles.Distinct(StringComparer.Ordinal).ToArray();

        var modelDataFile = $"{modelFile}.data";
        return repositoryFiles.Contains(modelDataFile, StringComparer.Ordinal)
            ? [modelDataFile]
            : [];
    }

    /// <summary>Resolves a local source path and rejects traversal outside its root.</summary>
    /// <param name="root">The local source root.</param>
    /// <param name="relativePath">A source-relative artifact path.</param>
    /// <returns>The existing full file path.</returns>
    internal static string ResolveLocalFile(string root, string relativePath)
    {
        var normalizedPath = ModelArtifactFileSelection.NormalizeRepositoryPath(relativePath);
        var fullRoot = Path.GetFullPath(root);
        var fullPath = Path.GetFullPath(Path.Combine(fullRoot, normalizedPath));
        var relativeToRoot = Path.GetRelativePath(fullRoot, fullPath);
        if (relativeToRoot == ".." ||
            relativeToRoot.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
            Path.IsPathRooted(relativeToRoot))
        {
            throw new InvalidDataException($"Local ONNX artifact path '{relativePath}' escapes its source directory.");
        }

        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"Local ONNX model directory is missing '{relativePath}'.", fullPath);

        return fullPath;
    }

    /// <summary>Compares normalized paths using the current operating system's case rules.</summary>
    /// <param name="left">The first path.</param>
    /// <param name="right">The second path.</param>
    /// <returns>Whether both paths identify the same location.</returns>
    internal static bool PathEquals(string left, string right) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static void ValidateConfiguredName(string? name, string optionName)
    {
        if (name is not null && string.IsNullOrWhiteSpace(name))
            throw new ThemisConfigurationException(
                $"RlcdOnnxPackerOptions.{optionName} must be a non-empty ONNX tensor name when configured.");
    }

    private static string? ResolveString(string? requested, string? configuredDefault) =>
        string.IsNullOrWhiteSpace(requested) ? configuredDefault : requested;

    private static string ResolveRevision(string? requested, string? configuredDefault)
    {
        var revision = ResolveString(requested, configuredDefault);
        return string.IsNullOrWhiteSpace(revision) ? "main" : revision;
    }

    private static IReadOnlyList<string> ResolveList(
        IReadOnlyList<string> requested,
        IReadOnlyList<string> configuredDefault) =>
        requested.Count > 0 ? requested : configuredDefault;
}
