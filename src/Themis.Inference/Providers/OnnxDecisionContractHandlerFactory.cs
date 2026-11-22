using Themis.Inference.Onnx;
using Themis.Inference.Tokenizers;
using Themis.Inference.Artifacts;

namespace Themis.Inference.Providers;

/// <summary>Creates the built-in handler corresponding to a validated ONNX bundle contract.</summary>
internal static class OnnxDecisionContractHandlerFactory
{
    /// <summary>Checks whether exactly one registered factory claims the supplied manifest.</summary>
    /// <param name="manifest">Manifest with common schema fields.</param>
    /// <param name="registeredFactories">Optional custom contract factories.</param>
    /// <returns><see langword="true"/> when one registered factory claims the manifest.</returns>
    public static bool HasMatchingFactory(
        InferenceArtifactManifest manifest,
        IEnumerable<IOnnxDecisionContractFactory>? registeredFactories)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var matchingFactories = FindMatchingFactories(manifest, registeredFactories);
        if (matchingFactories.Length > 1)
            throw new InvalidDataException(
                $"More than one registered ONNX decision contract factory supports model '{manifest.ModelId}'.");
        return matchingFactories.Length == 1;
    }

    /// <summary>Validates custom metadata for the matching registered factory.</summary>
    /// <param name="manifest">Manifest with common schema fields and declared artifacts.</param>
    /// <param name="registeredFactories">Optional custom contract factories.</param>
    public static void ValidateCustomManifest(
        InferenceArtifactManifest manifest,
        IEnumerable<IOnnxDecisionContractFactory>? registeredFactories)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var matchingFactories = FindMatchingFactories(manifest, registeredFactories);
        if (matchingFactories.Length > 1)
            throw new InvalidDataException(
                $"More than one registered ONNX decision contract factory supports model '{manifest.ModelId}'.");
        if (matchingFactories.Length == 1)
            matchingFactories[0].ValidateManifest(manifest);
    }

    /// <summary>Creates the single matching custom or built-in handler for a validated ONNX bundle.</summary>
    /// <param name="context">Resolved artifact and manifest data.</param>
    /// <param name="registeredFactories">Optional custom contract factories.</param>
    /// <param name="rlcdInputOptions">Token-budget settings for built-in RLCD contracts.</param>
    /// <returns>The handler responsible for the bundle's input and output semantics.</returns>
    public static IOnnxDecisionContractHandler Create(
        OnnxDecisionContractContext context,
        IEnumerable<IOnnxDecisionContractFactory>? registeredFactories,
        RlcdInputOptions rlcdInputOptions)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rlcdInputOptions);
        var manifest = context.Manifest;
        var matchingFactories = FindMatchingFactories(manifest, registeredFactories);
        if (matchingFactories.Length > 1)
            throw new InvalidDataException(
                $"More than one registered ONNX decision contract factory supports model '{manifest.ModelId}'.");
        if (matchingFactories.Length == 1)
        {
            return matchingFactories[0].Create(context)
                ?? throw new InvalidDataException(
                    $"ONNX decision contract factory for model '{manifest.ModelId}' returned null.");
        }

        var rlcdContractType = manifest.RlcdContractType ?? manifest.ContractType;
        if (rlcdContractType.Equals("rlcd-v1", StringComparison.OrdinalIgnoreCase))
        {
            return new RlcdOnnxDecisionContractHandler(
                manifest.ModelId,
                manifest.RlcdModelContract
                    ?? throw new InvalidDataException("RLCD ONNX manifests require an rlcdModelContract."),
                ThemisRlcdTokenizer.Load(
                    context.TokenizerPath
                    ?? throw new InvalidDataException("RLCD ONNX manifests require a tokenizer file.")),
                rlcdInputOptions);
        }

        if (manifest.ContractType.Equals(
                "transformers-sequence-classification-v1",
                StringComparison.OrdinalIgnoreCase))
        {
            return new TransformersOnnxDecisionContractHandler(
                manifest.ModelId,
                manifest.TransformersModelContract
                    ?? throw new InvalidDataException(
                        "Transformers ONNX manifests require transformersModelContract."),
                BpeTokenizerLoader.Load(
                    context.TokenizerPath
                    ?? throw new InvalidDataException("Transformers ONNX manifests require a tokenizer file.")));
        }

        return new TypedHeadsOnnxDecisionContractHandler(
            manifest.ModelId,
            manifest.TypedHeadsModelContract
                ?? throw new InvalidDataException("Typed-head ONNX manifests require typedHeadsModelContract."),
            BpeTokenizerLoader.Load(
                context.TokenizerPath
                ?? throw new InvalidDataException("Typed-head ONNX manifests require a tokenizer file.")));
    }

    private static IOnnxDecisionContractFactory[] FindMatchingFactories(
        InferenceArtifactManifest manifest,
        IEnumerable<IOnnxDecisionContractFactory>? registeredFactories) =>
        (registeredFactories ?? [])
            .Where(factory =>
            {
                ArgumentNullException.ThrowIfNull(factory);
                return factory.CanHandle(manifest);
            })
            .ToArray();
}
