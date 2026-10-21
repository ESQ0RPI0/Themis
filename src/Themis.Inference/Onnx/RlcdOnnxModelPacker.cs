using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.ML.OnnxRuntime;
using System.Security.Cryptography;
using System.Text.Json;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;
namespace Themis.Inference.Onnx;

/// <summary>Packs an ONNX repository using the RLCD tensor contract.</summary>
internal sealed class RlcdOnnxModelPacker(
    IServiceProvider services,
    ILogger<RlcdOnnxModelPacker>? logger = null) : IModelPacker
{
    /// <summary>The default explicit format key for RLCD ONNX bundles.</summary>
    internal const string DefaultFormatKey = "rlcd-onnx";
    private static readonly JsonSerializerOptions ManifestSerializerOptions = new()
    {
        WriteIndented = true
    };
    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));
    private readonly ILogger<RlcdOnnxModelPacker> _logger = logger ?? NullLogger<RlcdOnnxModelPacker>.Instance;

    /// <inheritdoc />
    public string FormatKey => DefaultFormatKey;

    /// <inheritdoc />
    public async Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);
        ModelDownloaderResolution.EnsureDownloadsAllowed(request.AllowDownload);
        var downloader = ModelDownloaderResolution.Resolve(_services);
        if (_logger.IsEnabled(LogLevel.Information))
            _logger.LogInformation(
                "Packing ONNX model {ModelFile} from revision {Revision}",
                request.ModelFile,
                request.Revision);
        var output = ModelArtifactPath.ResolveUnderRoot(
            request.OutputDirectory,
            request.ModelRootDirectory ?? Environment.GetEnvironmentVariable("THEMIS_MODEL_PATH"));
        var reference = HuggingFaceModelReferenceParser.Parse(request.Source, request.Revision);
        Directory.CreateDirectory(output);

        var modelTarget = await DownloadAsync(downloader, reference, request.ModelFile, output, cancellationToken)
            .ConfigureAwait(false);
        var tokenizerTarget = await DownloadAsync(downloader, reference, request.TokenizerFile, output, cancellationToken)
            .ConfigureAwait(false);
        var repositoryFiles = await downloader.ListFilesAsync(reference, cancellationToken).ConfigureAwait(false);
        var externalFiles = SelectExternalDataFiles(request, repositoryFiles);

        var copiedFiles = new List<string> { modelTarget, tokenizerTarget };
        foreach (var externalFile in externalFiles.Distinct(StringComparer.Ordinal))
            copiedFiles.Add(await DownloadAsync(
                downloader,
                reference,
                externalFile,
                output,
                cancellationToken).ConfigureAwait(false));

        foreach (var noticeFile in ModelLicenseNoticeFiles.Select(repositoryFiles))
            copiedFiles.Add(await DownloadAsync(
                downloader,
                reference,
                noticeFile,
                output,
                cancellationToken).ConfigureAwait(false));

        if (repositoryFiles.Contains(request.ConfigFile, StringComparer.Ordinal))
            copiedFiles.Add(await DownloadAsync(
                downloader,
                reference,
                request.ConfigFile,
                output,
                cancellationToken).ConfigureAwait(false));

        var modelPath = Path.Combine(output, modelTarget);
        RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, request.SequenceLength);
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
            request.MaxOptions,
            session.InputMetadata["marker_pos"].Dimensions,
            session.InputMetadata["marker_mask"].Dimensions,
            session.OutputMetadata[decisionLogitsOutput].Dimensions);
        var calibration = await ReadCalibrationAsync(
            output,
            copiedFiles,
            request.ConfigFile,
            cancellationToken).ConfigureAwait(false);
#pragma warning disable CS0618
        var contract = new LayaOnnxModelContract
        {
            TokenIdsInput = "input_ids",
            AttentionMaskInput = "attention_mask",
            MarkerPositionsInput = "marker_pos",
            MarkerMaskInput = "marker_mask",
            QuestionTypeInput = "qtype",
            DecisionLogitsOutput = decisionLogitsOutput,
            ActionLogitsOutput = actionLogitsOutput,
            SequenceLength = request.SequenceLength,
            MaxOptions = maxOptions,
            Temperature = calibration?.Temperature,
            TemperatureByOptions = calibration?.TemperatureByOptions
        };
#pragma warning restore CS0618
        var manifest = new InferenceArtifactManifest
        {
            SchemaVersion = 1,
            ModelId = reference.RepositoryId.Split('/').Last(),
            Architecture = "rlcd-onnx-import",
            Runtime = "onnx",
            ContractType = "laya-v1",
            RlcdContractType = "rlcd-v1",
            WeightsFile = modelTarget,
            TokenizerFile = tokenizerTarget,
            TokenizerFormat = "huggingface-tokenizer-json",
            OnnxModelFile = modelTarget,
            RlcdModelContract = contract,
#pragma warning disable CS0618 // Dual-write the legacy field for older bundle consumers.
            LayaModelContract = contract,
#pragma warning restore CS0618
            InputShape = [1, request.SequenceLength],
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
                ModelFile = request.ModelFile,
                TokenizerFile = request.TokenizerFile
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

    private static void ValidateRequest(ModelPackRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Source);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OutputDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ModelFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.TokenizerFile);
        if (request.SequenceLength <= 0 || request.MaxOptions < 2)
            throw new ArgumentException("Sequence length must be positive and max options must be at least two.", nameof(request));
    }

    internal static IReadOnlyList<string> SelectExternalDataFiles(
        ModelPackRequest request,
        IReadOnlyCollection<string> repositoryFiles)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(repositoryFiles);
        if (request.ExternalDataFiles.Count > 0)
            return request.ExternalDataFiles.Distinct(StringComparer.Ordinal).ToArray();

        var modelDataFile = $"{request.ModelFile}.data";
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
