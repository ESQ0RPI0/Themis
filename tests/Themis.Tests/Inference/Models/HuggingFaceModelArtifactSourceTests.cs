using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common.Exceptions;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Models;
using Themis.Inference.Providers;
using OnnxModelPackerExtensions = Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions;

namespace Themis.Tests;

[TestClass]
public sealed class HuggingFaceModelArtifactSourceTests
{
    [TestMethod]
    public async Task ResolveAsync_WhenManifestArtifactsAreNested_FlattensFilesAndRewritesManifest()
    {
        var cacheRoot = CreateTemporaryDirectory();
        try
        {
            var manifest = CreateManifest();
            var downloader = new MemoryModelDownloader(new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(manifest),
                ["model/decision.onnx"] = [0x3A, 0x00],
                ["tokenizer/tokenizer.json"] = Encoding.UTF8.GetBytes(
                    """{"model":{"type":"BPE","vocab":{"<unk>":0},"merges":[]}}"""),
                ["weights/weights.bin"] = [1, 2, 3],
                ["docs/readme.txt"] = Encoding.UTF8.GetBytes("optional")
            });
            using var services = new ServiceCollection()
                .AddSingleton<IModelDownloader>(downloader)
                .BuildServiceProvider();
            var source = new HuggingFaceModelArtifactSource(
                new HuggingFaceModelSourceOptions
                {
                    CacheDirectory = cacheRoot,
                    AllowModelDownloads = true,
                    ExcludeExtensions = [".txt"]
                },
                services);

            var bundlePath = await source.ResolveAsync(
                new ModelArtifactReference { RepositoryId = "owner/model", Revision = "main" },
                CancellationToken.None);
            var resultManifest = JsonSerializer.Deserialize<InferenceArtifactManifest>(
                await File.ReadAllTextAsync(Path.Combine(bundlePath, "manifest.json")));

            Assert.AreEqual("decision.onnx", resultManifest!.OnnxModelFile);
            Assert.AreEqual("tokenizer.json", resultManifest.TokenizerFile);
            Assert.IsFalse(Directory.EnumerateDirectories(bundlePath).Any());
            Assert.IsFalse(File.Exists(Path.Combine(bundlePath, "readme.txt")));
            CollectionAssert.AreEquivalent(
                new[] { "decision.onnx", "tokenizer.json", "weights.bin" },
                resultManifest.Files.Select(static file => file.Path).ToArray());
            using var validatedBundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            Assert.AreEqual("fixture", validatedBundle.Manifest.ModelId);
        }
        finally
        {
            Directory.Delete(cacheRoot, recursive: true);
        }
    }

    [TestMethod]
    public async Task ResolveAsync_WhenCustomContractIsRegistered_AcceptsRemoteBundleAndCache()
    {
        var cacheRoot = CreateTemporaryDirectory();
        try
        {
            var manifest = CreateManifest() with
            {
                ContractType = "custom-fixture-v1",
                TypedHeadsModelContract = null,
                WeightsFile = null,
                TokenizerFile = null,
                InputShape = null,
                OutputShapes = null,
                Files = [new InferenceArtifactFile { Path = "model/decision.onnx" }],
                CustomMetadata = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
                {
                    ["fixtureContract"] = JsonSerializer.SerializeToElement("validated")
                }
            };
            var downloader = new MemoryModelDownloader(new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(manifest),
                ["model/decision.onnx"] = [0x3A, 0x00]
            });
            using var services = new ServiceCollection()
                .AddSingleton<IModelDownloader>(downloader)
                .BuildServiceProvider();
            var factory = new TestCustomOnnxDecisionContractFactory();
            var source = new HuggingFaceModelArtifactSource(
                new HuggingFaceModelSourceOptions
                {
                    CacheDirectory = cacheRoot,
                    AllowModelDownloads = true
                },
                services,
                contractFactories: [factory]);
            var reference = new ModelArtifactReference { RepositoryId = "owner/custom", Revision = "v1" };

            var downloadedPath = await source.ResolveAsync(reference, CancellationToken.None);
            var cachedPath = await source.ResolveAsync(reference, CancellationToken.None);

            Assert.AreEqual(downloadedPath, cachedPath);
            Assert.AreEqual(2, factory.ValidationCount);
            using var bundle = new InferenceArtifactBundleLoader(
                candidate => candidate.ContractType == "custom-fixture-v1").Load(cachedPath);
            Assert.IsNull(bundle.Manifest.TokenizerFile);
            Assert.IsNull(bundle.Manifest.InputShape);
        }
        finally
        {
            Directory.Delete(cacheRoot, recursive: true);
        }
    }

    [TestMethod]
    public async Task ResolveAsync_WhenManifestIsMissingAndPackingIsEnabled_UsesRegisteredPacker()
    {
        var cacheRoot = CreateTemporaryDirectory();
        try
        {
            var downloader = new MemoryModelDownloader(new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["model.onnx"] = [0x3A, 0x00],
                ["tokenizer.json"] = Encoding.UTF8.GetBytes(
                    """{"model":{"type":"BPE","vocab":{"<unk>":0},"merges":[]}}""")
            });
            var packer = new CapturingBundlePacker();
            using var services = new ServiceCollection()
                .AddKeyedSingleton<IModelPacker>(
                    OnnxModelPackerExtensions.RlcdOnnxFormatKey,
                    packer)
                .AddThemisOnnxModelPackers()
                .AddSingleton<IModelDownloader>(downloader)
                .BuildServiceProvider();
            var source = new HuggingFaceModelArtifactSource(
                new HuggingFaceModelSourceOptions
                {
                    CacheDirectory = cacheRoot,
                    AllowModelDownloads = true,
                    PackOnMissingManifest = true
                },
                services);

            var bundlePath = await source.ResolveAsync(
                new ModelArtifactReference { RepositoryId = "owner/model", Revision = "release-1" },
                CancellationToken.None);

            Assert.AreEqual("owner/model", packer.Request?.Source);
            Assert.AreEqual("release-1", packer.Request?.Revision);
            Assert.AreEqual(cacheRoot, packer.Request?.ModelRootDirectory);
            Assert.IsTrue(packer.Request?.AllowDownload);
            Assert.IsTrue(File.Exists(Path.Combine(bundlePath, "manifest.json")));
            using var validatedBundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            Assert.AreEqual("fixture", validatedBundle.Manifest.ModelId);
        }
        finally
        {
            Directory.Delete(cacheRoot, recursive: true);
        }
    }

    [TestMethod]
    public async Task ResolveAsync_WhenFilterExcludesRequiredTokenizer_ThrowsConfigurationException()
    {
        var cacheRoot = CreateTemporaryDirectory();
        try
        {
            var manifest = CreateManifest();
            var downloader = new MemoryModelDownloader(new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(manifest),
                ["model/decision.onnx"] = [0x3A, 0x00],
                ["tokenizer/tokenizer.json"] = Encoding.UTF8.GetBytes(
                    """{"model":{"type":"BPE","vocab":{"<unk>":0},"merges":[]}}"""),
                ["weights/weights.bin"] = [1, 2, 3],
                ["docs/readme.txt"] = Encoding.UTF8.GetBytes("optional")
            });
            using var services = new ServiceCollection()
                .AddSingleton<IModelDownloader>(downloader)
                .BuildServiceProvider();
            var source = new HuggingFaceModelArtifactSource(
                new HuggingFaceModelSourceOptions
                {
                    CacheDirectory = cacheRoot,
                    AllowModelDownloads = true,
                    ExcludeFileNames = ["tokenizer.json"]
                },
                services);

            await Assert.ThrowsExactlyAsync<ThemisConfigurationException>(() =>
                source.ResolveAsync(
                    new ModelArtifactReference { RepositoryId = "owner/model", Revision = "main" },
                    CancellationToken.None));
        }
        finally
        {
            Directory.Delete(cacheRoot, recursive: true);
        }
    }

    [TestMethod]
    public async Task ResolveAsync_WhenFilterCategoriesDiffer_UsesDistinctCacheEntries()
    {
        var cacheRoot = CreateTemporaryDirectory();
        try
        {
            var downloader = new MemoryModelDownloader(new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(CreateManifest()),
                ["model/decision.onnx"] = [0x3A, 0x00],
                ["tokenizer/tokenizer.json"] = Encoding.UTF8.GetBytes(
                    """{"model":{"type":"BPE","vocab":{"<unk>":0},"merges":[]}}"""),
                ["weights/weights.bin"] = [1, 2, 3],
                ["docs/readme.txt"] = Encoding.UTF8.GetBytes("optional")
            });
            using var services = new ServiceCollection()
                .AddSingleton<IModelDownloader>(downloader)
                .BuildServiceProvider();
            var reference = new ModelArtifactReference { RepositoryId = "owner/model", Revision = "main" };
            var byFileName = new HuggingFaceModelArtifactSource(
                new HuggingFaceModelSourceOptions
                {
                    CacheDirectory = cacheRoot,
                    AllowModelDownloads = true,
                    ExcludeFileNames = ["readme.txt"]
                },
                services);
            var byExtension = new HuggingFaceModelArtifactSource(
                new HuggingFaceModelSourceOptions
                {
                    CacheDirectory = cacheRoot,
                    AllowModelDownloads = true,
                    ExcludeExtensions = ["readme.txt"]
                },
                services);

            var firstPath = await byFileName.ResolveAsync(reference, CancellationToken.None);
            var secondPath = await byExtension.ResolveAsync(reference, CancellationToken.None);

            Assert.AreNotEqual(firstPath, secondPath);
        }
        finally
        {
            Directory.Delete(cacheRoot, recursive: true);
        }
    }

    [TestMethod]
    public async Task ResolveAsync_WhenTrustPolicyRequiresCommitAndRevisionIsBranch_ThrowsConfigurationException()
    {
        var cacheRoot = CreateTemporaryDirectory();
        try
        {
            var downloader = new MemoryModelDownloader(new Dictionary<string, byte[]>());
            using var services = new ServiceCollection()
                .AddSingleton<IModelDownloader>(downloader)
                .BuildServiceProvider();
            var source = new HuggingFaceModelArtifactSource(
                new HuggingFaceModelSourceOptions
                {
                    CacheDirectory = cacheRoot,
                    AllowModelDownloads = true,
                    TrustPolicy = new ModelArtifactTrustPolicy()
                },
                services);

            var exception = await Assert.ThrowsExactlyAsync<ThemisConfigurationException>(() =>
                source.ResolveAsync(
                    new ModelArtifactReference { RepositoryId = "owner/model", Revision = "main" },
                    CancellationToken.None));

            StringAssert.Contains(exception.Message, "immutable commit revision");
        }
        finally
        {
            Directory.Delete(cacheRoot, recursive: true);
        }
    }

    [TestMethod]
    public async Task ResolveAsync_WhenManifestDigestDoesNotMatchTrustPolicy_ThrowsConfigurationException()
    {
        var cacheRoot = CreateTemporaryDirectory();
        try
        {
            var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(CreateManifest());
            var downloader = CreateDownloader(manifestBytes);
            using var services = new ServiceCollection()
                .AddSingleton<IModelDownloader>(downloader)
                .BuildServiceProvider();
            var source = new HuggingFaceModelArtifactSource(
                new HuggingFaceModelSourceOptions
                {
                    CacheDirectory = cacheRoot,
                    AllowModelDownloads = true,
                    TrustPolicy = new ModelArtifactTrustPolicy
                    {
                        ExpectedRevision = CreateCommitRevision(),
                        ExpectedManifestSha256 = new string('0', 64)
                    }
                },
                services);

            var exception = await Assert.ThrowsExactlyAsync<ThemisConfigurationException>(() =>
                source.ResolveAsync(
                    new ModelArtifactReference
                    {
                        RepositoryId = "owner/model",
                        Revision = CreateCommitRevision()
                    },
                    CancellationToken.None));

            StringAssert.Contains(exception.Message, "manifest.json");
        }
        finally
        {
            Directory.Delete(cacheRoot, recursive: true);
        }
    }

    [TestMethod]
    public async Task ResolveAsync_WhenTrustPoliciesDiffer_UsesDistinctCacheEntries()
    {
        var cacheRoot = CreateTemporaryDirectory();
        try
        {
            var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(CreateManifest());
            var downloader = CreateDownloader(manifestBytes);
            using var services = new ServiceCollection()
                .AddSingleton<IModelDownloader>(downloader)
                .BuildServiceProvider();
            var reference = new ModelArtifactReference
            {
                RepositoryId = "owner/model",
                Revision = CreateCommitRevision()
            };
            var revisionOnly = new HuggingFaceModelArtifactSource(
                new HuggingFaceModelSourceOptions
                {
                    CacheDirectory = cacheRoot,
                    AllowModelDownloads = true,
                    TrustPolicy = new ModelArtifactTrustPolicy()
                },
                services);
            var manifestPinned = new HuggingFaceModelArtifactSource(
                new HuggingFaceModelSourceOptions
                {
                    CacheDirectory = cacheRoot,
                    AllowModelDownloads = true,
                    TrustPolicy = new ModelArtifactTrustPolicy
                    {
                        ExpectedManifestSha256 = ComputeHash(manifestBytes)
                    }
                },
                services);

            var revisionOnlyPath = await revisionOnly.ResolveAsync(reference, CancellationToken.None);
            var manifestPinnedPath = await manifestPinned.ResolveAsync(reference, CancellationToken.None);

            Assert.AreNotEqual(revisionOnlyPath, manifestPinnedPath);
        }
        finally
        {
            Directory.Delete(cacheRoot, recursive: true);
        }
    }

    [TestMethod]
    public async Task ResolveAsync_WhenTrustedCacheArtifactIsModified_IgnoresItAndReacquiresFromSource()
    {
        var cacheRoot = CreateTemporaryDirectory();
        try
        {
            var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(CreateManifest());
            var downloader = CreateDownloader(manifestBytes);
            using var services = new ServiceCollection()
                .AddSingleton<IModelDownloader>(downloader)
                .BuildServiceProvider();
            var source = new HuggingFaceModelArtifactSource(
                new HuggingFaceModelSourceOptions
                {
                    CacheDirectory = cacheRoot,
                    AllowModelDownloads = true,
                    TrustPolicy = new ModelArtifactTrustPolicy()
                },
                services);
            var reference = new ModelArtifactReference
            {
                RepositoryId = "owner/model",
                Revision = CreateCommitRevision()
            };
            var bundlePath = await source.ResolveAsync(reference, CancellationToken.None);
            var modelPath = Path.Combine(bundlePath, "decision.onnx");
            await File.WriteAllBytesAsync(modelPath, [9, 9, 9]);

            var repairedPath = await source.ResolveAsync(reference, CancellationToken.None);

            Assert.AreNotEqual(bundlePath, repairedPath);
            CollectionAssert.AreEqual(
                new byte[] { 0x3A, 0x00 },
                await File.ReadAllBytesAsync(Path.Combine(repairedPath, "decision.onnx")));
        }
        finally
        {
            Directory.Delete(cacheRoot, recursive: true);
        }
    }

    private static InferenceArtifactManifest CreateManifest() =>
        new()
        {
            SchemaVersion = 1,
            ModelId = "fixture",
            Architecture = "fixture",
            Runtime = "onnx",
            ContractType = "typed-heads",
            WeightsFile = "weights/weights.bin",
            TokenizerFile = "tokenizer/tokenizer.json",
            TokenizerFormat = "huggingface-tokenizer-json",
            OnnxModelFile = "model/decision.onnx",
            TypedHeadsModelContract = new TypedHeadsModelContract
            {
                TokenIdsInput = "input_ids",
                AttentionMaskInput = "attention_mask",
                SequenceLength = 8,
                ChoiceLogitsOutput = "choice",
                ScoreLogitsOutput = "score",
                NoulLogitsOutput = "noul"
            },
            InputShape = [1, 8],
            OutputShapes = new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal)
            {
                ["choice"] = [1, 2]
            },
            Files =
            [
                new() { Path = "weights/weights.bin" },
                new() { Path = "tokenizer/tokenizer.json" },
                new() { Path = "model/decision.onnx" },
                new() { Path = "docs/readme.txt" }
            ]
        };

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static MemoryModelDownloader CreateDownloader(byte[] manifestBytes) =>
        new(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["manifest.json"] = manifestBytes,
            ["model/decision.onnx"] = [0x3A, 0x00],
            ["tokenizer/tokenizer.json"] = Encoding.UTF8.GetBytes(
                """{"model":{"type":"BPE","vocab":{"<unk>":0},"merges":[]}}"""),
            ["weights/weights.bin"] = [1, 2, 3],
            ["docs/readme.txt"] = Encoding.UTF8.GetBytes("optional")
        });

    private static string CreateCommitRevision() => new('a', 40);

    private static string ComputeHash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private sealed class MemoryModelDownloader(IReadOnlyDictionary<string, byte[]> files) : IModelDownloader
    {
        public Task<IReadOnlyList<string>> ListFilesAsync(
            ModelArtifactReference reference,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(reference);
            return Task.FromResult<IReadOnlyList<string>>(files.Keys.ToArray());
        }

        public async Task DownloadFileAsync(
            ModelArtifactReference reference,
            string relativePath,
            string destinationPath,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(reference);
            var bytes = files[relativePath];
            var directory = Path.GetDirectoryName(destinationPath)
                ?? throw new InvalidDataException("A test download destination has no directory.");
            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(destinationPath, bytes, cancellationToken);
        }
    }

    private sealed class CapturingBundlePacker : IModelPacker
    {
        public string FormatKey => OnnxModelPackerExtensions.RlcdOnnxFormatKey;
        public ModelPackRequest? Request { get; private set; }

        public Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default)
        {
            Request = request;
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(request.OutputDirectory);
            foreach (var file in new[] { "model", "tokenizer", "weights", "docs" })
                Directory.CreateDirectory(Path.Combine(request.OutputDirectory, file));
            File.WriteAllBytes(Path.Combine(request.OutputDirectory, "model", "decision.onnx"), [0x3A, 0x00]);
            File.WriteAllText(
                Path.Combine(request.OutputDirectory, "tokenizer", "tokenizer.json"),
                """{"model":{"type":"BPE","vocab":{"<unk>":0},"merges":[]}}""");
            File.WriteAllBytes(Path.Combine(request.OutputDirectory, "weights", "weights.bin"), [1, 2, 3]);
            File.WriteAllText(Path.Combine(request.OutputDirectory, "docs", "readme.txt"), "optional");
            File.WriteAllText(
                Path.Combine(request.OutputDirectory, "manifest.json"),
                JsonSerializer.Serialize(CreateManifest()));
            return Task.CompletedTask;
        }
    }
}
