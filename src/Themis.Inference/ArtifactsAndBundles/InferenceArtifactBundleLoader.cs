using System.Security.Cryptography;
using System.Text.Json;

namespace Themis.Inference.Artifacts;

/// <summary>Loads and validates a local ONNX artifact bundle.</summary>
public sealed class InferenceArtifactBundleLoader
{
    private const int SupportedSchemaVersion = 1;
    private readonly Func<InferenceArtifactManifest, bool>? _customContractValidator;
    private readonly Action<InferenceArtifactManifest>? _customManifestValidator;
    private static readonly JsonSerializerOptions ManifestSerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>Creates a loader that accepts only built-in manifest contract types.</summary>
    public InferenceArtifactBundleLoader()
    {
    }

    /// <summary>Creates a loader that also accepts manifest contracts claimed by a registered provider factory.</summary>
    /// <param name="customContractValidator">Returns whether a custom factory supports the supplied manifest.</param>
    public InferenceArtifactBundleLoader(Func<InferenceArtifactManifest, bool> customContractValidator)
    {
        _customContractValidator = customContractValidator
            ?? throw new ArgumentNullException(nameof(customContractValidator));
    }

    /// <summary>Creates a loader that validates custom contracts after shared artifact checks.</summary>
    /// <param name="customContractValidator">Returns whether a registered factory claims the supplied manifest.</param>
    /// <param name="customManifestValidator">Validates factory-specific metadata after artifact integrity checks.</param>
    public InferenceArtifactBundleLoader(
        Func<InferenceArtifactManifest, bool> customContractValidator,
        Action<InferenceArtifactManifest> customManifestValidator)
        : this(customContractValidator)
    {
        _customManifestValidator = customManifestValidator
            ?? throw new ArgumentNullException(nameof(customManifestValidator));
    }

    /// <summary>Loads a bundle from a directory containing <c>manifest.json</c>.</summary>
    /// <param name="rootPath">Path to the model bundle directory.</param>
    /// <returns>A validated artifact bundle.</returns>
    public InferenceArtifactBundle Load(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        var fullRoot = Path.GetFullPath(rootPath);
        if (!Directory.Exists(fullRoot))
            throw new DirectoryNotFoundException($"ONNX model bundle directory '{fullRoot}' was not found.");

        var manifestPath = Path.Combine(fullRoot, "manifest.json");
        if (!File.Exists(manifestPath))
            throw new InvalidDataException($"ONNX model bundle is missing '{manifestPath}'.");

        InferenceArtifactManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<InferenceArtifactManifest>(
                File.ReadAllText(manifestPath),
                ManifestSerializerOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"ONNX model manifest '{manifestPath}' is invalid JSON.", exception);
        }

        if (manifest is null)
            throw new InvalidDataException($"ONNX model manifest '{manifestPath}' is empty.");

