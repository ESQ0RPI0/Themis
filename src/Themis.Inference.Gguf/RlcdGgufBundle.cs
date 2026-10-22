using System.Security.Cryptography;
using System.Text.Json;

namespace Themis.Inference.Gguf.Runtime;

internal sealed class RlcdGgufBundle : IDisposable
{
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
        var path = Path.GetFullPath(Path.Combine(_rootPath, relativePath));
        if (!path.StartsWith(_rootPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Model artifact '{relativePath}' escapes its bundle.");
        return path;
    }

    public void Dispose()
    {
    }

    public static RlcdGgufBundle Load(string bundlePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bundlePath);
        var rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(bundlePath));
        var manifestPath = Path.Combine(rootPath, "rlcd-gguf-manifest.json");
        if (!File.Exists(manifestPath))
            manifestPath = Path.Combine(rootPath, "laya-gguf-manifest.json");
        if (!File.Exists(manifestPath))
            throw new InvalidDataException($"RLCD GGUF bundle '{rootPath}' has no RLCD or legacy manifest.");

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

        ValidateManifest(manifest);
        var bundle = new RlcdGgufBundle(rootPath, manifest);
        var declaredFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            ValidateRelativePath(file.Path);
            if (!declaredFiles.Add(file.Path))
                throw new InvalidDataException($"RLCD GGUF manifest contains duplicate file '{file.Path}'.");
        }
        foreach (var requiredPath in new[]
                 {
                     manifest.ModelFile,
                     manifest.HeadFile,
                     manifest.TokenizerFile,
                     manifest.ConfigFile
                 })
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

        return bundle;
    }

    private static void ValidateManifest(RlcdGgufModelManifest manifest)
    {
        if (manifest.SchemaVersion != 1 ||
            !string.Equals(manifest.Runtime, "llama.cpp-embeddings", StringComparison.Ordinal))
            throw new InvalidDataException("RLCD GGUF manifest schema or runtime is unsupported.");
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.ModelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.ModelFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.HeadFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.TokenizerFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.ConfigFile);
        if (manifest.SequenceLength <= 0 ||
            manifest.HeadSequenceLength <= 0 ||
            manifest.HeadSequenceLength > manifest.SequenceLength ||
            manifest.HiddenSize <= 0 ||
            manifest.HeadLayers <= 0 ||
            manifest.Files is null ||
            manifest.Files.Count == 0)
        {
            throw new InvalidDataException("RLCD GGUF manifest has invalid dimensions or no declared files.");
        }
    }

    private static void ValidateRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) ||
            Path.IsPathRooted(relativePath) ||
            relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
                .Any(static segment => segment is "." or ".."))
            throw new InvalidDataException($"Unsafe RLCD GGUF artifact path '{relativePath}'.");
    }
}
