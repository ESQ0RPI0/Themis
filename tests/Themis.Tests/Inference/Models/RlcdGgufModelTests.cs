using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Core.Packing;
using Themis.Inference.Gguf;
using Themis.Inference.Artifacts;
using Themis.Inference.Gguf.Runtime;

namespace Themis.Tests;

[TestClass]
public sealed class RlcdGgufModelTests
{
    private const string ModelFile = "laya-Q8_0.gguf";
    private const string HeadFile = "laya-head.safetensors";
    private const string TokenizerFile = "tokenizer.json";
    private const string ConfigFile = "rl_agent_config.json";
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
    public void RlcdGgufBundle_WhenCanonicalManifestAndHashesAreValid_LoadsBundle()
    {
        CreateBundle();

        using var bundle = RlcdGgufBundle.Load(_root);

        Assert.AreEqual("rl-agent", bundle.Manifest.ModelId);
        Assert.AreEqual(Path.Combine(_root, "laya-Q8_0.gguf"), bundle.GetArtifactPath("laya-Q8_0.gguf"));
    }

    [TestMethod]
    public void RlcdGgufBundle_WhenOnlyLegacyManifestIsProvided_RejectsBundle()
    {
        CreateBundle();
        File.Move(
            Path.Combine(_root, "rlcd-gguf-manifest.json"),
            Path.Combine(_root, "laya-gguf-manifest.json"));

        Assert.ThrowsExactly<InvalidDataException>(() => RlcdGgufBundle.Load(_root));
    }

    [TestMethod]
    public void RlcdGgufBundle_WhenArtifactWasChanged_RejectsBundle()
    {
        CreateBundle();
        File.WriteAllText(Path.Combine(_root, "tokenizer.json"), "changed");

        Assert.ThrowsExactly<InvalidDataException>(() => RlcdGgufBundle.Load(_root));
    }

    [TestMethod]
    public void RlcdGgufBundle_WhenArtifactResolvesOutsideBundle_RejectsBundle()
    {
        // Arrange
        CreateBundle();
        var externalDirectory = Path.Combine(
            Path.GetTempPath(),
            "themis-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(externalDirectory);
        var externalModel = Path.Combine(externalDirectory, ModelFile);
        File.WriteAllText(externalModel, "outside");
        var linkedModel = Path.Combine(_root, ModelFile);
        File.Delete(linkedModel);
        try
        {
            try
            {
                File.CreateSymbolicLink(linkedModel, externalModel);
            }
            catch (UnauthorizedAccessException)
            {
                Assert.Inconclusive("The test process cannot create symbolic links.");
            }

            // Act
            void Act() => RlcdGgufBundle.Load(_root);

            // Assert
            Assert.ThrowsExactly<InvalidDataException>(Act);
        }
        finally
        {
            if (Directory.Exists(externalDirectory))
                Directory.Delete(externalDirectory, recursive: true);
        }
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
            ModelRootDirectory = outputRoot,
            ModelFile = ModelFile,
            HeadFile = HeadFile,
            TokenizerFile = TokenizerFile,
            ConfigFile = ConfigFile
        });

