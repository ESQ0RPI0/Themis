using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;
using Themis.Inference.Gguf;

namespace Themis.Tests;

[TestClass]
public sealed class RlcdGgufModelTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void Initialize()
    {
        _root = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [TestMethod]
    public void SafeTensorFile_WhenHeaderAndFloat32TensorAreValid_ReadsMetadataAndWeights()
    {
        var tensorPath = Path.Combine(_root, "fixture.safetensors");
        var header = JsonSerializer.SerializeToUtf8Bytes(new
        {
            __metadata__ = new Dictionary<string, string> { ["laya.config"] = "{\"head_layers\":1}" },
            weights = new
            {
                dtype = "F32",
                shape = new[] { 2 },
                data_offsets = new[] { 0, 8 }
            }
        });
        using (var stream = File.Create(tensorPath))
        {
            Span<byte> headerLength = stackalloc byte[sizeof(ulong)];
            BinaryPrimitives.WriteUInt64LittleEndian(headerLength, (ulong)header.Length);
            stream.Write(headerLength);
            stream.Write(header);
            Span<byte> values = stackalloc byte[2 * sizeof(float)];
            BinaryPrimitives.WriteInt32LittleEndian(values, BitConverter.SingleToInt32Bits(1.25f));
            BinaryPrimitives.WriteInt32LittleEndian(values[sizeof(float)..], BitConverter.SingleToInt32Bits(-2.5f));
            stream.Write(values);
        }

        var tensorFile = SafeTensorFile.Load(tensorPath, readFloat32Tensors: true);

        Assert.AreEqual("{\"head_layers\":1}", tensorFile.Metadata.GetProperty("laya.config").GetString());
        CollectionAssert.AreEqual(new[] { 1.25f, -2.5f }, tensorFile.Tensors["weights"].Float32Values);
    }

    [TestMethod]
    public void RlcdGgufBundle_WhenManifestAndHashesAreValid_LoadsBundle()
    {
        CreateBundle();

        using var bundle = RlcdGgufBundle.Load(_root);

        Assert.AreEqual("rl-agent", bundle.Manifest.ModelId);
        Assert.AreEqual(Path.Combine(_root, "laya-Q8_0.gguf"), bundle.GetArtifactPath("laya-Q8_0.gguf"));
    }

    [TestMethod]
    public void RlcdGgufBundle_WhenCanonicalManifestIsProvided_LoadsBundle()
    {
        CreateBundle();
        File.Move(
            Path.Combine(_root, "laya-gguf-manifest.json"),
            Path.Combine(_root, "rlcd-gguf-manifest.json"));

        using var bundle = RlcdGgufBundle.Load(_root);

        Assert.AreEqual("rl-agent", bundle.Manifest.ModelId);
    }

    [TestMethod]
    public void RlcdGgufBundle_WhenArtifactWasChanged_RejectsBundle()
    {
        CreateBundle();
        File.WriteAllText(Path.Combine(_root, "tokenizer.json"), "changed");

        Assert.ThrowsExactly<InvalidDataException>(() => RlcdGgufBundle.Load(_root));
    }

    [TestMethod]
    public async Task RlcdGgufPacker_WhenGivenLocalArtifacts_CreatesValidatedBundleWithoutDownloader()
    {
        var source = Path.Combine(_root, "source");
        var outputRoot = Path.Combine(_root, "output");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(outputRoot);
        CreateLocalSourceArtifacts(source);
        using var services = new ServiceCollection().BuildServiceProvider();
        var packer = new RlcdGgufModelPacker(services);

        await packer.PackAsync(new ModelPackRequest
        {
            Source = source,
            OutputDirectory = "bundle",
            ModelRootDirectory = outputRoot
        });

        using var bundle = RlcdGgufBundle.Load(Path.Combine(outputRoot, "bundle"));
        Assert.AreEqual("fixture-laya", bundle.Manifest.ModelId);
        Assert.AreEqual(RlcdGgufModelPacker.DefaultModelFile, bundle.Manifest.ModelFile);
        Assert.AreEqual(64, bundle.Manifest.HiddenSize);
        Assert.IsTrue(File.Exists(Path.Combine(outputRoot, "bundle", "rlcd-gguf-manifest.json")));
        Assert.IsTrue(File.Exists(Path.Combine(outputRoot, "bundle", "laya-gguf-manifest.json")));
    }

    [TestMethod]
    public async Task RlcdGgufPacker_WhenSourceContainsLicenseNotices_CopiesThemIntoBundle()
    {
        var source = Path.Combine(_root, "source");
        var outputRoot = Path.Combine(_root, "output");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(outputRoot);
        CreateLocalSourceArtifacts(source);
        const string licenseText = "Model license text";
        const string noticeText = "Attribution notice";
        File.WriteAllText(Path.Combine(source, "LICENSE"), licenseText);
        File.WriteAllText(Path.Combine(source, "NOTICE.md"), noticeText);
        using var services = new ServiceCollection().BuildServiceProvider();
        var packer = new RlcdGgufModelPacker(services);

        await packer.PackAsync(new ModelPackRequest
        {
            Source = source,
            OutputDirectory = "bundle",
            ModelRootDirectory = outputRoot
        });

        var bundlePath = Path.Combine(outputRoot, "bundle");
        using var bundle = RlcdGgufBundle.Load(bundlePath);
        Assert.AreEqual(licenseText, File.ReadAllText(Path.Combine(bundlePath, "LICENSE")));
        Assert.AreEqual(noticeText, File.ReadAllText(Path.Combine(bundlePath, "NOTICE.md")));
        CollectionAssert.AreEquivalent(
            new[] { "LICENSE", "NOTICE.md" },
            bundle.Manifest.Files
                .Select(static file => file.Path)
                .Where(static path => path is "LICENSE" or "NOTICE.md")
                .ToArray());
    }

    [TestMethod]
    public void LlamaCppEmbeddingResponseParser_WhenPerTokenEmbeddingsAreReturned_ParsesVectors()
    {
        using var response = JsonDocument.Parse(
            """[{"embedding":[[0.1,0.2],[0.3,0.4]],"index":0}]""");

        var embeddings = LlamaCppEmbeddingResponseParser.Read(response.RootElement);

        Assert.HasCount(2, embeddings);
        CollectionAssert.AreEqual(new[] { 0.1f, 0.2f }, embeddings[0]);
        CollectionAssert.AreEqual(new[] { 0.3f, 0.4f }, embeddings[1]);
    }

    [TestMethod]
    public void LlamaCppEmbeddingResponseParser_WhenEmbeddingIsMissing_ThrowsInvalidData()
    {
        using var response = JsonDocument.Parse("""{"data":[]}""");

        Assert.ThrowsExactly<InvalidDataException>(
            () => LlamaCppEmbeddingResponseParser.Read(response.RootElement));
    }

    private void CreateBundle()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["laya-Q8_0.gguf"] = "GGUF"u8.ToArray(),
            ["laya-head.safetensors"] = [1, 2, 3],
            ["tokenizer.json"] = "{}"u8.ToArray(),
            ["rl_agent_config.json"] = "{}"u8.ToArray(),
            ["tokenizer_config.json"] = "{}"u8.ToArray()
        };
        foreach (var (name, content) in files)
            File.WriteAllBytes(Path.Combine(_root, name), content);

        var manifest = new RlcdGgufModelManifest
        {
            ModelId = "rl-agent",
            ModelFile = "laya-Q8_0.gguf",
            HeadFile = "laya-head.safetensors",
            TokenizerFile = "tokenizer.json",
            ConfigFile = "rl_agent_config.json",
            SequenceLength = 512,
            HeadSequenceLength = 192,
            HiddenSize = 1024,
            HeadLayers = 2,
            Files = files.Select(item =>
            {
                using var stream = File.OpenRead(Path.Combine(_root, item.Key));
                return new InferenceArtifactFile
                {
                    Path = item.Key,
                    Sha256 = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(),
                    ByteLength = stream.Length
                };
            }).ToArray()
        };
        File.WriteAllText(
            Path.Combine(_root, "laya-gguf-manifest.json"),
            JsonSerializer.Serialize(manifest));
    }

    private static void CreateLocalSourceArtifacts(string source)
    {
        File.WriteAllBytes(
            Path.Combine(source, RlcdGgufModelPacker.DefaultModelFile),
            "GGUFfixture"u8.ToArray());
        File.WriteAllText(Path.Combine(source, "tokenizer_config.json"), "{}");
        File.WriteAllText(
            Path.Combine(source, RlcdGgufModelPacker.DefaultConfigFile),
            """
            {
              "model_name": "fixture-laya",
              "max_len": 32,
              "head_max_len": 16,
              "head_layers": 1
            }
            """);
        File.WriteAllText(
            Path.Combine(source, RlcdGgufModelPacker.DefaultTokenizerFile),
            """
            {
              "model": {
                "type": "BPE",
                "vocab": {
                  "<unk>": 0,
                  "[PAD]": 1,
                  "[CLS]": 2,
                  "[SEP]": 3,
                  "[MASK]": 4
                },
                "merges": []
              }
            }
            """);

        const int hidden = 64;
        const int feedForward = hidden * 4;
        var tensors = new Dictionary<string, (long[] Shape, float[] Values)>(StringComparer.Ordinal);
        void AddTensor(string name, long[] shape)
        {
            var count = checked((int)shape.Aggregate(1L, (total, dimension) => total * dimension));
            tensors.Add(name, (shape, new float[count]));
        }

        AddTensor("type_emb.weight", [3, hidden]);
        var prefix = "head.layers.0.";
        AddTensor(prefix + "linear1.weight", [feedForward, hidden]);
        AddTensor(prefix + "linear1.bias", [feedForward]);
        AddTensor(prefix + "linear2.weight", [hidden, feedForward]);
        AddTensor(prefix + "linear2.bias", [hidden]);
        AddTensor(prefix + "norm1.weight", [hidden]);
        AddTensor(prefix + "norm1.bias", [hidden]);
        AddTensor(prefix + "norm2.weight", [hidden]);
        AddTensor(prefix + "norm2.bias", [hidden]);
        AddTensor(prefix + "self_attn.in_proj_weight", [hidden * 3L, hidden]);
        AddTensor(prefix + "self_attn.in_proj_bias", [hidden * 3L]);
        AddTensor(prefix + "self_attn.out_proj.weight", [hidden, hidden]);
        AddTensor(prefix + "self_attn.out_proj.bias", [hidden]);
        AddTensor("scorer.0.weight", [hidden]);
        AddTensor("scorer.0.bias", [hidden]);
        AddTensor("scorer.1.weight", [hidden, hidden]);
        AddTensor("scorer.1.bias", [hidden]);
        AddTensor("scorer.3.weight", [1, hidden]);
        AddTensor("scorer.3.bias", [1]);

        var config = """
            {
              "max_len": 32,
              "head_max_len": 16,
              "head_layers": 1,
              "temperature": [1.0, 1.0, 1.0]
            }
            """;
        var header = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["__metadata__"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["format"] = "pt",
                ["laya.config"] = config
            }
        };
        long offset = 0;
        foreach (var (name, tensor) in tensors)
        {
            var length = checked((long)tensor.Values.Length * sizeof(float));
            header[name] = new
            {
                dtype = "F32",
                shape = tensor.Shape,
                data_offsets = new[] { offset, offset + length }
            };
            offset += length;
        }

        var serializedHeader = JsonSerializer.SerializeToUtf8Bytes(header);
        using var stream = File.Create(Path.Combine(source, RlcdGgufModelPacker.DefaultHeadFile));
        Span<byte> headerLength = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(headerLength, (ulong)serializedHeader.Length);
        stream.Write(headerLength);
        stream.Write(serializedHeader);
        Span<byte> zeroBuffer = stackalloc byte[4096];
        while (offset > 0)
        {
            var count = (int)Math.Min(offset, zeroBuffer.Length);
            stream.Write(zeroBuffer[..count]);
            offset -= count;
        }
    }
}
