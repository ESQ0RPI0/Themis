using System.Security.Cryptography;
using System.Text.Json;

namespace Rldc.TorchSharp;

/// <summary>Loads and validates a local TorchSharp-compatible artifact bundle.</summary>
public sealed class TorchSharpArtifactBundleLoader
{
    private const int SupportedSchemaVersion = 1;

    /// <summary>Loads a bundle from a directory containing <c>manifest.json</c>.</summary>
    /// <param name="rootPath">Path to the model bundle directory.</param>
    /// <returns>A validated artifact bundle.</returns>
    public TorchSharpArtifactBundle Load(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        var fullRoot = Path.GetFullPath(rootPath);
        if (!Directory.Exists(fullRoot))
            throw new DirectoryNotFoundException($"TorchSharp model bundle directory '{fullRoot}' was not found.");

        var manifestPath = Path.Combine(fullRoot, "manifest.json");
        if (!File.Exists(manifestPath))
            throw new InvalidDataException($"TorchSharp model bundle is missing '{manifestPath}'.");

        TorchSharpArtifactManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<TorchSharpArtifactManifest>(
                File.ReadAllText(manifestPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"TorchSharp model manifest '{manifestPath}' is invalid JSON.", exception);
        }

        if (manifest is null)
            throw new InvalidDataException($"TorchSharp model manifest '{manifestPath}' is empty.");

        ValidateManifest(manifest);
        ValidateFile(fullRoot, manifest.WeightsFile, "weights");
        ValidateFile(fullRoot, manifest.TokenizerFile, "tokenizer");
        if (manifest.Runtime.Equals("onnx", StringComparison.OrdinalIgnoreCase))
            ValidateFile(fullRoot, manifest.OnnxModelFile!, "ONNX model");
        else
            ValidateFile(fullRoot, manifest.ScriptedModelFile, "scripted model");
        ValidateTokenizer(fullRoot, manifest);
        foreach (var artifact in manifest.Files)
            ValidateFile(fullRoot, artifact.Path, "declared artifact", artifact);

        return new TorchSharpArtifactBundle(fullRoot, manifest);
    }