        using var bundle = RlcdGgufBundle.Load(Path.Combine(outputRoot, "bundle"));
        Assert.AreEqual("fixture-laya", bundle.Manifest.ModelId);
        Assert.AreEqual(ModelFile, bundle.Manifest.ModelFile);
        Assert.AreEqual(64, bundle.Manifest.HiddenSize);
        Assert.IsTrue(File.Exists(Path.Combine(outputRoot, "bundle", "rlcd-gguf-manifest.json")));
        Assert.IsFalse(File.Exists(Path.Combine(outputRoot, "bundle", "laya-gguf-manifest.json")));
    }

    [TestMethod]
    public async Task AddThemisRlcdGgufDecisionInference_WhenPackingIsEnabled_PacksLocalBundleDirectory()
    {
        var source = Path.Combine(_root, "source");
        Directory.CreateDirectory(source);
        CreateLocalSourceArtifacts(source);
        var services = new ServiceCollection();
        services.AddThemisRlcdGgufDecisionInference(
            options =>
            {
                options.BundleDirectory = source;
                options.PackOnMissingManifest = true;
            },
            packer =>
            {
                packer.DefaultModelFile = ModelFile;
                packer.DefaultHeadFile = HeadFile;
                packer.DefaultTokenizerFile = TokenizerFile;
                packer.DefaultConfigFile = ConfigFile;
            });
        using var provider = services.BuildServiceProvider();
        var decisionProvider = provider.GetRequiredService<IDecisionInferenceProvider>();
        var initializer = (IDecisionInferenceBatchInitializer)decisionProvider;

        await initializer.PrepareBatchAsync(["fixture-laya"]);

        Assert.IsTrue(File.Exists(Path.Combine(source, "rlcd-gguf-manifest.json")));
        using var bundle = RlcdGgufBundle.Load(source);
        Assert.AreEqual("fixture-laya", bundle.Manifest.ModelId);
    }

    [TestMethod]
    public void AddThemisRlcdGgufDecisionInference_WhenPackingIsDisabled_LeavesSourceUnchanged()
    {
        var source = Path.Combine(_root, "source");
        Directory.CreateDirectory(source);
        CreateLocalSourceArtifacts(source);
        var services = new ServiceCollection();
        services.AddThemisRlcdGgufDecisionInference(options => options.BundleDirectory = source);
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<InvalidDataException>(
            () => provider.GetRequiredService<IDecisionInferenceProvider>());

        Assert.IsFalse(File.Exists(Path.Combine(source, "rlcd-gguf-manifest.json")));
    }

    [TestMethod]
    public async Task AddThemisRlcdGgufDecisionInference_WhenManifestIsInvalidAndPackingIsEnabled_RepackagesSource()
    {
        var source = Path.Combine(_root, "source");
        Directory.CreateDirectory(source);
        CreateLocalSourceArtifacts(source);
        File.WriteAllText(Path.Combine(source, "rlcd-gguf-manifest.json"), "{");
        var services = new ServiceCollection();
        services.AddThemisRlcdGgufDecisionInference(
            options =>
            {
                options.BundleDirectory = source;
                options.PackOnMissingManifest = true;
            },
            packer =>
            {
                packer.DefaultModelFile = ModelFile;
                packer.DefaultHeadFile = HeadFile;
                packer.DefaultTokenizerFile = TokenizerFile;
                packer.DefaultConfigFile = ConfigFile;
            });
        using var provider = services.BuildServiceProvider();
        var initializer = (IDecisionInferenceBatchInitializer)
            provider.GetRequiredService<IDecisionInferenceProvider>();

        await initializer.PrepareBatchAsync(["fixture-laya"]);

        using var bundle = RlcdGgufBundle.Load(source);
        Assert.AreEqual("fixture-laya", bundle.Manifest.ModelId);
    }

    [TestMethod]
    public async Task RlcdGgufPacker_WhenSourceArtifactsAreNested_FlattensManifestAndFiles()
    {
        var source = Path.Combine(_root, "source");
        var outputRoot = Path.Combine(_root, "output");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(outputRoot);
        CreateLocalSourceArtifacts(source);
        MoveFile(source, ModelFile, "models/" + ModelFile);
        MoveFile(source, HeadFile, "heads/" + HeadFile);
        MoveFile(source, TokenizerFile, "tokenizers/" + TokenizerFile);
        MoveFile(source, ConfigFile, "config/" + ConfigFile);
        using var services = new ServiceCollection().BuildServiceProvider();
        var packer = new RlcdGgufModelPacker(services);

        await packer.PackAsync(new ModelPackRequest
        {
            Source = source,
            OutputDirectory = "bundle",
            ModelRootDirectory = outputRoot,
            ModelFile = "models/" + ModelFile,
            HeadFile = "heads/" + HeadFile,
            TokenizerFile = "tokenizers/" + TokenizerFile,
            ConfigFile = "config/" + ConfigFile
        });

        var bundlePath = Path.Combine(outputRoot, "bundle");
        using var bundle = RlcdGgufBundle.Load(bundlePath);
        Assert.AreEqual(ModelFile, bundle.Manifest.ModelFile);
        Assert.AreEqual("models/" + ModelFile, bundle.Manifest.Source!.ModelFile);
        Assert.IsFalse(Directory.EnumerateDirectories(bundlePath).Any());
    }

    [TestMethod]
    public async Task RlcdGgufPacker_WhenDefaultsAreConfigured_UsesOptionsMonitorValues()
    {
        var source = Path.Combine(_root, "source");
        var outputRoot = Path.Combine(_root, "output");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(outputRoot);
        CreateLocalSourceArtifacts(source);
        var services = new ServiceCollection();
        services.AddThemisRlcdGgufModelPacker(options =>
        {
            options.DefaultModelFile = ModelFile;
            options.DefaultHeadFile = HeadFile;
            options.DefaultTokenizerFile = TokenizerFile;
            options.DefaultConfigFile = ConfigFile;
            options.SupportedModelFiles = [ModelFile];
        });
        using var serviceProvider = services.BuildServiceProvider();
        var packer = serviceProvider.GetRequiredService<IModelPackerRegistry>()
            .Get(GgufModelPackerServiceCollectionExtensions.RlcdGgufFormatKey);

        await packer.PackAsync(new ModelPackRequest
        {
            Source = source,
            OutputDirectory = "bundle",
            ModelRootDirectory = outputRoot
        });

        using var bundle = RlcdGgufBundle.Load(Path.Combine(outputRoot, "bundle"));
        Assert.AreEqual(ModelFile, bundle.Manifest.ModelFile);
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
            ModelRootDirectory = outputRoot,
            ModelFile = ModelFile,
            HeadFile = HeadFile,
            TokenizerFile = TokenizerFile,
            ConfigFile = ConfigFile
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
    public void LlamaCppEmbeddingResponseParser_WhenBatchResultsAreOutOfOrder_RestoresInputOrder()
    {
        using var response = JsonDocument.Parse(
            """[{"index":1,"embedding":[[3,4]]},{"index":0,"embedding":[[1,2],[5,6]]}]""");

        var embeddings = LlamaCppEmbeddingResponseParser.ReadBatch(response.RootElement, 2);

        Assert.HasCount(2, embeddings);
        Assert.HasCount(2, embeddings[0]);
        Assert.HasCount(1, embeddings[1]);
        CollectionAssert.AreEqual(new[] { 1f, 2f }, embeddings[0][0]);
        CollectionAssert.AreEqual(new[] { 3f, 4f }, embeddings[1][0]);
    }

    [TestMethod]
    public void LlamaCppEmbeddingResponseParser_WhenBatchIndexIsDuplicated_ThrowsInvalidData()
    {
        using var response = JsonDocument.Parse(
            """[{"index":0,"embedding":[[1,2]]},{"index":0,"embedding":[[3,4]]}]""");

        Assert.ThrowsExactly<InvalidDataException>(
            () => LlamaCppEmbeddingResponseParser.ReadBatch(response.RootElement, 2));
    }

    [TestMethod]
    public void LlamaCppEmbeddingResponseParser_WhenBatchIndexIsOutOfRange_ThrowsInvalidData()
    {
        using var response = JsonDocument.Parse(
            """[{"index":0,"embedding":[[1,2]]},{"index":2,"embedding":[[3,4]]}]""");

        Assert.ThrowsExactly<InvalidDataException>(
            () => LlamaCppEmbeddingResponseParser.ReadBatch(response.RootElement, 2));
    }

    [TestMethod]
    public void RlcdGgufDecisionHead_WhenScoring_LeavesInputEmbeddingsUnchanged()
    {
        var source = Path.Combine(_root, "source");
        Directory.CreateDirectory(source);
        CreateLocalSourceArtifacts(source);
        var embedding = Enumerable.Range(0, 64).Select(static value => (float)value).ToArray();
        var originalEmbedding = embedding.ToArray();
        var head = new RlcdGgufDecisionHead(
            Path.Combine(source, HeadFile),
            hiddenSize: 64,
            layerCount: 1);

        var logits = head.Score(
            [embedding],
            [0],
            questionType: 0,
            CancellationToken.None);

        CollectionAssert.AreEqual(originalEmbedding, embedding);
        CollectionAssert.AreEqual(new[] { 0f }, logits);
    }

    [TestMethod]
    public void LlamaCppEmbeddingResponseParser_WhenEmbeddingIsMissing_ThrowsInvalidData()
    {
        using var response = JsonDocument.Parse("""{"data":[]}""");

        Assert.ThrowsExactly<InvalidDataException>(
            () => LlamaCppEmbeddingResponseParser.Read(response.RootElement));
    }

    [TestMethod]
    public async Task RlcdGgufDecisionInferenceProvider_WhenRequestHasMultipleQuestions_SendsOneEmbeddingBatch()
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
            ModelRootDirectory = outputRoot,
            ModelFile = ModelFile,
            HeadFile = HeadFile,
            TokenizerFile = TokenizerFile,
            ConfigFile = ConfigFile
        });
        var handler = new BatchedEmbeddingsHandler();
        using var httpClient = new HttpClient(handler);
        using var provider = new RlcdGgufDecisionInferenceProvider(
            httpClient,
            Options.Create(new RlcdGgufOptions
            {
                BundleDirectory = Path.Combine(outputRoot, "bundle"),
                EmbeddingsEndpoint = new Uri("http://localhost:8080/embedding")
            }));
        using var state = JsonDocument.Parse("""{"ticket":"duplicate invoice"}""");
        var request = new DecisionRequest(
            state.RootElement.Clone(),
            "Which response is appropriate?",
            new Dictionary<string, QuestionDefinition>
            {
                ["billing"] = new(
                    QuestionType.Choice,
                    "Which team should handle this?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["billing"] = "invoices",
                        ["technical"] = "software issues"
                    })),
                ["urgent"] = new(
                    QuestionType.Choice,
                    "Is this urgent?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["yes"] = "Urgent",
                        ["no"] = "Not urgent"
                    }))
            });

        var response = await provider.InferAsync(request, "fixture-laya", CancellationToken.None);

        Assert.AreEqual(1, handler.RequestCount);
        Assert.AreEqual(2, handler.InputCount);
        Assert.AreEqual(handler.InputTokenCount, response.Usage.InputTokens);
        Assert.HasCount(2, response.Answers);
    }

    [TestMethod]
    public async Task RlcdGgufDecisionInferenceProvider_WhenCustomContractFactoryIsRegistered_UsesCustomContract()
    {
        CreateBundle();
        var services = new ServiceCollection()
            .AddThemisRlcdGgufDecisionInference(options =>
            {
                options.BundleDirectory = _root;
                options.EmbeddingsEndpoint = new Uri("http://localhost:8080/embedding");
            })
            .AddThemisRlcdGgufDecisionContractFactory<TestRlcdGgufDecisionContractFactory>()
            .AddThemisGgufEmbeddingClient<TestGgufEmbeddingClient>();
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement("state"),
            "Choose a result",
            new Dictionary<string, QuestionDefinition>
            {
                ["result"] = new(
                    QuestionType.Choice,
                    "Which result?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["custom"] = "Custom implementation"
                    }))
            });

        var response = await provider.InferAsync(request, "rl-agent", CancellationToken.None);

        Assert.AreEqual("custom", ((ChoiceAnswer)response.Answers["result"]).Choice);
        Assert.AreEqual(
            1,
            ((TestGgufEmbeddingClient)serviceProvider.GetRequiredService<IGgufEmbeddingClient>()).RequestCount);
    }

    [TestMethod]
    public async Task RlcdGgufDecisionInferenceProvider_WhenCustomBundleOmitsRlcdArtifacts_UsesCustomContract()
    {
        CreateCustomContractBundle();
        using var provider = CreateCustomProvider(new TestGgufEmbeddingClient());
        var request = CreateSingleChoiceRequest();

        var response = await provider.InferAsync(request, "custom-agent", CancellationToken.None);

        Assert.AreEqual("custom", ((ChoiceAnswer)response.Answers["result"]).Choice);
    }

    [TestMethod]
    public async Task AddThemisRlcdGgufDecisionInference_WhenCustomBundleAndPackingAreEnabled_PreservesCustomContract()
    {
        CreateCustomContractBundle();
        var services = new ServiceCollection()
            .AddThemisRlcdGgufDecisionInference(options =>
            {
                options.BundleDirectory = _root;
                options.PackOnMissingManifest = true;
                options.EmbeddingsEndpoint = new Uri("http://localhost:8080/embedding");
            })
            .AddThemisRlcdGgufDecisionContractFactory<CustomRlcdGgufDecisionContractFactory>()
            .AddThemisGgufEmbeddingClient<TestGgufEmbeddingClient>();
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        var initializer = (IDecisionInferenceBatchInitializer)provider;

        await initializer.PrepareBatchAsync(["custom-agent"]);
        var response = await provider.InferAsync(
            CreateSingleChoiceRequest(),
            "custom-agent",
            CancellationToken.None);

        Assert.AreEqual("custom", ((ChoiceAnswer)response.Answers["result"]).Choice);
        using var bundle = RlcdGgufBundle.Load(
            _root,
            [new CustomRlcdGgufDecisionContractFactory()]);
        Assert.AreEqual("custom-gguf-v1", bundle.Manifest.ContractType);
    }

    [TestMethod]
    public async Task RlcdGgufDecisionInferenceProvider_WhenRequestedModelDiffers_ThrowsInvalidDataException()
    {
        CreateBundle();
        using var provider = new RlcdGgufDecisionInferenceProvider(
            new HttpClient(),
            Options.Create(new RlcdGgufOptions { BundleDirectory = _root }),
            null,
            [new TestRlcdGgufDecisionContractFactory()],
            new TestGgufEmbeddingClient());

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            provider.InferAsync(CreateSingleChoiceRequest(), "other-model", CancellationToken.None));
    }

    [TestMethod]
    public async Task RlcdGgufDecisionInferenceProvider_WhenDisposedDuringInference_WaitsForRequestToFinish()
    {
        CreateBundle();
        var embeddingClient = new BlockingGgufEmbeddingClient();
        var provider = new RlcdGgufDecisionInferenceProvider(
            new HttpClient(),
            Options.Create(new RlcdGgufOptions { BundleDirectory = _root }),
            null,
            [new TestRlcdGgufDecisionContractFactory()],
            embeddingClient);
        var inference = provider.InferAsync(CreateSingleChoiceRequest(), "rl-agent", CancellationToken.None);

        try
        {
            await embeddingClient.RequestStarted.WaitAsync(TimeSpan.FromSeconds(5));
            var disposal = Task.Run(provider.Dispose);
            var completed = await Task.WhenAny(disposal, Task.Delay(TimeSpan.FromMilliseconds(100)));

            Assert.AreNotSame(disposal, completed);
            embeddingClient.ReleaseRequest();
            await inference;
            await disposal;
        }
        finally
        {
            embeddingClient.ReleaseRequest();
            provider.Dispose();
        }
    }

    private RlcdGgufDecisionInferenceProvider CreateCustomProvider(IGgufEmbeddingClient embeddingClient) =>
        new(
            new HttpClient(),
            Options.Create(new RlcdGgufOptions { BundleDirectory = _root }),
            null,
            [new CustomRlcdGgufDecisionContractFactory()],
            embeddingClient);

    private void CreateCustomContractBundle()
    {
        File.WriteAllBytes(Path.Combine(_root, ModelFile), "GGUF"u8.ToArray());
        using var stream = File.OpenRead(Path.Combine(_root, ModelFile));
        var manifest = new RlcdGgufModelManifest
        {
            ModelId = "custom-agent",
            ContractType = "custom-gguf-v1",
            ModelFile = ModelFile,
            Files =
            [
                new InferenceArtifactFile
                {
                    Path = ModelFile,
                    Sha256 = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(),
                    ByteLength = stream.Length
                }
            ],
            CustomMetadata = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
            {
                ["fixtureContract"] = JsonSerializer.SerializeToElement("validated")
            }
        };
        File.WriteAllText(
            Path.Combine(_root, RlcdGgufBundle.ManifestFileName),
            JsonSerializer.Serialize(manifest));
    }

    private static DecisionRequest CreateSingleChoiceRequest() =>
        new(
            JsonSerializer.SerializeToElement("state"),
            "Choose a result",
            new Dictionary<string, QuestionDefinition>
            {
                ["result"] = new(
                    QuestionType.Choice,
                    "Which result?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["custom"] = "Custom implementation"
                    }))
            });

    private void CreateBundle()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [ModelFile] = "GGUF"u8.ToArray(),
            [HeadFile] = [1, 2, 3],
            [TokenizerFile] = "{}"u8.ToArray(),
            [ConfigFile] = "{}"u8.ToArray(),
            ["tokenizer_config.json"] = "{}"u8.ToArray()
        };
        foreach (var (name, content) in files)
            File.WriteAllBytes(Path.Combine(_root, name), content);

        var manifest = new RlcdGgufModelManifest
        {
            ModelId = "rl-agent",
            ModelFile = ModelFile,
            HeadFile = HeadFile,
            TokenizerFile = TokenizerFile,
            ConfigFile = ConfigFile,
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
            Path.Combine(_root, "rlcd-gguf-manifest.json"),
            JsonSerializer.Serialize(manifest));
    }

    private static void CreateLocalSourceArtifacts(string source)
    {
        File.WriteAllBytes(
            Path.Combine(source, ModelFile),
            "GGUFfixture"u8.ToArray());
        File.WriteAllText(Path.Combine(source, "tokenizer_config.json"), "{}");
        File.WriteAllText(
            Path.Combine(source, ConfigFile),
            """
            {
              "model_name": "fixture-laya",
              "max_len": 32,
              "head_max_len": 16,
              "head_layers": 1
            }
            """);
        File.WriteAllText(
            Path.Combine(source, TokenizerFile),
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
        using var stream = File.Create(Path.Combine(source, HeadFile));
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

    private static void MoveFile(string root, string sourcePath, string targetPath)
    {
        var target = Path.Combine(root, targetPath);
        var targetDirectory = Path.GetDirectoryName(target)
            ?? throw new InvalidDataException("A test artifact destination has no parent directory.");
        Directory.CreateDirectory(targetDirectory);
        File.Move(Path.Combine(root, sourcePath), target);
    }

}
