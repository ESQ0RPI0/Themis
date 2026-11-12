using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.ML.OnnxRuntime;
using System.Security.Cryptography;
using System.Text.Json;
using Themis.Common.Exceptions;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;

namespace Themis.Inference.Onnx;

/// <summary>Packs local or Hugging Face ONNX artifacts using the RLCD tensor contract.</summary>
internal sealed class RlcdOnnxModelPacker(
    IServiceProvider services,
    ILogger<RlcdOnnxModelPacker>? logger = null,
    IOptionsMonitor<RlcdOnnxPackerOptions>? packerOptions = null) : IModelPacker
{
    /// <summary>The default explicit format key for RLCD ONNX bundles.</summary>
    internal const string DefaultFormatKey = "rlcd-onnx";
    private static readonly JsonSerializerOptions ManifestSerializerOptions = new()
    {
        WriteIndented = true
    };
    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));
    private readonly ILogger<RlcdOnnxModelPacker> _logger = logger ?? NullLogger<RlcdOnnxModelPacker>.Instance;
    private readonly RlcdOnnxPackerOptions _options = packerOptions?.CurrentValue ?? new();

    /// <inheritdoc />
    public string FormatKey => DefaultFormatKey;

    /// <inheritdoc />
    public async Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var settings = ResolveSettings(request, _options);
        ValidateRequest(
            settings.Source,
            request.OutputDirectory,
            settings.ModelFile,
            settings.TokenizerFile,
            settings.SequenceLength,
            settings.MaxOptions);
        var isLocalSource = Directory.Exists(settings.Source);
        IModelDownloader? downloader = null;
        if (!isLocalSource)
        {
            ModelDownloaderResolution.EnsureDownloadsAllowed(request.AllowDownload);
            downloader = ModelDownloaderResolution.Resolve(_services);
        }

        if (_logger.IsEnabled(LogLevel.Information))
            _logger.LogInformation(
                "Packing ONNX model {ModelFile} from {Source} at revision {Revision}",
                settings.ModelFile,
                settings.Source,
                settings.Revision);
        var output = ModelArtifactPath.ResolveUnderRoot(
            request.OutputDirectory,
            request.ModelRootDirectory ?? Environment.GetEnvironmentVariable("THEMIS_MODEL_PATH"));
        var localRoot = isLocalSource ? Path.GetFullPath(settings.Source) : null;
        var reference = isLocalSource
            ? null
            : HuggingFaceModelReferenceParser.Parse(settings.Source, settings.Revision);
        Directory.CreateDirectory(output);

        IReadOnlyCollection<string> repositoryFiles;
        if (localRoot is { } sourceRoot)
        {
            repositoryFiles = Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(sourceRoot, path).Replace('\\', '/'))
                .Order(StringComparer.Ordinal)
                .ToArray();
        }
        else
        {
            var remoteReference = reference
                ?? throw new InvalidOperationException("The remote ONNX source reference was not initialized.");
            var remoteDownloader = downloader
                ?? throw new InvalidOperationException("The Hugging Face model downloader was not initialized.");
            repositoryFiles = await remoteDownloader.ListFilesAsync(remoteReference, cancellationToken)
                .ConfigureAwait(false);
        }

        if (isLocalSource && repositoryFiles.Count == 0)
            throw new InvalidDataException($"Local ONNX model directory '{localRoot}' contains no files.");

        var modelFile = settings.ModelFile;
        var tokenizerFile = settings.TokenizerFile;
        if (localRoot is not null)
        {
            modelFile = ResolveLocalArtifact(
                modelFile,
                repositoryFiles,
                "ONNX model",
                ".onnx",
                preferredFileName: "model.onnx",
                allowUniqueExtensionFallback: true);
            tokenizerFile = ResolveLocalArtifact(
                tokenizerFile,
                repositoryFiles,
                "tokenizer",
                ".json",
                preferredFileName: "tokenizer.json",
                allowUniqueExtensionFallback: false);
        }

        var sourceModelPath = Path.Combine(output, $".{Guid.NewGuid():N}.source-model");
        try
        {
            if (localRoot is { } modelSourceRoot)
            {
                File.Copy(ResolveLocalFile(modelSourceRoot, modelFile), sourceModelPath, overwrite: true);
            }
            else
            {
                var remoteReference = reference
                    ?? throw new InvalidOperationException("The remote ONNX source reference was not initialized.");
                var remoteDownloader = downloader
                    ?? throw new InvalidOperationException("The Hugging Face model downloader was not initialized.");
                await remoteDownloader.DownloadFileAsync(
                    remoteReference,
                    modelFile,
                    sourceModelPath,
                    cancellationToken).ConfigureAwait(false);
            }

            var graphExternalFiles = OnnxExternalDataPathRewriter.GetExternalDataSourcePaths(
                sourceModelPath,
                modelFile);
            var externalFiles = graphExternalFiles.Count > 0
                ? graphExternalFiles
                : SelectExternalDataFiles(modelFile, settings.ExternalDataFiles, repositoryFiles);

            var requiredFiles = new[] { modelFile, tokenizerFile }
                .Concat(externalFiles)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            foreach (var file in requiredFiles)
            {
                if (!repositoryFiles.Contains(file, StringComparer.Ordinal))
                    throw new InvalidDataException(
                        localRoot is { } localSourceRoot
                            ? $"Local ONNX model directory '{localSourceRoot}' is missing required file '{file}'."
                            : $"Hugging Face repository '{reference?.RepositoryId}' is missing required file '{file}'.");
            }

            var optionalFiles = ModelLicenseNoticeFiles.Select(repositoryFiles)
                .Concat(repositoryFiles.Contains(settings.ConfigFile, StringComparer.Ordinal)
                    ? [settings.ConfigFile]
                    : [])
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var flatPathMap = ModelArtifactFileSelection.CreateFlatPathMap(
                requiredFiles.Concat(optionalFiles),
                settings.IncludeFileNames,
                settings.IncludeExtensions,
                settings.ExcludeFileNames,
                settings.ExcludeExtensions);
            var missingRequiredFile = requiredFiles
                .FirstOrDefault(file => !flatPathMap.ContainsKey(
                    ModelArtifactFileSelection.NormalizeRepositoryPath(file)));
            if (missingRequiredFile is not null)
            {
                throw new ThemisConfigurationException(
                    $"The configured model file filter excludes required artifact '{missingRequiredFile}'.");
            }
            if (flatPathMap.Values.Any(static path => path.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("A model artifact cannot use the reserved flat-bundle name 'manifest.json'.");

            var modelSourcePath = ModelArtifactFileSelection.NormalizeRepositoryPath(modelFile);
            var modelTarget = flatPathMap[modelSourcePath];
            var tokenizerTarget = flatPathMap[ModelArtifactFileSelection.NormalizeRepositoryPath(tokenizerFile)];
            var stagedModelPath = Path.Combine(output, modelTarget);
            File.Move(sourceModelPath, stagedModelPath, overwrite: true);

            var copiedFiles = new List<string> { modelTarget };
            foreach (var (sourcePath, targetName) in flatPathMap)
            {
                if (sourcePath.Equals(modelSourcePath, StringComparison.Ordinal))
                    continue;

                var targetPath = Path.Combine(output, targetName);
                if (localRoot is { } artifactSourceRoot)
                {
                    var sourcePathOnDisk = ResolveLocalFile(artifactSourceRoot, sourcePath);
                    if (!PathEquals(sourcePathOnDisk, targetPath))
                        File.Copy(sourcePathOnDisk, targetPath, overwrite: true);
                }
                else
                {
                    var remoteReference = reference
                        ?? throw new InvalidOperationException("The remote ONNX source reference was not initialized.");
                    var remoteDownloader = downloader
                        ?? throw new InvalidOperationException("The Hugging Face model downloader was not initialized.");
                    await remoteDownloader.DownloadFileAsync(
                        remoteReference,
                        sourcePath,
                        targetPath,
                        cancellationToken).ConfigureAwait(false);
                }

                copiedFiles.Add(targetName);
            }

            OnnxExternalDataPathRewriter.RewriteLocations(
                stagedModelPath,
                modelSourcePath,
                flatPathMap);

            var modelPath = stagedModelPath;
            RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, settings.SequenceLength);
            using var session = new InferenceSession(modelPath);
            var requiredInputs = new[] { "input_ids", "attention_mask", "marker_pos", "marker_mask", "qtype" };
            var missingInputs = requiredInputs.Where(input => !session.InputMetadata.ContainsKey(input)).ToArray();
            if (missingInputs.Length > 0)
                throw new InvalidDataException($"ONNX graph is missing RLCD inputs: {string.Join(", ", missingInputs)}.");
            if (session.OutputMetadata.Count == 0)
                throw new InvalidDataException("ONNX graph does not declare outputs.");

            var (decisionLogitsOutput, actionLogitsOutput) =
                ResolveOutputNames(session.OutputMetadata.Keys.ToArray());
            var maxOptions = ResolveMaxOptions(
                settings.MaxOptions,
                session.InputMetadata["marker_pos"].Dimensions,
                session.InputMetadata["marker_mask"].Dimensions,
                session.OutputMetadata[decisionLogitsOutput].Dimensions);
            var calibration = await ReadCalibrationAsync(
                output,
                copiedFiles,
                settings.ConfigFile,
                cancellationToken).ConfigureAwait(false);
            var contract = new RlcdOnnxModelContract
            {
                TokenIdsInput = "input_ids",
                AttentionMaskInput = "attention_mask",
                MarkerPositionsInput = "marker_pos",
                MarkerMaskInput = "marker_mask",
                QuestionTypeInput = "qtype",
                DecisionLogitsOutput = decisionLogitsOutput,
                ActionLogitsOutput = actionLogitsOutput,
                SequenceLength = settings.SequenceLength,
                MaxOptions = maxOptions,
                Temperature = calibration?.Temperature,
                TemperatureByOptions = calibration?.TemperatureByOptions
            };
            var manifest = new InferenceArtifactManifest
            {
                SchemaVersion = 1,
                ModelId = reference?.RepositoryId.Split('/').Last() ?? Path.GetFileName(output),
                Architecture = "rlcd-onnx-import",
                Runtime = "onnx",
                ContractType = "rlcd-v1",
                RlcdContractType = "rlcd-v1",
                WeightsFile = modelTarget,
                TokenizerFile = tokenizerTarget,
                TokenizerFormat = "huggingface-tokenizer-json",
                OnnxModelFile = modelTarget,
                RlcdModelContract = contract,
                InputShape = [1, settings.SequenceLength],
                OutputShapes = new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal)
                {
                    ["decision"] = [1, maxOptions],
                    ["action"] = [1, ResolveActionLogitWidth(session, decisionLogitsOutput, actionLogitsOutput)]
                },
                Files = copiedFiles.Distinct(StringComparer.Ordinal).Select(path => new InferenceArtifactFile
                {
                    Path = path,
                    Sha256 = ComputeHash(Path.Combine(output, path)),
                    ByteLength = new FileInfo(Path.Combine(output, path)).Length
                }).ToArray(),
                Source = new InferenceArtifactSource
                {
                    RepositoryId = reference?.RepositoryId ?? "local",
                    Revision = reference?.Revision ?? "local",
                    ModelFile = modelFile,
                    TokenizerFile = tokenizerFile
                }
            };

            await WriteManifestAtomicallyAsync(output, manifest, cancellationToken).ConfigureAwait(false);
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Packed ONNX model bundle {ModelId} with {ArtifactCount} artifacts",
                    manifest.ModelId,
                    manifest.Files.Count);
            Console.WriteLine($"Created Themis ONNX bundle at {output}");
        }
        finally
        {
            if (File.Exists(sourceModelPath))
                File.Delete(sourceModelPath);
        }
    }

    private static void ValidateRequest(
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

    private static async Task WriteManifestAtomicallyAsync(
        string outputDirectory,
        InferenceArtifactManifest manifest,
        CancellationToken cancellationToken)
    {
        var manifestPath = Path.Combine(outputDirectory, "manifest.json");
        var stagingPath = Path.Combine(outputDirectory, $".{Guid.NewGuid():N}.manifest");
        try
        {
            await File.WriteAllTextAsync(
                stagingPath,
                JsonSerializer.Serialize(manifest, ManifestSerializerOptions) + Environment.NewLine,
                cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(stagingPath, manifestPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(stagingPath))
                File.Delete(stagingPath);
        }
    }

    private static string ResolveLocalFile(string root, string relativePath)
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

    private static bool PathEquals(string left, string right) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>Uses explicit request values before packer defaults.</summary>
    /// <param name="request">Values supplied for this packing operation.</param>
    /// <param name="options">Configured packer defaults.</param>
    /// <returns>The resolved repository, artifact paths, revision, and filters.</returns>
    internal static (
        string Source,
        string Revision,
        string ModelFile,
        string TokenizerFile,
        string ConfigFile,
        int SequenceLength,
        int MaxOptions,
        IReadOnlyList<string> ExternalDataFiles,
        IReadOnlyList<string> IncludeFileNames,
        IReadOnlyList<string> IncludeExtensions,
        IReadOnlyList<string> ExcludeFileNames,
        IReadOnlyList<string> ExcludeExtensions) ResolveSettings(
            ModelPackRequest request,
            RlcdOnnxPackerOptions options)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);
        return (
            ResolveString(request.Source, options.DefaultRepository) ?? string.Empty,
            ResolveRevision(request.Revision, options.DefaultRevision),
            ResolveString(request.ModelFile, options.DefaultModelFile) ?? string.Empty,
            ResolveString(request.TokenizerFile, options.DefaultTokenizerFile) ?? string.Empty,
            ResolveString(request.ConfigFile, options.DefaultConfigFile) ?? string.Empty,
            request.SequenceLength ?? options.DefaultSequenceLength,
            request.MaxOptions ?? options.DefaultMaxOptions,
            ResolveList(request.ExternalDataFiles, options.ExternalDataFiles),
            ResolveList(request.IncludeFileNames, options.IncludeFileNames),
            ResolveList(request.IncludeExtensions, options.IncludeExtensions),
            ResolveList(request.ExcludeFileNames, options.ExcludeFileNames),
            ResolveList(request.ExcludeExtensions, options.ExcludeExtensions));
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

    /// <summary>Selects explicitly requested external data files before checking for a conventional sidecar.</summary>
    /// <param name="request">The packing request.</param>
    /// <param name="repositoryFiles">Files listed by the source repository.</param>
    /// <returns>The external data files to include.</returns>
    internal static IReadOnlyList<string> SelectExternalDataFiles(
        ModelPackRequest request,
        IReadOnlyCollection<string> repositoryFiles)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SelectExternalDataFiles(request.ModelFile, request.ExternalDataFiles, repositoryFiles);
    }

    /// <summary>Selects configured external data files or the model's conventional sidecar.</summary>
    /// <param name="modelFile">The repository path of the ONNX model.</param>
    /// <param name="externalDataFiles">Configured external data file paths.</param>
    /// <param name="repositoryFiles">Files listed by the source repository.</param>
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

    internal static int ResolveMaxOptions(
        int requestedMaxOptions,
        IReadOnlyList<int> markerPositionDimensions,
        IReadOnlyList<int> markerMaskDimensions,
        IReadOnlyList<int> decisionLogitsDimensions)
    {
        if (requestedMaxOptions < 2)
            throw new ArgumentOutOfRangeException(
                nameof(requestedMaxOptions),
                "RLCD models must support at least two options.");
        ArgumentNullException.ThrowIfNull(markerPositionDimensions);
        ArgumentNullException.ThrowIfNull(markerMaskDimensions);
        ArgumentNullException.ThrowIfNull(decisionLogitsDimensions);

        var fixedWidths = new[]
        {
            GetSecondDimension(markerPositionDimensions, "marker_pos"),
            GetSecondDimension(markerMaskDimensions, "marker_mask"),
            GetSecondDimension(decisionLogitsDimensions, "decision logits")
        }.Where(static width => width > 0).ToArray();
        var modelMaxOptions = fixedWidths.Length == 0
            ? requestedMaxOptions
            : fixedWidths.Min();
        if (modelMaxOptions < 2)
            throw new InvalidDataException("The RLCD ONNX graph must support at least two decision options.");

        return Math.Min(requestedMaxOptions, modelMaxOptions);
    }

    // Prefer the export's semantic head names; otherwise preserve the legacy output ordering.
    internal static (string DecisionLogitsOutput, string ActionLogitsOutput) ResolveOutputNames(
        IReadOnlyCollection<string> outputNames)
    {
        ArgumentNullException.ThrowIfNull(outputNames);
        if (outputNames.Count == 0)
            throw new InvalidDataException("ONNX graph does not declare outputs.");

        var actionOutput = outputNames.FirstOrDefault(static name =>
            name.Equals("act_logits", StringComparison.OrdinalIgnoreCase));
        var decisionOutput = outputNames.FirstOrDefault(static name =>
                                 name.Equals("logits", StringComparison.OrdinalIgnoreCase))
                             ?? outputNames.FirstOrDefault(name =>
                                 !name.Equals(actionOutput, StringComparison.Ordinal))
                             ?? outputNames.First();
        actionOutput ??= outputNames.FirstOrDefault(name =>
            !name.Equals(decisionOutput, StringComparison.Ordinal));
        actionOutput ??= decisionOutput;
        return (decisionOutput, actionOutput);
    }

    internal static string? ResolveConfigFileName(
        IReadOnlyCollection<string> files,
        string requestedConfigFile)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestedConfigFile);
        var requestedName = Path.GetFileName(requestedConfigFile);
        // Honor the selected model's config first, but still load the historical Laya config when needed.
        return files.FirstOrDefault(file =>
                   file.Equals(requestedName, StringComparison.OrdinalIgnoreCase))
               ?? files.FirstOrDefault(static file =>
                   file.Equals("laya_config.json", StringComparison.OrdinalIgnoreCase));
    }

    private static int ResolveActionLogitWidth(
        InferenceSession session,
        string decisionLogitsOutput,
        string actionOutput)
    {
        if (actionOutput.Equals(decisionLogitsOutput, StringComparison.Ordinal) ||
            !session.OutputMetadata.TryGetValue(actionOutput, out var metadata))
        {
            return 2;
        }

        if (!metadata.IsTensor ||
            metadata.Dimensions.Length != 2 ||
            metadata.Dimensions[1] > 0 && metadata.Dimensions[1] != 2)
        {
            throw new InvalidDataException(
                $"ONNX action output '{actionOutput}' must be a rank-2 tensor with two logits.");
        }

        return metadata.Dimensions[1] > 0 ? metadata.Dimensions[1] : 2;
    }

    private static int GetSecondDimension(IReadOnlyList<int> dimensions, string tensorName)
    {
        if (dimensions.Count < 2)
            throw new InvalidDataException($"RLCD tensor '{tensorName}' must have rank two or greater.");

        return dimensions[1];
    }

    private static async Task<string> DownloadAsync(
        IModelDownloader downloader,
        ModelArtifactReference reference,
        string relativePath,
        string output,
        CancellationToken cancellationToken)
    {
        var target = Path.GetFileName(relativePath);
        await downloader.DownloadFileAsync(
            reference,
            relativePath,
            Path.Combine(output, target),
            cancellationToken).ConfigureAwait(false);
        return target;
    }

    private static async Task<Calibration?> ReadCalibrationAsync(
        string output,
        IReadOnlyList<string> files,
        string requestedConfigFile,
        CancellationToken cancellationToken)
    {
        var configFile = ResolveConfigFileName(files, requestedConfigFile);
        if (configFile is null)
            return null;
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(output, configFile), cancellationToken).ConfigureAwait(false));
        var root = document.RootElement;
        var temperature = root.TryGetProperty("temperature", out var values) && values.ValueKind == JsonValueKind.Array
            ? values.EnumerateArray().Select(value => value.GetDouble()).ToArray()
            : null;
        var byOptions = root.TryGetProperty("temperature_by_options", out var grouped) && grouped.ValueKind == JsonValueKind.Object
            ? grouped.EnumerateObject().ToDictionary(item => item.Name, item => item.Value.GetDouble(), StringComparer.Ordinal)
            : null;
        return new Calibration(temperature, byOptions);
    }

    private static string ComputeHash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private sealed record Calibration(
        IReadOnlyList<double>? Temperature,
        IReadOnlyDictionary<string, double>? TemperatureByOptions);

}
