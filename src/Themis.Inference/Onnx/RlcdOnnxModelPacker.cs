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

/// <summary>Packs an ONNX repository using the RLCD tensor contract.</summary>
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
        ModelDownloaderResolution.EnsureDownloadsAllowed(request.AllowDownload);
        var downloader = ModelDownloaderResolution.Resolve(_services);
        if (_logger.IsEnabled(LogLevel.Information))
            _logger.LogInformation(
                "Packing ONNX model {ModelFile} from revision {Revision}",
                settings.ModelFile,
                settings.Revision);
        var output = ModelArtifactPath.ResolveUnderRoot(
            request.OutputDirectory,
            request.ModelRootDirectory ?? Environment.GetEnvironmentVariable("THEMIS_MODEL_PATH"));
        var reference = HuggingFaceModelReferenceParser.Parse(settings.Source, settings.Revision);
        Directory.CreateDirectory(output);

        var repositoryFiles = await downloader.ListFilesAsync(reference, cancellationToken).ConfigureAwait(false);
        var sourceModelPath = Path.Combine(output, $".{Guid.NewGuid():N}.source-model");
        try
        {
            await downloader.DownloadFileAsync(
                reference,
                settings.ModelFile,
                sourceModelPath,
                cancellationToken).ConfigureAwait(false);
            var graphExternalFiles = OnnxExternalDataPathRewriter.GetExternalDataSourcePaths(
                sourceModelPath,
                settings.ModelFile);
            var externalFiles = graphExternalFiles.Count > 0
                ? graphExternalFiles
                : SelectExternalDataFiles(settings.ModelFile, settings.ExternalDataFiles, repositoryFiles);

            var requiredFiles = new[] { settings.ModelFile, settings.TokenizerFile }
                .Concat(externalFiles)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            foreach (var file in requiredFiles)
            {
                if (!repositoryFiles.Contains(file, StringComparer.Ordinal))
                    throw new InvalidDataException(
                        $"Hugging Face repository '{reference.RepositoryId}' is missing required file '{file}'.");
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

            var modelSourcePath = ModelArtifactFileSelection.NormalizeRepositoryPath(settings.ModelFile);
            var modelTarget = flatPathMap[modelSourcePath];
            var tokenizerTarget = flatPathMap[ModelArtifactFileSelection.NormalizeRepositoryPath(settings.TokenizerFile)];
            var stagedModelPath = Path.Combine(output, modelTarget);
            File.Move(sourceModelPath, stagedModelPath, overwrite: true);

            var copiedFiles = new List<string> { modelTarget };
            foreach (var (sourcePath, targetName) in flatPathMap)
            {
                if (sourcePath.Equals(modelSourcePath, StringComparison.Ordinal))
                    continue;

                await downloader.DownloadFileAsync(
                    reference,
                    sourcePath,
                    Path.Combine(output, targetName),
                    cancellationToken).ConfigureAwait(false);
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
                ModelId = reference.RepositoryId.Split('/').Last(),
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
                    RepositoryId = reference.RepositoryId,
                    Revision = reference.Revision,
                    ModelFile = settings.ModelFile,
                    TokenizerFile = settings.TokenizerFile
                }
            };

            await File.WriteAllTextAsync(
                Path.Combine(output, "manifest.json"),
                JsonSerializer.Serialize(manifest, ManifestSerializerOptions) + Environment.NewLine,
                cancellationToken).ConfigureAwait(false);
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
