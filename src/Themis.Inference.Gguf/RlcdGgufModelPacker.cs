using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Themis.Common.Exceptions;
using Themis.Core;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;
using Themis.Inference.Tokenizers;

namespace Themis.Inference.Gguf.Runtime;

internal sealed class RlcdGgufModelPacker(
    IServiceProvider services,
    ILogger<RlcdGgufModelPacker>? logger = null,
    IOptionsMonitor<RlcdGgufPackerOptions>? packerOptions = null) : IModelPacker
{
    internal const string DefaultFormatKey = "rlcd-gguf";
    internal const string ModelPathEnvironmentVariable = "THEMIS_RLCD_GGUF_MODEL_PATH";
    private static readonly JsonSerializerOptions ManifestSerializerOptions = new()
    {
        WriteIndented = true
    };

    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));
    private readonly ILogger<RlcdGgufModelPacker> _logger = logger ?? NullLogger<RlcdGgufModelPacker>.Instance;
    private readonly RlcdGgufPackerOptions _options = packerOptions?.CurrentValue ?? new();

    public string FormatKey => DefaultFormatKey;

    public async Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OutputDirectory);
        var source = string.IsNullOrWhiteSpace(request.Source)
            ? _options.DefaultRepository
            : request.Source;
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        var revision = string.IsNullOrWhiteSpace(request.Revision)
            ? _options.DefaultRevision ?? "main"
            : request.Revision;
        var modelFile = SelectValue(request.ModelFile, _options.DefaultModelFile, "model file");
        var headFile = SelectValue(request.HeadFile, _options.DefaultHeadFile, "head file");
        var tokenizerFile = SelectValue(request.TokenizerFile, _options.DefaultTokenizerFile, "tokenizer file");
        var configFile = SelectValue(request.ConfigFile, _options.DefaultConfigFile, "configuration file");
        if (_logger.IsEnabled(LogLevel.Information))
            _logger.LogInformation(
                "Packing RLCD GGUF bundle with model file {ModelFile} at revision {Revision}",
                modelFile,
                revision);
        if (_options.SupportedModelFiles.Count > 0 &&
            !_options.SupportedModelFiles.Contains(modelFile, StringComparer.Ordinal))
        {
            throw new ThemisConfigurationException(
                $"GGUF model file '{modelFile}' is not in the configured supportedModelFiles list.");
        }

        var requiredFiles = _options.RequiredSupportingFiles
            .Concat(request.AdditionalRequiredFiles)
            .Append(modelFile)
            .Append(headFile)
            .Append(tokenizerFile)
            .Append(configFile)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var modelRoot = request.ModelRootDirectory ??
                        Environment.GetEnvironmentVariable(ModelPathEnvironmentVariable);
        if (!Path.IsPathRooted(modelRoot))
        {
            throw new ThemisConfigurationException(
                $"{ModelPathEnvironmentVariable} must contain an absolute directory path.");
        }

        var output = ModelArtifactPath.ResolveUnderRoot(
            request.OutputDirectory,
            modelRoot,
            ModelPathEnvironmentVariable);
        Directory.CreateDirectory(output);
        var isLocal = Directory.Exists(source);
        ModelArtifactReference? reference = null;
        IReadOnlyCollection<string> repositoryFiles;
        var includeNames = _options.IncludeFileNames.Concat(request.IncludeFileNames).ToArray();
        var includeExtensions = _options.IncludeExtensions.Concat(request.IncludeExtensions).ToArray();
        var excludeNames = _options.ExcludeFileNames.Concat(request.ExcludeFileNames).ToArray();
        var excludeExtensions = _options.ExcludeExtensions.Concat(request.ExcludeExtensions).ToArray();
        IReadOnlyDictionary<string, string> flatPathMap;
        if (isLocal)
        {
            var localRoot = Path.GetFullPath(source);
            repositoryFiles = Directory
                .EnumerateFiles(localRoot, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(localRoot, path).Replace('\\', '/'))
                .ToArray();
            EnsureRequiredFilesExist(requiredFiles, repositoryFiles, "local model directory");
            flatPathMap = CreateFlatPathMap(
                requiredFiles.Concat(ModelLicenseNoticeFiles.Select(repositoryFiles)),
                includeNames,
                includeExtensions,
                excludeNames,
                excludeExtensions);
            EnsureNoRequiredFilesFiltered(requiredFiles, flatPathMap);
            CopySelectedFiles(localRoot, output, flatPathMap, cancellationToken);
        }
        else
        {
            ModelDownloaderResolution.EnsureDownloadsAllowed(request.AllowDownload);
            var downloader = ModelDownloaderResolution.Resolve(_services);
            reference = HuggingFaceModelReferenceParser.Parse(
                source,
                revision);
            repositoryFiles = await downloader.ListFilesAsync(reference, cancellationToken).ConfigureAwait(false);
            EnsureRequiredFilesExist(requiredFiles, repositoryFiles, reference.RepositoryId);
            flatPathMap = CreateFlatPathMap(
                requiredFiles.Concat(ModelLicenseNoticeFiles.Select(repositoryFiles)),
                includeNames,
                includeExtensions,
                excludeNames,
                excludeExtensions);
            EnsureNoRequiredFilesFiltered(requiredFiles, flatPathMap);
            foreach (var (sourcePath, targetName) in flatPathMap)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var targetPath = InferenceArtifactPathValidator.ResolveFile(
                    output,
                    targetName,
                    "RLCD GGUF packed artifact",
                    requireExistingFile: false);
                await downloader.DownloadFileAsync(
                    reference,
                    sourcePath,
                    targetPath,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        var modelTarget = flatPathMap[ModelArtifactFileSelection.NormalizeRepositoryPath(modelFile)];
        var headTarget = flatPathMap[ModelArtifactFileSelection.NormalizeRepositoryPath(headFile)];
        var tokenizerTarget = flatPathMap[ModelArtifactFileSelection.NormalizeRepositoryPath(tokenizerFile)];
        var configTarget = flatPathMap[ModelArtifactFileSelection.NormalizeRepositoryPath(configFile)];
        ValidateGgufFile(Path.Combine(output, modelTarget));
        var tensorFile = SafeTensorFile.Load(Path.Combine(output, headTarget), readFloat32Tensors: false);
        var modelConfig = ReadHeadConfiguration(tensorFile);
        ValidateHeadTensors(tensorFile, modelConfig);
        _ = ThemisRlcdTokenizer.Load(Path.Combine(output, tokenizerTarget));
        using var externalConfig = JsonDocument.Parse(
            await File.ReadAllTextAsync(Path.Combine(output, configTarget), cancellationToken)
                .ConfigureAwait(false));
        ValidateConfigConsistency(externalConfig.RootElement, modelConfig);

        var manifest = new RlcdGgufModelManifest
        {
            ModelId = externalConfig.RootElement.TryGetProperty("model_name", out var modelName) &&
                      modelName.ValueKind is JsonValueKind.String
                ? modelName.GetString() ?? reference?.RepositoryId.Split('/').Last() ?? Path.GetFileName(output)
                : reference?.RepositoryId.Split('/').Last() ?? Path.GetFileName(output),
            ModelFile = modelTarget,
            HeadFile = headTarget,
            TokenizerFile = tokenizerTarget,
            ConfigFile = configTarget,
            SequenceLength = modelConfig.SequenceLength,
            HeadSequenceLength = modelConfig.HeadSequenceLength,
            HiddenSize = modelConfig.HiddenSize,
            HeadLayers = modelConfig.HeadLayers,
            Temperature = modelConfig.Temperature,
            TemperatureByOptions = modelConfig.TemperatureByOptions,
            Files = flatPathMap.Values.Distinct(StringComparer.Ordinal)
                .Select(file => CreateFileEntry(output, file))
                .ToArray(),
            Source = new InferenceArtifactSource
            {
                RepositoryId = reference?.RepositoryId ?? "local",
                Revision = reference?.Revision ?? "local",
                ModelFile = modelFile,
                TokenizerFile = tokenizerFile
            }
        };
        var manifestJson = JsonSerializer.Serialize(manifest, ManifestSerializerOptions) + Environment.NewLine;
        await File.WriteAllTextAsync(
            Path.Combine(output, "rlcd-gguf-manifest.json"),
            manifestJson,
            cancellationToken).ConfigureAwait(false);
        if (_logger.IsEnabled(LogLevel.Information))
            _logger.LogInformation(
                "Packed RLCD GGUF bundle {ModelId} with {ArtifactCount} artifacts",
                manifest.ModelId,
                manifest.Files.Count);
    }

    private static string SelectValue(string? requested, string? configuredDefault, string role)
    {
        var value = string.IsNullOrWhiteSpace(requested) ? configuredDefault : requested;
        return string.IsNullOrWhiteSpace(value)
            ? throw new ThemisConfigurationException(
                $"Configure the GGUF packer's {role} in RlcdGgufPackerOptions or ModelPackRequest.")
            : value;
    }

    private static void EnsureRequiredFilesExist(
        IEnumerable<string> requiredFiles,
        IReadOnlyCollection<string> repositoryFiles,
        string repositoryDescription)
    {
        var normalizedFiles = repositoryFiles
            .Select(ModelArtifactFileSelection.NormalizeRepositoryPath)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var requiredFile in requiredFiles)
        {
            var normalizedRequired = ModelArtifactFileSelection.NormalizeRepositoryPath(requiredFile);
            if (!normalizedFiles.Contains(normalizedRequired))
            {
                throw new InvalidDataException(
                    $"Model source '{repositoryDescription}' is missing required file '{requiredFile}'.");
            }
        }
    }

    private static IReadOnlyDictionary<string, string> CreateFlatPathMap(
        IEnumerable<string> paths,
        IReadOnlyCollection<string> includeNames,
        IReadOnlyCollection<string> includeExtensions,
        IReadOnlyCollection<string> excludeNames,
        IReadOnlyCollection<string> excludeExtensions) =>
        ModelArtifactFileSelection.CreateFlatPathMap(
            paths,
            includeNames,
            includeExtensions,
            excludeNames,
            excludeExtensions);

    private static void EnsureNoRequiredFilesFiltered(
        IEnumerable<string> requiredFiles,
        IReadOnlyDictionary<string, string> flatPathMap)
    {
        var excluded = requiredFiles.FirstOrDefault(file =>
            !flatPathMap.ContainsKey(ModelArtifactFileSelection.NormalizeRepositoryPath(file)));
        if (excluded is not null)
        {
            throw new ThemisConfigurationException(
                $"The configured model file filter excludes required artifact '{excluded}'.");
        }
    }

    private static void CopySelectedFiles(
        string localRoot,
        string outputRoot,
        IReadOnlyDictionary<string, string> flatPathMap,
        CancellationToken cancellationToken)
    {
        foreach (var (sourcePath, targetName) in flatPathMap)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = ResolveLocalFile(localRoot, sourcePath);
            var target = InferenceArtifactPathValidator.ResolveFile(
                outputRoot,
                targetName,
                "RLCD GGUF packed artifact",
                requireExistingFile: false);
            if (!InferenceArtifactPathValidator.GetPathComparer().Equals(source, target))
                File.Copy(source, target, overwrite: true);
        }
    }

    private static string ResolveLocalFile(string root, string relativePath)
    {
        var resolvedPath = InferenceArtifactPathValidator.ResolveFile(
            root,
            relativePath,
            "Local RLCD GGUF file",
            requireExistingFile: false);
        if (!File.Exists(resolvedPath))
            throw new FileNotFoundException(
                $"Local RLCD GGUF source is missing '{relativePath}'.",
                resolvedPath);
        return InferenceArtifactPathValidator.ResolveFile(
            root,
            relativePath,
            "Local RLCD GGUF file",
            requireExistingFile: true);
    }

    private static void ValidateGgufFile(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> magic = stackalloc byte[4];
        stream.ReadExactly(magic);
        if (!magic.SequenceEqual("GGUF"u8))
            throw new InvalidDataException($"Model file '{Path.GetFileName(path)}' is not a GGUF file.");
    }

    private static RlcdHeadConfiguration ReadHeadConfiguration(SafeTensorFile file)
    {
        if (file.Metadata.ValueKind is not JsonValueKind.Object ||
            !file.Metadata.TryGetProperty("laya.config", out var configText) ||
            configText.ValueKind is not JsonValueKind.String ||
            configText.GetString() is not { } json)
            throw new InvalidDataException("RLCD head is missing its laya.config metadata.");

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new RlcdHeadConfiguration(
            GetRequiredInt(root, "max_len"),
            GetRequiredInt(root, "head_max_len"),
            GetRequiredInt(root, "head_layers"),
            checked((int)GetRequiredFloat32Tensor(file, "type_emb.weight").Shape[1]),
            ReadTemperatures(root, "temperature"),
            ReadTemperatureBuckets(root, "temperature_by_options"));
    }

    private static void ValidateHeadTensors(SafeTensorFile file, RlcdHeadConfiguration config)
    {
        var dimension = config.HiddenSize;
        var feedForward = checked(dimension * 4);
        var layers = config.HeadLayers;
        for (var layer = 0; layer < layers; layer++)
        {
            var prefix = $"head.layers.{layer}.";
            RequireTensor(file, prefix + "linear1.weight", [feedForward, dimension]);
            RequireTensor(file, prefix + "linear1.bias", [feedForward]);
            RequireTensor(file, prefix + "linear2.weight", [dimension, feedForward]);
            RequireTensor(file, prefix + "linear2.bias", [dimension]);
            RequireTensor(file, prefix + "norm1.weight", [dimension]);
            RequireTensor(file, prefix + "norm1.bias", [dimension]);
            RequireTensor(file, prefix + "norm2.weight", [dimension]);
            RequireTensor(file, prefix + "norm2.bias", [dimension]);
            RequireTensor(file, prefix + "self_attn.in_proj_weight", [dimension * 3L, dimension]);
            RequireTensor(file, prefix + "self_attn.in_proj_bias", [dimension * 3L]);
            RequireTensor(file, prefix + "self_attn.out_proj.weight", [dimension, dimension]);
            RequireTensor(file, prefix + "self_attn.out_proj.bias", [dimension]);
        }

        RequireTensor(file, "type_emb.weight", [3, dimension]);
        RequireTensor(file, "scorer.0.weight", [dimension]);
        RequireTensor(file, "scorer.0.bias", [dimension]);
        RequireTensor(file, "scorer.1.weight", [dimension, dimension]);
        RequireTensor(file, "scorer.1.bias", [dimension]);
        RequireTensor(file, "scorer.3.weight", [1, dimension]);
        RequireTensor(file, "scorer.3.bias", [1]);
        if (config.HiddenSize % 64 != 0)
            throw new InvalidDataException("RLCD head hidden size must be divisible by its 64-wide attention heads.");
    }

    private static void RequireTensor(SafeTensorFile file, string name, IReadOnlyList<long> shape)
    {
        if (!file.Tensors.TryGetValue(name, out var tensor) ||
            !string.Equals(tensor.DataType, "F32", StringComparison.Ordinal) ||
            !tensor.Shape.SequenceEqual(shape))
            throw new InvalidDataException($"RLCD head tensor '{name}' is missing or has an unsupported shape.");
    }

    private static SafeTensor GetRequiredFloat32Tensor(SafeTensorFile file, string name)
    {
        if (!file.Tensors.TryGetValue(name, out var tensor) || tensor.DataType != "F32" || tensor.Shape.Count != 2)
            throw new InvalidDataException($"RLCD head tensor '{name}' is missing or invalid.");
        return tensor;
    }

    private static int GetRequiredInt(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var value) ||
            !value.TryGetInt32(out var result) ||
            result <= 0)
            throw new InvalidDataException($"RLCD head configuration is missing positive integer '{propertyName}'.");
        return result;
    }

    private static double[]? ReadTemperatures(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var value) || value.ValueKind is not JsonValueKind.Array)
            return null;
        var temperatures = value.EnumerateArray().Select(item => item.GetDouble()).ToArray();
        if (temperatures.Any(static temperature => !double.IsFinite(temperature) || temperature <= 0))
            throw new InvalidDataException($"RLCD head configuration contains invalid '{propertyName}' values.");
        return temperatures;
    }

    private static Dictionary<string, double>? ReadTemperatureBuckets(
        JsonElement root,
        string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var value) || value.ValueKind is not JsonValueKind.Object)
            return null;
        var temperatures = value.EnumerateObject()
            .ToDictionary(item => item.Name, item => item.Value.GetDouble(), StringComparer.Ordinal);
        if (temperatures.Values.Any(static temperature => !double.IsFinite(temperature) || temperature <= 0))
            throw new InvalidDataException($"RLCD head configuration contains invalid '{propertyName}' values.");
        return temperatures;
    }

    private static void ValidateConfigConsistency(JsonElement config, RlcdHeadConfiguration head)
    {
        if (GetRequiredInt(config, "max_len") != head.SequenceLength ||
            GetRequiredInt(config, "head_max_len") != head.HeadSequenceLength ||
            GetRequiredInt(config, "head_layers") != head.HeadLayers)
            throw new InvalidDataException(
                "RLCD decision configuration does not match the safetensors head metadata.");
    }

    private static InferenceArtifactFile CreateFileEntry(string root, string relativePath)
    {
        var path = Path.Combine(root, relativePath);
        using var stream = File.OpenRead(path);
        return new InferenceArtifactFile
        {
            Path = relativePath,
            Sha256 = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(),
            ByteLength = stream.Length
        };
    }

    private sealed record RlcdHeadConfiguration(
        int SequenceLength,
        int HeadSequenceLength,
        int HeadLayers,
        int HiddenSize,
        IReadOnlyList<double>? Temperature,
        IReadOnlyDictionary<string, double>? TemperatureByOptions);
}
