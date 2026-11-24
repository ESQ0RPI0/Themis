using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Onnx;

namespace Themis.TestSupport;

/// <summary>Downloads and caches pinned public RLCD bundles for integration tests.</summary>
public static class RlcdIntegrationModelBundles
{
    private const string RepositoryId = "Mattepiu/laya-onnx";
    private const string RepositoryRevision = "a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44";
    private const string TokenizerFile = "tokenizer.json";
    private const string DefaultBundleName = "mattepiu-laya-onnx-a7f385bd";
    private const string Int8BundleName = "mattepiu-laya-onnx-int8-a7f385bd";
    private const string TemplateRepositoryId = "receptron/laya-onnx";
    private const string TemplateRepositoryRevision = "d42786bdff8a7550316339c5fbf8f46caa83ea1b";
    private const string TemplateBundleName = "receptron-laya-onnx-template-d42786bd";
    private const string TemplateModelId = "receptron-laya-template-integration";
    private const string TemplateFileName = "themis-manifest-template.json";
    private const string TemplateModelFile = "laya.onnx";
    private const string TemplateTokenizerFile = "tokenizer/tokenizer.json";
    private const string TemplateConfigFile = "laya_config.json";
    private const string TemplateExternalDataFile = "laya.onnx.data";
    private const string OnnxCommunityRepositoryId = "onnx-community/laya-ONNX";
    private const string OnnxCommunityRevision = "42e2a6e3b3708c8ff5f61f4aa75c314b1449199b";
    private const string OnnxCommunityBundleName = "onnx-community-laya-onnx-fp16-42e2a6e3";
    private const string OnnxCommunityModelFile = "onnx/model_fp16.onnx";
    private const string OnnxCommunityTokenizerFile = "tokenizer.json";
    private const string OnnxCommunityConfigFile = "config.json";
    private const string OnnxCommunityExternalDataFile = "onnx/model_fp16.onnx_data";
    private const string OnnxCommunityTemplateFile = "themis-manifest-template.json";
    private const string ManifestTemplateJson = """
        {
          "modelId": "receptron-laya-template-integration",
          "architecture": "laya-onnx-template-integration",
          "rlcdModelContract": {
            "tokenIdsInput": "input_ids",
            "attentionMaskInput": "attention_mask",
            "markerPositionsInput": "marker_pos",
            "markerMaskInput": "marker_mask",
            "questionTypeInput": "qtype",
            "decisionLogitsOutput": "logits",
            "actionLogitsOutput": "logits",
            "temperature": [1.6369030475616455, 1.2514300346374512, 1.983399510383606],
            "temperatureByOptions": {
              "choice:2": 1.9063563346862793,
              "choice:3-5": 1.7601518630981445,
              "choice:6-10": 1.0000158548355103,
              "choice:11+": 0.945,
              "score:3-5": 1.2514300346374512,
              "noul:2": 1.983399510383606
            }
          }
        }
        """;
    private const string OnnxCommunityManifestTemplateJson = """
        {
          "modelId": "onnx-community-laya-onnx-fp16-integration",
          "architecture": "laya-modernbert-onnx-community",
          "rlcdModelContract": {
            "temperature": [1.6369030475616455, 1.2514300346374512, 1.983399510383606],
            "temperatureByOptions": {
              "choice:3-5": 1.7601518630981445,
              "choice:6-10": 1.0000158548355103,
              "score:3-5": 1.2514300346374512,
              "noul:2": 1.983399510383606,
              "choice:11+": 0.10058280825614929,
              "choice:2": 1.9063563346862793
            }
          }
        }
        """;
    private const string DefaultModelFile = "laya.onnx";
    private const string Int8ModelFile = "int8/laya_int8.onnx";
    private const int PublishedOptionWidth = 2;
    private const string ModelRootEnvironmentVariable = "THEMIS_MODEL_PATH";
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> BundleGates =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Ensures the requested model bundle is present in the local test cache.</summary>
    /// <param name="variant">RLCD model precision variant to prepare.</param>
    /// <param name="cancellationToken">Token used to cancel downloads and packing.</param>
    /// <returns>The absolute path to the prepared model bundle.</returns>
    public static async Task<string> EnsureBundleAsync(
        RlcdIntegrationModelVariant variant,
        CancellationToken cancellationToken = default)
    {
        var modelRoot = ResolveModelRoot();
        var (bundleName, modelFile) = variant switch
        {
            RlcdIntegrationModelVariant.Default => (DefaultBundleName, DefaultModelFile),
            RlcdIntegrationModelVariant.Int8 => (Int8BundleName, Int8ModelFile),
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unsupported RLCD model variant.")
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
                .Get(Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey)
                .PackAsync(request, cancellationToken)
                .ConfigureAwait(false);

            return bundlePath;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Downloads and packs the pinned Receptron Laya export using a custom manifest template.</summary>
    /// <param name="cancellationToken">Token used to cancel downloads and packing.</param>
    /// <returns>The absolute path to the template-configured model bundle.</returns>
    public static async Task<string> EnsureTemplateCompatibleBundleAsync(
        CancellationToken cancellationToken = default)
    {
        var modelRoot = ResolveModelRoot();
        var bundlePath = Path.Combine(modelRoot, TemplateBundleName);
        var gate = BundleGates.GetOrAdd(bundlePath, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var manifestPath = Path.Combine(bundlePath, "manifest.json");
            if (File.Exists(manifestPath))
            {
                using var cachedBundle = new InferenceArtifactBundleLoader().Load(bundlePath);
                var cachedContract = cachedBundle.Manifest.RlcdModelContract;
                if (cachedBundle.Manifest.ModelId.Equals(TemplateModelId, StringComparison.Ordinal) &&
                    cachedBundle.Manifest.Architecture.Equals(
                        "laya-onnx-template-integration",
                        StringComparison.Ordinal) &&
                    cachedContract is not null &&
                    cachedContract.DecisionLogitsOutput.Equals("logits", StringComparison.Ordinal) &&
                    cachedContract.ActionLogitsOutput.Equals(
                        cachedContract.DecisionLogitsOutput,
                        StringComparison.Ordinal))
                {
                    return bundlePath;
                }

                throw new InvalidDataException(
                    $"Cached template integration bundle '{bundlePath}' does not match the pinned model and contract.");
            }

            var services = new ServiceCollection()
                .AddThemisOnnxModelPackers()
                .AddThemisHuggingFaceModelDownloader();
            using var serviceProvider = services.BuildServiceProvider();
            var downloader = serviceProvider.GetRequiredService<IModelDownloader>();
            var reference = new ModelArtifactReference
            {
                RepositoryId = TemplateRepositoryId,
                Revision = TemplateRepositoryRevision
            };
            var repositoryFiles = await downloader.ListFilesAsync(reference, cancellationToken)
                .ConfigureAwait(false);
            var requiredFiles = new[]
            {
                TemplateModelFile,
                TemplateTokenizerFile,
                TemplateConfigFile,
                TemplateExternalDataFile
            };
            foreach (var relativePath in requiredFiles)
            {
                if (!repositoryFiles.Contains(relativePath, StringComparer.Ordinal))
                    throw new InvalidDataException(
                        $"Pinned Hugging Face model '{TemplateRepositoryId}@{TemplateRepositoryRevision}' " +
                        $"is missing required file '{relativePath}'.");

                var targetPath = Path.Combine(
                    bundlePath,
                    relativePath.Replace('/', Path.DirectorySeparatorChar));
                var targetDirectory = Path.GetDirectoryName(targetPath);
                if (targetDirectory is null)
                    throw new InvalidDataException($"Could not resolve cache directory for '{relativePath}'.");
                Directory.CreateDirectory(targetDirectory);
                await downloader.DownloadFileAsync(
                    reference,
                    relativePath,
                    targetPath,
                    cancellationToken).ConfigureAwait(false);
            }

            await File.WriteAllTextAsync(
                Path.Combine(bundlePath, TemplateFileName),
                ManifestTemplateJson,
                cancellationToken).ConfigureAwait(false);
            var request = new ModelPackRequest
            {
                Source = bundlePath,
                OutputDirectory = bundlePath,
                ModelRootDirectory = modelRoot,
                ModelFile = TemplateModelFile,
                TokenizerFile = TemplateTokenizerFile,
                ConfigFile = TemplateConfigFile,
                ManifestTemplateFile = TemplateFileName
            };
            await serviceProvider.GetRequiredService<IModelPackerRegistry>()
                .Get(Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey)
                .PackAsync(request, cancellationToken)
                .ConfigureAwait(false);

            using var packedBundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            var packedContract = packedBundle.Manifest.RlcdModelContract;
            if (!packedBundle.Manifest.ModelId.Equals(TemplateModelId, StringComparison.Ordinal) ||
                packedContract is null ||
                !packedContract.DecisionLogitsOutput.Equals("logits", StringComparison.Ordinal) ||
                !packedContract.ActionLogitsOutput.Equals(
                    packedContract.DecisionLogitsOutput,
                    StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    $"Packed template integration bundle '{bundlePath}' does not contain the requested manifest overrides.");
            }

            return bundlePath;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Packs the pinned onnx-community Laya fp16 export with explicit artifact and contract defaults.</summary>
    /// <param name="cancellationToken">Token used to cancel downloads and packing.</param>
    /// <returns>The absolute path to the configured model bundle.</returns>
    public static async Task<string> EnsureOnnxCommunityLayaBundleAsync(
        CancellationToken cancellationToken = default)
    {
        var modelRoot = ResolveModelRoot();
        var bundlePath = Path.Combine(modelRoot, OnnxCommunityBundleName);
        var gate = BundleGates.GetOrAdd(bundlePath, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var manifestPath = Path.Combine(bundlePath, "manifest.json");
            if (File.Exists(manifestPath))
            {
                using var cachedBundle = new InferenceArtifactBundleLoader().Load(bundlePath);
                if (HasConfiguredContract(
                        cachedBundle.Manifest,
                        OnnxCommunityRepositoryId,
                        OnnxCommunityRevision,
                        OnnxCommunityModelFile,
                        OnnxCommunityTokenizerFile,
                        actionLogitsOutput: "act_logits") &&
                    cachedBundle.Manifest.ModelId.Equals(
                        "onnx-community-laya-onnx-fp16-integration",
                        StringComparison.Ordinal))
                {
                    return bundlePath;
                }

                throw new InvalidDataException(
                    $"Cached onnx-community bundle '{bundlePath}' does not match the pinned model and contract.");
            }

            var services = CreateConfiguredPackerServices(
                OnnxCommunityModelFile,
                OnnxCommunityTokenizerFile,
                OnnxCommunityConfigFile,
                actionLogitsOutput: "act_logits");
            using var serviceProvider = services.BuildServiceProvider();
            var downloader = serviceProvider.GetRequiredService<IModelDownloader>();
            var reference = new ModelArtifactReference
            {
                RepositoryId = OnnxCommunityRepositoryId,
                Revision = OnnxCommunityRevision
            };
            var repositoryFiles = await downloader.ListFilesAsync(reference, cancellationToken)
                .ConfigureAwait(false);
            var requiredFiles = new[]
            {
                OnnxCommunityModelFile,
                OnnxCommunityExternalDataFile,
                OnnxCommunityTokenizerFile,
                OnnxCommunityConfigFile
            };
            foreach (var relativePath in requiredFiles)
            {
                if (!repositoryFiles.Contains(relativePath, StringComparer.Ordinal))
                {
                    throw new InvalidDataException(
                        $"Pinned Hugging Face model '{OnnxCommunityRepositoryId}@{OnnxCommunityRevision}' " +
                        $"is missing required file '{relativePath}'.");
                }

                var targetPath = Path.Combine(bundlePath, relativePath.Replace('/', Path.DirectorySeparatorChar));
                var targetDirectory = Path.GetDirectoryName(targetPath);
                if (targetDirectory is null)
                    throw new InvalidDataException($"Could not resolve cache directory for '{relativePath}'.");
                Directory.CreateDirectory(targetDirectory);
                await downloader.DownloadFileAsync(
                    reference,
                    relativePath,
                    targetPath,
                    cancellationToken).ConfigureAwait(false);
            }

            await File.WriteAllTextAsync(
                Path.Combine(bundlePath, OnnxCommunityTemplateFile),
                OnnxCommunityManifestTemplateJson,
                cancellationToken).ConfigureAwait(false);
            var request = new ModelPackRequest
            {
                Source = bundlePath,
                OutputDirectory = bundlePath,
                ModelRootDirectory = modelRoot,
                ConfigFile = OnnxCommunityConfigFile,
                ManifestTemplateFile = OnnxCommunityTemplateFile,
                SequenceLength = 512,
                MaxOptions = 32
            };
            await serviceProvider.GetRequiredService<IModelPackerRegistry>()
                .Get(Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey)
                .PackAsync(request, cancellationToken)
                .ConfigureAwait(false);

            var packedManifest = JsonSerializer.Deserialize<InferenceArtifactManifest>(
                await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false))
                ?? throw new InvalidDataException(
                    $"Packed onnx-community bundle '{bundlePath}' has an invalid manifest.");
            var manifestWithSource = packedManifest with
            {
                Source = new InferenceArtifactSource
                {
                    RepositoryId = OnnxCommunityRepositoryId,
                    Revision = OnnxCommunityRevision,
                    ModelFile = OnnxCommunityModelFile,
                    TokenizerFile = OnnxCommunityTokenizerFile
                }
            };
            await File.WriteAllTextAsync(
                manifestPath,
                JsonSerializer.Serialize(manifestWithSource, new JsonSerializerOptions { WriteIndented = true }) +
                Environment.NewLine,
                cancellationToken).ConfigureAwait(false);

            using var packedBundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            if (!HasConfiguredContract(
                    packedBundle.Manifest,
                    OnnxCommunityRepositoryId,
                    OnnxCommunityRevision,
                    OnnxCommunityModelFile,
                    OnnxCommunityTokenizerFile,
                    actionLogitsOutput: "act_logits") ||
                !packedBundle.Manifest.ModelId.Equals(
                    "onnx-community-laya-onnx-fp16-integration",
                    StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    $"Packed onnx-community bundle '{bundlePath}' does not contain its configured RLCD contract.");
            }

            return bundlePath;
        }
        finally
        {
            gate.Release();
        }
    }

    private static IServiceCollection CreateConfiguredPackerServices(
        string modelFile,
        string tokenizerFile,
        string configFile,
        string actionLogitsOutput) =>
        new ServiceCollection()
            .AddThemisOnnxModelPackers(options =>
            {
                options.DefaultModelFile = modelFile;
                options.DefaultTokenizerFile = tokenizerFile;
                options.DefaultConfigFile = configFile;
                options.DefaultSequenceLength = 512;
                options.DefaultMaxOptions = 32;
            })
            .ConfigureThemisRlcdOnnxContractDefaults(options =>
            {
                options.DefaultTokenIdsInput = "input_ids";
                options.DefaultAttentionMaskInput = "attention_mask";
                options.DefaultMarkerPositionsInput = "marker_pos";
                options.DefaultMarkerMaskInput = "marker_mask";
                options.DefaultQuestionTypeInput = "qtype";
                options.DefaultDecisionLogitsOutput = "logits";
                options.DefaultActionLogitsOutput = actionLogitsOutput;
            })
            .AddThemisHuggingFaceModelDownloader();

    private static bool HasConfiguredContract(
        InferenceArtifactManifest manifest,
        string repositoryId,
        string revision,
        string modelFile,
        string tokenizerFile,
        string actionLogitsOutput)
    {
        var contract = manifest.RlcdModelContract;
        var source = manifest.Source;
        return contract is not null &&
               source is not null &&
               source.RepositoryId.Equals(repositoryId, StringComparison.Ordinal) &&
               source.Revision.Equals(revision, StringComparison.Ordinal) &&
               source.ModelFile.Equals(modelFile, StringComparison.Ordinal) &&
               source.TokenizerFile.Equals(tokenizerFile, StringComparison.Ordinal) &&
               contract.TokenIdsInput.Equals("input_ids", StringComparison.Ordinal) &&
               contract.AttentionMaskInput.Equals("attention_mask", StringComparison.Ordinal) &&
               contract.MarkerPositionsInput.Equals("marker_pos", StringComparison.Ordinal) &&
               contract.MarkerMaskInput.Equals("marker_mask", StringComparison.Ordinal) &&
               contract.QuestionTypeInput.Equals("qtype", StringComparison.Ordinal) &&
               contract.DecisionLogitsOutput.Equals("logits", StringComparison.Ordinal) &&
               contract.ActionLogitsOutput.Equals(actionLogitsOutput, StringComparison.Ordinal);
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
            manifest.RlcdModelContract is not { } layaContract)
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

            if (!RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(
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

        var existingOutputShapes = manifest.OutputShapes
            ?? throw new InvalidDataException("The cached RLCD manifest has no output shapes.");
        var outputShapes = existingOutputShapes.ToDictionary(
            static shape => shape.Key,
            static shape => shape.Value,
            StringComparer.Ordinal);
        outputShapes["decision"] = [1, PublishedOptionWidth];

        var updatedManifest = manifest with
        {
            RlcdModelContract = layaContract with { MaxOptions = PublishedOptionWidth },
            OutputShapes = outputShapes,
            Files = files
        };
        if (!modelMetadataChanged &&
            layaContract.MaxOptions == PublishedOptionWidth &&
            existingOutputShapes.TryGetValue("decision", out var decisionShape) &&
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
                "Themis",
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