        var hasCustomContract = ValidateManifest(manifest, _customContractValidator);
        if (!string.IsNullOrWhiteSpace(manifest.WeightsFile))
            ValidateFile(fullRoot, manifest.WeightsFile, "weights");
        if (!string.IsNullOrWhiteSpace(manifest.TokenizerFile))
            ValidateFile(fullRoot, manifest.TokenizerFile, "tokenizer");
        ValidateFile(fullRoot, manifest.OnnxModelFile, "ONNX model");
        if (IsBuiltInContract(manifest))
            ValidateTokenizer(fullRoot, manifest);
        var declaredPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var artifact in manifest.Files)
        {
            if (!declaredPaths.Add(artifact.Path))
                throw new InvalidDataException(
                    $"ONNX manifest contains duplicate artifact path '{artifact.Path}'.");
            ValidateFile(fullRoot, artifact.Path, "declared artifact", artifact);
        }
        foreach (var rolePath in new[]
                 {
                     manifest.OnnxModelFile,
                     manifest.WeightsFile,
                     manifest.TokenizerFile
                 }.Where(static path => !string.IsNullOrWhiteSpace(path)).OfType<string>())
        {
            if (!declaredPaths.Contains(rolePath))
                throw new InvalidDataException(
                    $"ONNX manifest does not declare required role file '{rolePath}' in files.");
        }
        if (hasCustomContract)
            _customManifestValidator?.Invoke(manifest);

        return new InferenceArtifactBundle(fullRoot, manifest);
    }

    private static bool ValidateManifest(
        InferenceArtifactManifest manifest,
        Func<InferenceArtifactManifest, bool>? customContractValidator)
    {
        if (manifest.SchemaVersion != SupportedSchemaVersion)
            throw new InvalidDataException($"Unsupported ONNX manifest schema version {manifest.SchemaVersion}; expected {SupportedSchemaVersion}.");
        if (string.IsNullOrWhiteSpace(manifest.ModelId))
            throw new InvalidDataException("ONNX manifest modelId is required.");
        if (string.IsNullOrWhiteSpace(manifest.Architecture))
            throw new InvalidDataException("ONNX manifest architecture is required.");
        if (string.IsNullOrWhiteSpace(manifest.ContractType))
            throw new InvalidDataException("ONNX manifest contractType is required.");
        var runtime = manifest.Runtime?.Trim().ToLowerInvariant();
        if (runtime != "onnx")
            throw new InvalidDataException($"Unsupported model runtime '{manifest.Runtime}'. Only ONNX models are supported.");
        if (string.IsNullOrWhiteSpace(manifest.OnnxModelFile))
            throw new InvalidDataException("ONNX manifests require onnxModelFile.");
        var contractType = manifest.RlcdContractType ?? manifest.ContractType;
        var builtInContract = IsBuiltInContract(manifest);
        if (builtInContract)
        {
            if (string.IsNullOrWhiteSpace(manifest.WeightsFile))
                throw new InvalidDataException("Built-in ONNX manifests require weightsFile.");
            if (string.IsNullOrWhiteSpace(manifest.TokenizerFile))
                throw new InvalidDataException("Built-in ONNX manifests require tokenizerFile.");
            if (!string.Equals(
                    manifest.TokenizerFormat,
                    "huggingface-tokenizer-json",
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"Unsupported tokenizer format '{manifest.TokenizerFormat}'.");
            }
        }
        if (contractType.Equals("rlcd-v1", StringComparison.OrdinalIgnoreCase))
        {
            var rlcdContract = manifest.RlcdModelContract
                ?? throw new InvalidDataException("RLCD manifests require an RLCD model contract.");
            if (rlcdContract.SequenceLength <= 0 || rlcdContract.MaxOptions < 2)
                throw new InvalidDataException("RLCD model sequenceLength and maxOptions must be positive.");
        }
        else if (contractType.Equals("transformers-sequence-classification-v1", StringComparison.OrdinalIgnoreCase))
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
        else if (contractType.Equals("typed-heads", StringComparison.OrdinalIgnoreCase))
        {
            var contract = manifest.TypedHeadsModelContract
                ?? throw new InvalidDataException("Typed-head manifests require typedHeadsModelContract.");
            if (contract.SequenceLength <= 0)
                throw new InvalidDataException("Typed-head ONNX model sequenceLength must be positive.");
            if (string.IsNullOrWhiteSpace(contract.TokenIdsInput) ||
                string.IsNullOrWhiteSpace(contract.AttentionMaskInput) ||
                string.IsNullOrWhiteSpace(contract.ChoiceLogitsOutput) ||
                string.IsNullOrWhiteSpace(contract.ScoreLogitsOutput) ||
                string.IsNullOrWhiteSpace(contract.NoulLogitsOutput))
                throw new InvalidDataException("Typed-head ONNX model input and output names are required.");
        }
        var hasCustomContract = customContractValidator?.Invoke(manifest) ?? false;
        if (!builtInContract && !hasCustomContract)
        {
            throw new InvalidDataException(
                $"Unsupported model contract '{contractType}'. " +
                "The manifest must declare a built-in contract or be supported by a registered custom contract factory.");
        }
        if (manifest.InputShape is null)
        {
            if (builtInContract)
                throw new InvalidDataException("Built-in ONNX manifests require inputShape.");
        }
        else
        {
            ValidateShape(manifest.InputShape, "inputShape");
        }
        if (manifest.OutputShapes is null || manifest.OutputShapes.Count == 0)
        {
            if (builtInContract)
                throw new InvalidDataException("Built-in ONNX manifests must declare output shapes.");
        }
        else foreach (var (name, shape) in manifest.OutputShapes)
        {
            if (string.IsNullOrWhiteSpace(name) || shape is null)
                throw new InvalidDataException("ONNX manifest outputShapes contains an invalid entry.");
            ValidateShape(shape, $"outputShapes.{name}");
        }
        if (manifest.Files is null || manifest.Files.Count == 0)
            throw new InvalidDataException("ONNX manifest must declare its artifact files.");
        return hasCustomContract;
    }

    private static bool IsBuiltInContract(InferenceArtifactManifest manifest)
    {
        var contractType = manifest.RlcdContractType ?? manifest.ContractType;
        return contractType.Equals("rlcd-v1", StringComparison.OrdinalIgnoreCase) ||
               contractType.Equals("transformers-sequence-classification-v1", StringComparison.OrdinalIgnoreCase) ||
               contractType.Equals("typed-heads", StringComparison.OrdinalIgnoreCase);
    }

    private static void ValidateTokenizer(string rootPath, InferenceArtifactManifest manifest)
    {
        var tokenizerFile = manifest.TokenizerFile
            ?? throw new InvalidDataException("Built-in ONNX manifests require tokenizerFile.");
        var tokenizerPath = Path.GetFullPath(Path.Combine(rootPath, tokenizerFile));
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
            throw new InvalidDataException($"Tokenizer file '{tokenizerFile}' is invalid JSON.", exception);
        }
    }

    private static void ValidateShape(IReadOnlyList<long> shape, string name)
    {
        if (shape.Count == 0 || shape.Any(dimension => dimension <= 0))
            throw new InvalidDataException($"ONNX manifest {name} must contain only positive dimensions.");
    }

    private static void ValidateFile(
        string rootPath,
        string relativePath,
        string role,
        InferenceArtifactFile? expected = null)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            throw new InvalidDataException($"ONNX {role} path must be a non-empty relative path.");
        var fullPath = Path.GetFullPath(Path.Combine(rootPath, relativePath));
        var rootWithSeparator = rootPath.EndsWith(Path.DirectorySeparatorChar)
            ? rootPath
            : rootPath + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"ONNX {role} path '{relativePath}' escapes the bundle root.");
        if (!File.Exists(fullPath))
            throw new InvalidDataException($"ONNX {role} file '{relativePath}' is missing.");

        var info = new FileInfo(fullPath);
        if (expected?.ByteLength is long byteLength && info.Length != byteLength)
            throw new InvalidDataException($"ONNX artifact '{relativePath}' has length {info.Length}; expected {byteLength}.");
        if (!string.IsNullOrWhiteSpace(expected?.Sha256))
        {
            using var stream = File.OpenRead(fullPath);
            var actualHash = Convert.ToHexString(SHA256.HashData(stream));
            if (!actualHash.Equals(expected.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"ONNX artifact '{relativePath}' has SHA-256 '{actualHash}'; expected '{expected.Sha256}'.");
        }
    }
}
