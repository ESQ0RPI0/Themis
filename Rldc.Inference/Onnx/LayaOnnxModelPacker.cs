using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Rldc.Core.Packing;
using Rldc.Inference.Artifacts;
namespace Rldc.Inference.Onnx;

/// <summary>Packs an ONNX repository using the Laya tensor contract.</summary>
internal sealed class LayaOnnxModelPacker : IModelPacker
{
    /// <summary>The default explicit format key for Laya ONNX bundles.</summary>
    internal const string DefaultFormatKey = "laya-onnx";

    /// <inheritdoc />
    public string FormatKey => DefaultFormatKey;

    /// <inheritdoc />
    public async Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);
        var output = ModelArtifactPath.ResolveUnderRoot(
            request.OutputDirectory,
            request.ModelRootDirectory ?? Environment.GetEnvironmentVariable("RLDC_MODEL_PATH"));
        var reference = HuggingFaceReference.Parse(request.Source, request.Revision);
        Directory.CreateDirectory(output);

        using var client = new HttpClient { BaseAddress = new Uri("https://huggingface.co/") };
        var token = Environment.GetEnvironmentVariable("HF_TOKEN");
        if (!string.IsNullOrWhiteSpace(token))
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);

        var modelTarget = await DownloadAsync(client, reference, request.ModelFile, output, cancellationToken).ConfigureAwait(false);
        var tokenizerTarget = await DownloadAsync(client, reference, request.TokenizerFile, output, cancellationToken).ConfigureAwait(false);
        var repositoryFiles = await ListFilesAsync(client, reference, cancellationToken).ConfigureAwait(false);
        var externalFiles = SelectExternalDataFiles(request, repositoryFiles);

        var copiedFiles = new List<string> { modelTarget, tokenizerTarget };
        foreach (var externalFile in externalFiles.Distinct(StringComparer.Ordinal))
            copiedFiles.Add(await DownloadAsync(client, reference, externalFile, output, cancellationToken).ConfigureAwait(false));

        if (repositoryFiles.Contains(request.ConfigFile, StringComparer.Ordinal))
            copiedFiles.Add(await DownloadAsync(client, reference, request.ConfigFile, output, cancellationToken).ConfigureAwait(false));

        using var session = new InferenceSession(Path.Combine(output, modelTarget));
        var requiredInputs = new[] { "input_ids", "attention_mask", "marker_pos", "marker_mask", "qtype" };
        var missingInputs = requiredInputs.Where(input => !session.InputMetadata.ContainsKey(input)).ToArray();
        if (missingInputs.Length > 0)
            throw new InvalidDataException($"ONNX graph is missing Laya inputs: {string.Join(", ", missingInputs)}.");
        if (session.OutputMetadata.Count == 0)
            throw new InvalidDataException("ONNX graph does not declare outputs.");

        var outputNames = session.OutputMetadata.Keys.ToArray();
        var maxOptions = ResolveMaxOptions(
            request.MaxOptions,
            session.InputMetadata["marker_pos"].Dimensions,
            session.InputMetadata["marker_mask"].Dimensions,
            session.OutputMetadata[outputNames[0]].Dimensions);
        var temperatures = await ReadCalibrationAsync(output, copiedFiles, cancellationToken).ConfigureAwait(false);
        var manifest = new InferenceArtifactManifest
        {
            SchemaVersion = 1,
            ModelId = reference.RepositoryId.Split('/').Last(),
            Architecture = "laya-onnx-import",
            Runtime = "onnx",
            ContractType = "laya-v1",
            WeightsFile = modelTarget,
            TokenizerFile = tokenizerTarget,
            TokenizerFormat = "huggingface-tokenizer-json",
            OnnxModelFile = modelTarget,
            LayaModelContract = new LayaOnnxModelContract
            {
                TokenIdsInput = "input_ids",
                AttentionMaskInput = "attention_mask",
                MarkerPositionsInput = "marker_pos",
                MarkerMaskInput = "marker_mask",
                QuestionTypeInput = "qtype",
                DecisionLogitsOutput = outputNames[0],
                ActionLogitsOutput = outputNames.Length > 1 ? outputNames[1] : outputNames[0],
                SequenceLength = request.SequenceLength,
                MaxOptions = maxOptions,
                Temperature = temperatures?.Temperature,
                TemperatureByOptions = temperatures?.TemperatureByOptions
            },
            InputShape = [1, request.SequenceLength],
            OutputShapes = new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal)
            {
                ["decision"] = [1, maxOptions],
                ["action"] = [1, 2]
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
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine,
            cancellationToken).ConfigureAwait(false);
        Console.WriteLine($"Created Rldc ONNX bundle at {output}");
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
                "Laya models must support at least two options.");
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
            throw new InvalidDataException("The Laya ONNX graph must support at least two decision options.");

        return Math.Min(requestedMaxOptions, modelMaxOptions);
    }

    private static int GetSecondDimension(IReadOnlyList<int> dimensions, string tensorName)
    {
        if (dimensions.Count < 2)
            throw new InvalidDataException($"Laya tensor '{tensorName}' must have rank two or greater.");

        return dimensions[1];
    }

    private static async Task<string[]> ListFilesAsync(
        HttpClient client,
        HuggingFaceReference reference,
        CancellationToken cancellationToken)
    {
        var path = $"api/models/{reference.RepositoryId}/tree/{Uri.EscapeDataString(reference.Revision)}?recursive=true&limit=1000";
        using var response = await client.GetAsync(path, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return document.RootElement.EnumerateArray()
            .Where(static item => item.TryGetProperty("type", out var type) && type.GetString() == "file")
            .Select(item => item.GetProperty("path").GetString() ?? throw new InvalidDataException("Repository file path is missing."))
            .ToArray();
    }

    private static async Task<string> DownloadAsync(
        HttpClient client,
        HuggingFaceReference reference,
        string relativePath,
        string output,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath) ||
            relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(static segment => segment is "." or ".."))
            throw new InvalidDataException($"Unsafe model path '{relativePath}'.");

        var uri = $"{reference.RepositoryId}/resolve/{Uri.EscapeDataString(reference.Revision)}/{string.Join("/", relativePath.Split('/').Select(Uri.EscapeDataString))}";
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidDataException($"Hugging Face access was denied for '{reference.RepositoryId}'.");
        response.EnsureSuccessStatusCode();

        var target = Path.GetFileName(relativePath);
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var file = File.Create(Path.Combine(output, target));
        await input.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
        return target;
    }

    private static async Task<Calibration?> ReadCalibrationAsync(
        string output,
        IReadOnlyList<string> files,
        CancellationToken cancellationToken)
    {
        var configFile = files.FirstOrDefault(static file => file.Equals("laya_config.json", StringComparison.OrdinalIgnoreCase));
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

    private sealed record HuggingFaceReference(string RepositoryId, string Revision)
    {
        public static HuggingFaceReference Parse(string source, string defaultRevision)
        {
            if (Uri.TryCreate(source, UriKind.Absolute, out var uri))
            {
                if (!string.Equals(uri.Host, "huggingface.co", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("The model URL must point to huggingface.co.", nameof(source));
                var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (segments.Length < 2)
                    throw new ArgumentException("The Hugging Face URL must contain owner and repository.", nameof(source));
                var revision = segments.Length >= 4 && segments[2] is "tree" or "resolve" ? segments[3] : defaultRevision;
                return new($"{segments[0]}/{segments[1]}", revision);
            }

            var parts = source.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2)
                throw new ArgumentException("The source must be a Hugging Face URL or owner/name.", nameof(source));
            return new(source, defaultRevision);
        }
    }
}
