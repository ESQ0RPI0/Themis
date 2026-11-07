using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common.Exceptions;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Inference.Artifacts;
using Themis.Inference.Models;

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
}
