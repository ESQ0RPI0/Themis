using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Onnx;

namespace Themis.TestSupport;

/// <summary>Downloads and caches pinned public Laya bundles for integration tests.</summary>
public static class LayaIntegrationModelBundles
{
    private const string RepositoryId = "Mattepiu/laya-onnx";
    private const string RepositoryRevision = "a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44";
    private const string TokenizerFile = "tokenizer.json";
    private const string DefaultBundleName = "mattepiu-laya-onnx-a7f385bd";
    private const string Int8BundleName = "mattepiu-laya-onnx-int8-a7f385bd";
    private const string DefaultModelFile = "laya.onnx";
    private const string Int8ModelFile = "int8/laya_int8.onnx";
    private const int PublishedOptionWidth = 2;
    private const string ModelRootEnvironmentVariable = "THEMIS_MODEL_PATH";
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> BundleGates =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Ensures the requested model bundle is present in the local test cache.</summary>
    /// <param name="variant">Laya model precision variant to prepare.</param>
    /// <param name="cancellationToken">Token used to cancel downloads and packing.</param>
    /// <returns>The absolute path to the prepared model bundle.</returns>
    public static async Task<string> EnsureBundleAsync(
        LayaIntegrationModelVariant variant,
        CancellationToken cancellationToken = default)
    {
        var modelRoot = ResolveModelRoot();
        var (bundleName, modelFile) = variant switch
        {
            LayaIntegrationModelVariant.Default => (DefaultBundleName, DefaultModelFile),
            LayaIntegrationModelVariant.Int8 => (Int8BundleName, Int8ModelFile),
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unsupported Laya model variant.")
        };
        var bundlePath = Path.Combine(modelRoot, bundleName);
        var gate = BundleGates.GetOrAdd(bundlePath, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var manifestPath = Path.Combine(bundlePath, "manifest.json");
            if (File.Exists(manifestPath) &&
                await UpdateCachedManifestAsync(manifestPath, modelFile, cancellationToken).ConfigureAwait(false))
                return bundlePath;

            var services = new ServiceCollection()
                .AddThemisOnnxModelPackers()
                .AddThemisHuggingFaceModelDownloader();
            using var serviceProvider = services.BuildServiceProvider();
            var request = new ModelPackRequest
            {
                Source = RepositoryId,
                Revision = RepositoryRevision,
                OutputDirectory = bundlePath,
                ModelRootDirectory = modelRoot,
                ModelFile = modelFile,
                TokenizerFile = TokenizerFile,
                AllowDownload = true
            };
            await serviceProvider.GetRequiredService<IModelPackerRegistry>()
                .Get(Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey)
                .PackAsync(request, cancellationToken)
                .ConfigureAwait(false);

            return bundlePath;
        }
        finally
        {
            gate.Release();
        }
    }

    private static async Task<bool> UpdateCachedManifestAsync(
        string manifestPath,
        string modelFile,
        CancellationToken cancellationToken)
    {
        var manifest = JsonSerializer.Deserialize<InferenceArtifactManifest>(
            await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false));
        if (manifest?.Source is not { } source ||
            !string.Equals(source.RepositoryId, RepositoryId, StringComparison.Ordinal) ||
            !string.Equals(source.Revision, RepositoryRevision, StringComparison.Ordinal) ||
            !string.Equals(source.ModelFile, modelFile, StringComparison.Ordinal) ||
            !string.Equals(source.TokenizerFile, TokenizerFile, StringComparison.Ordinal) ||
            manifest.LayaModelContract is not { } layaContract)
        {
            return false;
        }

        var files = manifest.Files.ToArray();
        var modelMetadataChanged = false;
        if (string.Equals(modelFile, DefaultModelFile, StringComparison.Ordinal))
        {
            var modelFileIndex = Array.FindIndex(files, file =>
                string.Equals(file.Path, modelFile, StringComparison.Ordinal));
            if (modelFileIndex < 0)
                return false;

            var bundleDirectory = Path.GetDirectoryName(manifestPath)
                ?? throw new InvalidDataException("The cached model manifest has no bundle directory.");
            var modelPath = Path.Combine(bundleDirectory, modelFile);
            if (!File.Exists(modelPath))
                return false;

            if (!LayaDirectMlModelCompatibilityPatcher.EnsurePatched(
                    modelPath,
                    layaContract.SequenceLength))
            {
                return false;
            }

            await using var modelStream = File.OpenRead(modelPath);
            var modelHash = Convert.ToHexString(await SHA256.HashDataAsync(
                    modelStream,
                    cancellationToken).ConfigureAwait(false))
                .ToLowerInvariant();
            modelMetadataChanged = files[modelFileIndex].ByteLength != modelStream.Length ||
                                  !string.Equals(
                                      files[modelFileIndex].Sha256,
                                      modelHash,
                                      StringComparison.OrdinalIgnoreCase);
            files[modelFileIndex] = files[modelFileIndex] with
            {
                Sha256 = modelHash,
                ByteLength = modelStream.Length
            };
        }

        var outputShapes = manifest.OutputShapes.ToDictionary(
            static shape => shape.Key,
            static shape => shape.Value,
            StringComparer.Ordinal);
        outputShapes["decision"] = [1, PublishedOptionWidth];

        var updatedManifest = manifest with
        {
            LayaModelContract = layaContract with { MaxOptions = PublishedOptionWidth },
            OutputShapes = outputShapes,
            Files = files
        };
        if (!modelMetadataChanged &&
            layaContract.MaxOptions == PublishedOptionWidth &&
            manifest.OutputShapes.TryGetValue("decision", out var decisionShape) &&
            decisionShape.SequenceEqual([1L, (long)PublishedOptionWidth]))
        {
            return true;
        }

        await File.WriteAllTextAsync(
            manifestPath,
            JsonSerializer.Serialize(updatedManifest, new JsonSerializerOptions { WriteIndented = true }) +
            Environment.NewLine,
            cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static string ResolveModelRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable(ModelRootEnvironmentVariable);
        var modelRoot = string.IsNullOrWhiteSpace(configuredRoot)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Rldc",
                "test-models")
            : configuredRoot;
        if (!Path.IsPathRooted(modelRoot))
        {
            throw new InvalidOperationException(
                $"{ModelRootEnvironmentVariable} must contain an absolute directory path.");
        }

        var fullModelRoot = Path.GetFullPath(modelRoot);
        Directory.CreateDirectory(fullModelRoot);
        return fullModelRoot;
    }
}
