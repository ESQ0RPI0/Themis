using System.Security.Cryptography;
using System.Text.Json;
using Themis.Inference.Artifacts;

namespace Themis.Tests.Inference.Providers.Examples;

/// <summary>Writes a minimal integrity-checked manifest for a custom ONNX contract integration test.</summary>
internal static class OnnxContractTestBundleManifestWriter
{
    /// <summary>Writes a manifest and hashes the artifacts used by a custom ONNX integration test.</summary>
    /// <param name="bundleDirectory">Root directory of the model bundle.</param>
    /// <param name="modelId">Stable model identifier.</param>
    /// <param name="architecture">Architecture label stored in the manifest.</param>
    /// <param name="contractType">Custom contract type handled by the test factory.</param>
    /// <param name="onnxModelFile">Bundle-relative ONNX model path.</param>
    /// <param name="tokenizerFile">Bundle-relative tokenizer path.</param>
    /// <param name="supplementalFiles">Additional bundle-relative contract artifacts.</param>
    public static void Write(
        string bundleDirectory,
        string modelId,
        string architecture,
        string contractType,
        string onnxModelFile,
        string tokenizerFile,
        params string[] supplementalFiles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bundleDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(architecture);
        ArgumentException.ThrowIfNullOrWhiteSpace(contractType);
        ArgumentException.ThrowIfNullOrWhiteSpace(onnxModelFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenizerFile);
        ArgumentNullException.ThrowIfNull(supplementalFiles);

        var root = Path.GetFullPath(bundleDirectory);
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"ONNX test bundle '{root}' was not found.");

        var artifactPaths = new[] { onnxModelFile, tokenizerFile }
            .Concat(supplementalFiles)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var files = artifactPaths.Select(path => CreateArtifactFile(root, path)).ToArray();
        var manifest = new InferenceArtifactManifest
        {
            SchemaVersion = 1,
            ModelId = modelId,
            Architecture = architecture,
            ContractType = contractType,
            WeightsFile = onnxModelFile,
            TokenizerFile = tokenizerFile,
            OnnxModelFile = onnxModelFile,
            InputShape = [1],
            OutputShapes = new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal)
            {
                ["output"] = [1]
            },
            Files = files
        };
        var manifestPath = Path.Combine(root, "manifest.json");
        File.WriteAllText(
            manifestPath,
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static InferenceArtifactFile CreateArtifactFile(string root, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            throw new InvalidDataException("ONNX test artifact paths must be non-empty and bundle-relative.");
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
        var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"ONNX test artifact path '{relativePath}' escapes its bundle.");
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"ONNX test artifact '{relativePath}' was not found.", fullPath);

        using var stream = File.OpenRead(fullPath);
        return new InferenceArtifactFile
        {
            Path = relativePath,
            Sha256 = Convert.ToHexString(SHA256.HashData(stream)),
            ByteLength = stream.Length
        };
    }
}