    private static void ValidateManifest(TorchSharpArtifactManifest manifest)
    {
        if (manifest.SchemaVersion != SupportedSchemaVersion)
            throw new InvalidDataException($"Unsupported TorchSharp manifest schema version {manifest.SchemaVersion}; expected {SupportedSchemaVersion}.");
        if (string.IsNullOrWhiteSpace(manifest.ModelId))
            throw new InvalidDataException("TorchSharp manifest modelId is required.");
        if (string.IsNullOrWhiteSpace(manifest.Architecture))
            throw new InvalidDataException("TorchSharp manifest architecture is required.");
        if (!string.Equals(manifest.TokenizerFormat, "huggingface-tokenizer-json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Unsupported tokenizer format '{manifest.TokenizerFormat}'.");
        if (string.IsNullOrWhiteSpace(manifest.WeightsFile))
            throw new InvalidDataException("TorchSharp manifest weightsFile is required.");
        if (string.IsNullOrWhiteSpace(manifest.TokenizerFile))
            throw new InvalidDataException("TorchSharp manifest tokenizerFile is required.");
        var runtime = manifest.Runtime.Trim().ToLowerInvariant();
        if (runtime is not ("torchscript" or "onnx"))
            throw new InvalidDataException($"Unsupported model runtime '{manifest.Runtime}'.");
        if (runtime == "torchscript" && string.IsNullOrWhiteSpace(manifest.ScriptedModelFile))
            throw new InvalidDataException("TorchScript manifests require scriptedModelFile.");
        if (runtime == "onnx" && string.IsNullOrWhiteSpace(manifest.OnnxModelFile))
            throw new InvalidDataException("ONNX manifests require onnxModelFile.");
        if (manifest.ContractType.Equals("laya-v1", StringComparison.OrdinalIgnoreCase))
        {
            var layaContract = manifest.LayaModelContract
                ?? throw new InvalidDataException("Laya manifests require layaModelContract.");
            if (layaContract.SequenceLength <= 0 || layaContract.MaxOptions < 2)
                throw new InvalidDataException("Laya model sequenceLength and maxOptions must be positive.");
        }
        else if (manifest.ContractType.Equals("transformers-sequence-classification-v1", StringComparison.OrdinalIgnoreCase))
        {
            var transformersContract = manifest.TransformersModelContract
                ?? throw new InvalidDataException("Transformers manifests require transformersModelContract.");
            if (transformersContract.SequenceLength <= 0 || transformersContract.LabelCount <= 0)
                throw new InvalidDataException("Transformers sequenceLength and labelCount must be positive.");
            if (string.IsNullOrWhiteSpace(transformersContract.TokenIdsInput) ||
                string.IsNullOrWhiteSpace(transformersContract.AttentionMaskInput) ||
                string.IsNullOrWhiteSpace(transformersContract.LogitsOutput))
                throw new InvalidDataException("Transformers model input and output names are required.");
        }
        else if (manifest.ContractType.Equals("typed-heads", StringComparison.OrdinalIgnoreCase))
        {
            var contract = manifest.ScriptedModelContract
                ?? throw new InvalidDataException("Typed-head manifests require scriptedModelContract.");
            if (contract.SequenceLength <= 0)
                throw new InvalidDataException("TorchSharp scripted model sequenceLength must be positive.");
            if (string.IsNullOrWhiteSpace(contract.TokenIdsInput) ||
                string.IsNullOrWhiteSpace(contract.AttentionMaskInput) ||
                string.IsNullOrWhiteSpace(contract.ChoiceLogitsOutput) ||
                string.IsNullOrWhiteSpace(contract.ScoreLogitsOutput) ||
                string.IsNullOrWhiteSpace(contract.NoulLogitsOutput))
                throw new InvalidDataException("TorchSharp scripted model input and output names are required.");
        }
        else
        {
            throw new InvalidDataException(
                $"Unsupported model contract '{manifest.ContractType}'. " +
                "Supported contracts are typed-heads, laya-v1, and transformers-sequence-classification-v1.");
        }
        if (manifest.InputShape is null)
            throw new InvalidDataException("TorchSharp manifest inputShape is required.");
        ValidateShape(manifest.InputShape, "inputShape");
        if (manifest.OutputShapes is null || manifest.OutputShapes.Count == 0)
            throw new InvalidDataException("TorchSharp manifest must declare at least one output shape.");
        foreach (var (name, shape) in manifest.OutputShapes)
        {
            if (string.IsNullOrWhiteSpace(name) || shape is null)
                throw new InvalidDataException("TorchSharp manifest outputShapes contains an invalid entry.");
            ValidateShape(shape, $"outputShapes.{name}");
        }
        if (manifest.Files is null || manifest.Files.Count == 0)
            throw new InvalidDataException("TorchSharp manifest must declare its artifact files.");
    }

    private static void ValidateTokenizer(string rootPath, TorchSharpArtifactManifest manifest)
    {
        var tokenizerPath = Path.GetFullPath(Path.Combine(rootPath, manifest.TokenizerFile));
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(tokenizerPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("model", out var model) ||
                model.ValueKind != JsonValueKind.Object ||
                !model.TryGetProperty("type", out var type) ||
                type.ValueKind != JsonValueKind.String)
            {
                throw new InvalidDataException("Tokenizer JSON must contain an object model.type property.");
            }

            var modelType = type.GetString();
            if (modelType is not "BPE")
                throw new InvalidDataException($"Tokenizer JSON model type '{modelType}' is not supported by the artifact contract.");
            if (!model.TryGetProperty("vocab", out var vocabulary) ||
                vocabulary.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
            {
                throw new InvalidDataException($"Tokenizer JSON model type '{modelType}' must declare vocab.");
            }
            if (modelType == "BPE" &&
                (!model.TryGetProperty("merges", out var merges) || merges.ValueKind != JsonValueKind.Array))
            {
                throw new InvalidDataException("BPE tokenizer JSON must declare merges.");
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Tokenizer file '{manifest.TokenizerFile}' is invalid JSON.", exception);
        }
    }

    private static void ValidateShape(IReadOnlyList<long> shape, string name)
    {
        if (shape.Count == 0 || shape.Any(dimension => dimension <= 0))
            throw new InvalidDataException($"TorchSharp manifest {name} must contain only positive dimensions.");
    }

    private static void ValidateFile(
        string rootPath,
        string relativePath,
        string role,
        TorchSharpArtifactFile? expected = null)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            throw new InvalidDataException($"TorchSharp {role} path must be a non-empty relative path.");
        var fullPath = Path.GetFullPath(Path.Combine(rootPath, relativePath));
        var rootWithSeparator = rootPath.EndsWith(Path.DirectorySeparatorChar)
            ? rootPath
            : rootPath + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"TorchSharp {role} path '{relativePath}' escapes the bundle root.");
        if (!File.Exists(fullPath))
            throw new InvalidDataException($"TorchSharp {role} file '{relativePath}' is missing.");

        var info = new FileInfo(fullPath);
        if (expected?.ByteLength is long byteLength && info.Length != byteLength)
            throw new InvalidDataException($"TorchSharp artifact '{relativePath}' has length {info.Length}; expected {byteLength}.");
        if (!string.IsNullOrWhiteSpace(expected?.Sha256))
        {
            var actualHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fullPath)));
            if (!actualHash.Equals(expected.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"TorchSharp artifact '{relativePath}' has SHA-256 '{actualHash}'; expected '{expected.Sha256}'.");
        }
    }
}
