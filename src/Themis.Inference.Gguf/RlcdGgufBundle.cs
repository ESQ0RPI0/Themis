using System.Security.Cryptography;
using System.Text.Json;
using Themis.Inference.Artifacts;

namespace Themis.Inference.Gguf.Runtime;

internal sealed class RlcdGgufBundle : IDisposable
{
    internal const string ManifestFileName = "rlcd-gguf-manifest.json";

    private static readonly JsonSerializerOptions ManifestSerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };
    private readonly string _rootPath;

    private RlcdGgufBundle(string rootPath, RlcdGgufModelManifest manifest)
    {
        _rootPath = Path.TrimEndingDirectorySeparator(rootPath);
        Manifest = manifest;
    }

    public RlcdGgufModelManifest Manifest { get; }

    public string GetArtifactPath(string relativePath)
    {
        ValidateRelativePath(relativePath);
        return InferenceArtifactPathValidator.ResolveFile(
            _rootPath,
            relativePath,
            "RLCD GGUF model artifact",
            requireExistingFile: false);
    }

    public void Dispose()
    {
    }

    public static RlcdGgufBundle Load(
        string bundlePath,
        IEnumerable<IRlcdGgufDecisionContractFactory>? contractFactories = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bundlePath);
        var rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(bundlePath));
        var manifestPath = Path.Combine(rootPath, ManifestFileName);
        if (!File.Exists(manifestPath))
            throw new InvalidDataException($"RLCD GGUF bundle '{rootPath}' has no RLCD manifest.");

        RlcdGgufModelManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<RlcdGgufModelManifest>(
                           File.ReadAllText(manifestPath),
                           ManifestSerializerOptions)
                       ?? throw new InvalidDataException("RLCD GGUF bundle manifest is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("RLCD GGUF bundle manifest is invalid.", exception);
        }

        var contractFactory = ValidateManifest(manifest, contractFactories);
        var bundle = new RlcdGgufBundle(rootPath, manifest);
        var declaredFiles = new HashSet<string>(
            InferenceArtifactPathValidator.GetPathComparer());
        foreach (var file in manifest.Files)
        {
            ValidateRelativePath(file.Path);
            if (!declaredFiles.Add(file.Path))
                throw new InvalidDataException($"RLCD GGUF manifest contains duplicate file '{file.Path}'.");
        }
        var requiredPaths = IsBuiltInContract(manifest)
            ? new[]
            {
                manifest.ModelFile,
                manifest.HeadFile
                    ?? throw new InvalidDataException("Built-in RLCD GGUF manifests require headFile."),
                manifest.TokenizerFile
                    ?? throw new InvalidDataException("Built-in RLCD GGUF manifests require tokenizerFile."),
                manifest.ConfigFile
                    ?? throw new InvalidDataException("Built-in RLCD GGUF manifests require configFile.")
            }
            : [manifest.ModelFile];
        foreach (var requiredPath in requiredPaths)
        {
            if (!declaredFiles.Contains(requiredPath))
                throw new InvalidDataException($"RLCD GGUF manifest does not declare required file '{requiredPath}'.");
        }

        foreach (var file in manifest.Files)
        {
            ValidateRelativePath(file.Path);
            var path = bundle.GetArtifactPath(file.Path);
            if (!File.Exists(path))
                throw new InvalidDataException($"RLCD GGUF bundle is missing '{file.Path}'.");
            var fileInfo = new FileInfo(path);
            if (file.ByteLength is long expectedLength && fileInfo.Length != expectedLength)
                throw new InvalidDataException($"RLCD GGUF artifact '{file.Path}' has an unexpected size.");
            if (!string.IsNullOrWhiteSpace(file.Sha256))
            {
                using var stream = File.OpenRead(path);
                var actualHash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
                if (!string.Equals(actualHash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"RLCD GGUF artifact '{file.Path}' failed SHA-256 validation.");
            }
        }
        contractFactory?.ValidateManifest(manifest);

        return bundle;
    }

    private static IRlcdGgufDecisionContractFactory? ValidateManifest(
        RlcdGgufModelManifest manifest,
        IEnumerable<IRlcdGgufDecisionContractFactory>? contractFactories)
    {
        if (manifest.SchemaVersion != 1 || string.IsNullOrWhiteSpace(manifest.Runtime))
            throw new InvalidDataException("RLCD GGUF manifest schema or runtime is unsupported.");
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.ModelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.ModelFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.ContractType);
        if (manifest.Files is null || manifest.Files.Count == 0)
            throw new InvalidDataException("RLCD GGUF manifest must declare its artifact files.");
        var isBuiltInContract = IsBuiltInContract(manifest);
        if (isBuiltInContract)
        {
            if (!string.Equals(manifest.Runtime, "llama.cpp-embeddings", StringComparison.Ordinal))
                throw new InvalidDataException("RLCD GGUF manifest schema or runtime is unsupported.");
            ArgumentException.ThrowIfNullOrWhiteSpace(manifest.HeadFile);
            ArgumentException.ThrowIfNullOrWhiteSpace(manifest.TokenizerFile);
            ArgumentException.ThrowIfNullOrWhiteSpace(manifest.ConfigFile);
            if (manifest.SequenceLength <= 0 ||
                manifest.HeadSequenceLength <= 0 ||
                manifest.HeadSequenceLength > manifest.SequenceLength ||
                manifest.HiddenSize <= 0 ||
                manifest.HeadLayers <= 0)
            {
                throw new InvalidDataException("RLCD GGUF manifest has invalid decision-head dimensions.");
            }
        }

        var matchingFactories = (contractFactories ?? [])
            .Where(factory =>
            {
                ArgumentNullException.ThrowIfNull(factory);
                return factory.CanHandle(manifest);
            })
            .ToArray();
        if (matchingFactories.Length > 1)
            throw new InvalidDataException(
                $"More than one registered GGUF decision contract factory supports model '{manifest.ModelId}'.");
        if (!isBuiltInContract && matchingFactories.Length == 0)
            throw new InvalidDataException(
                $"Unsupported GGUF decision contract '{manifest.ContractType}'.");
        return matchingFactories.SingleOrDefault();
    }

    private static bool IsBuiltInContract(RlcdGgufModelManifest manifest) =>
        manifest.ContractType.Equals("rlcd-gguf-v1", StringComparison.OrdinalIgnoreCase);

    private static void ValidateRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) ||
            Path.IsPathRooted(relativePath) ||
            relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
                .Any(static segment => segment is "." or ".."))
            throw new InvalidDataException($"Unsafe RLCD GGUF artifact path '{relativePath}'.");
    }
}
