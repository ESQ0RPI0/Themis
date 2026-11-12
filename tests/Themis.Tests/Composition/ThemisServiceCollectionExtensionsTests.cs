using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Themis.Common;
using Themis.Common.Exceptions;
using Themis.Common.Requests;
using Themis.Core;
using Themis.Core.Configuration;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference;
using Themis.Inference.Artifacts;
using Themis.Inference.Models;
using Themis.Inference.Onnx;
using Themis.Inference.Ollama.Extensions;
using Themis.Inference.Providers;
using Themis.Tests.Models;

namespace Themis.Tests;

[TestClass]
public sealed class ThemisServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddThemis_WhenModelBundleIsMissing_ThrowsThemisConfigurationExceptionOnProviderResolution()
    {
        var services = new ServiceCollection();
        services.AddThemis();
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<ThemisConfigurationException>(
            () => provider.GetRequiredService<IDecisionInferenceProvider>());
    }

    [TestMethod]
    public void AddThemis_WhenBundleDirectoryIsConfigured_RoutesUnspecifiedRequestsToManifestModelId()
    {
        var bundleDirectory = CreateBundle("mattepiu-laya-onnx");
        try
        {
            var services = new ServiceCollection();
            services.AddThemis(options => options.ModelBundleDirectory = bundleDirectory);
            using var provider = services.BuildServiceProvider();
            var request = new DecisionRequest(
                JsonSerializer.SerializeToElement("A customer needs a response."),
                "Which action should be taken?",
                new Dictionary<string, QuestionDefinition>());

            var route = provider.GetRequiredService<ThemisDecisionRouter>().Route(request);

            Assert.AreEqual("mattepiu-laya-onnx", route.Model);
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void AddThemis_WhenBundleDirectoryIsRelative_ThrowsThemisConfigurationException()
    {
        var services = new ServiceCollection();
        services.AddThemis(options => options.ModelBundleDirectory = "models\\prepared");
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<ThemisConfigurationException>(
            () => provider.GetRequiredService<IDecisionInferenceProvider>());
    }

    [TestMethod]
    public void AddThemis_WhenModelBundleDirectoryHasNoManifestAndPackingIsDisabled_DoesNotPack()
    {
        var bundlePath = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(bundlePath);
        try
        {
            var services = new ServiceCollection();
            services.AddThemis(options => options.ModelBundleDirectory = bundlePath);
            using var provider = services.BuildServiceProvider();

            Assert.ThrowsExactly<InvalidDataException>(
                () => provider.GetRequiredService<IDecisionInferenceProvider>());
            Assert.IsFalse(File.Exists(Path.Combine(bundlePath, "manifest.json")));
            Assert.IsFalse(File.Exists(Path.Combine(bundlePath, "model.onnx")));
        }
        finally
        {
            Directory.Delete(bundlePath, recursive: true);
        }
    }

    [TestMethod]
    public void AddThemis_WhenDefaultModelDoesNotMatchBundleId_ThrowsThemisConfigurationException()
    {
        var bundleDirectory = CreateBundle("mattepiu-laya-onnx");
        try
        {
            var services = new ServiceCollection();
            services.AddThemis(options =>
            {
                options.ModelBundleDirectory = bundleDirectory;
                options.DefaultModel = "english";
            });
            using var provider = services.BuildServiceProvider();

            Assert.ThrowsExactly<ThemisConfigurationException>(
                () => provider.GetRequiredService<ThemisDecisionRouter>());
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void AddThemis_WhenOnnxModelPathOverrideIsNotDeclared_ThrowsThemisConfigurationException()
    {
        var bundleDirectory = CreateBundle("mattepiu-laya-onnx");
        try
        {
            var services = new ServiceCollection();
            services.AddThemis(options =>
            {
                options.ModelBundleDirectory = bundleDirectory;
                options.Providers[ThemisOptions.DefaultOnnxProviderConfigurationKey] =
                    new ThemisProviderConfiguration
                    {
                        Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        {
                            ["onnxModelFile"] = "missing.onnx"
                        }
                    };
            });
            using var provider = services.BuildServiceProvider();

            Assert.ThrowsExactly<ThemisConfigurationException>(
                () => provider.GetRequiredService<IDecisionInferenceProvider>());
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void AddThemis_WhenCustomSingleModelProviderIsConfigured_RoutesToConfiguredDefaultModel()
    {
        var services = new ServiceCollection();
        services.AddThemis(
            options =>
            {
                options.DefaultModel = "vendor-model-v1";
                options.RouteUnspecifiedRequestsToDefaultModel = true;
            },
            registrations =>
                registrations.AddSingleton<IDecisionInferenceProvider>(new TestDecisionInferenceProvider()));
        using var provider = services.BuildServiceProvider();
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement("Any language or task."),
            "What should happen?",
            new Dictionary<string, QuestionDefinition>(),
            task: "typed_decisions",
            lang: "en");

        var route = provider.GetRequiredService<ThemisDecisionRouter>().Route(request);

        Assert.AreEqual("vendor-model-v1", route.Model);
    }

    [TestMethod]
    public void AddThemis_WhenHuggingFaceRepositoryIsConfigured_ResolvesLazyRemoteProvider()
    {
        var services = new ServiceCollection();
        services.AddThemis(options =>
        {
            options.Model = "https://huggingface.co/owner/model/tree/revision";
        });
        services.AddSingleton<IModelArtifactSource, DeferredArtifactSource>();
        using var provider = services.BuildServiceProvider();

        var inferenceProvider = provider.GetRequiredService<IDecisionInferenceProvider>();

        Assert.IsNotNull(inferenceProvider);
    }

    [TestMethod]
    public void AddThemis_WhenServicesAreConfigured_UsesCustomDecisionProviderAndArtifactSource()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new TestDeterministicProvider();
        var artifactSource = new DeferredArtifactSource();
        services.AddThemis(
            options => options.Model = "https://huggingface.co/owner/model",
            configuredServices =>
            {
                configuredServices.AddSingleton<IDecisionInferenceProvider>(inferenceProvider);
                configuredServices.AddSingleton<IModelArtifactSource>(artifactSource);
            });
        using var provider = services.BuildServiceProvider();

        Assert.AreSame(inferenceProvider, provider.GetRequiredService<IDecisionInferenceProvider>());
        Assert.AreSame(artifactSource, provider.GetRequiredService<IModelArtifactSource>());
    }

    [TestMethod]
    public void AddThemis_WhenRuntimeInitializerIsCustomized_PreservesCustomRegistration()
    {
        var initializer = new TestInferenceRuntimeInitializer();
        var services = new ServiceCollection();
        services.AddThemis(
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceRuntimeInitializer>(initializer));
        using var provider = services.BuildServiceProvider();

        Assert.AreSame(initializer, provider.GetRequiredService<IInferenceRuntimeInitializer>());
    }

    [TestMethod]
    public void AddThemis_WhenRuntimeInitializerIsNotCustomized_RegistersDefault()
    {
        var services = new ServiceCollection();
        services.AddThemis();
        using var provider = services.BuildServiceProvider();

        Assert.IsNotNull(provider.GetRequiredService<IInferenceRuntimeInitializer>());
    }

    [TestMethod]
    public void AddThemis_WhenRegistered_ProvidesHttpClientFactory()
    {
        var services = new ServiceCollection();
        services.AddThemis();
        using var provider = services.BuildServiceProvider();

        Assert.IsNotNull(provider.GetRequiredService<IHttpClientFactory>());
    }

    [TestMethod]
    public void AddThemis_WhenDownloadsAreNotConfigured_DisablesModelDownloads()
    {
        var services = new ServiceCollection();
        services.AddThemis();
        using var provider = services.BuildServiceProvider();

        Assert.IsFalse(
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ThemisOptions>>()
                .Value.AllowModelDownloads);
    }

    [TestMethod]
    public void AddThemis_WhenRegistered_ProvidesDefaultPackingButLeavesItOptIn()
    {
        var services = new ServiceCollection();
        services.AddThemis();
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ThemisOptions>>().Value;
        var packerOptions = provider.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<RlcdOnnxPackerOptions>>()
            .CurrentValue;
        var packer = provider.GetRequiredService<Themis.Core.Packing.IModelPackerRegistry>()
            .Get(Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey);

        Assert.IsFalse(options.PackOnMissingManifest);
        Assert.AreEqual("model.onnx", packerOptions.DefaultModelFile);
        Assert.AreEqual("tokenizer.json", packerOptions.DefaultTokenizerFile);
        Assert.AreEqual(Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey, packer.FormatKey);
    }

    [TestMethod]
    public void AddThemis_WhenRlcdOptionsAreNotConfigured_UsesExistingTokenLimits()
    {
        var services = new ServiceCollection();
        services.AddThemis();
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ThemisOptions>>().Value;

        Assert.AreEqual(192, options.Rlcd.PromptAndOptionsTokenBudget);
        Assert.AreEqual(48, options.Rlcd.MaximumTokensPerOption);
    }

    [TestMethod]
    public void AddThemis_WhenRlcdTokenLimitsAreConfigured_ExposesConfiguredValues()
    {
        var services = new ServiceCollection();
        services.AddThemis(options =>
        {
            options.Rlcd.PromptAndOptionsTokenBudget = 128;
            options.Rlcd.MaximumTokensPerOption = 32;
        });
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ThemisOptions>>().Value;

        Assert.AreEqual(128, options.Rlcd.PromptAndOptionsTokenBudget);
        Assert.AreEqual(32, options.Rlcd.MaximumTokensPerOption);
    }

    [TestMethod]
    public void AddThemis_WhenRlcdBudgetExceedsBundleContract_ThrowsThemisConfigurationException()
    {
        var bundleDirectory = CreateRlcdBundle(512);
        try
        {
            var services = new ServiceCollection();
            services.AddThemis(options =>
            {
                options.ModelBundleDirectory = bundleDirectory;
                options.Rlcd.PromptAndOptionsTokenBudget = 509;
            });
            using var provider = services.BuildServiceProvider();

            Assert.ThrowsExactly<ThemisConfigurationException>(
                () => provider.GetRequiredService<IDecisionInferenceProvider>());
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void AddThemisHuggingFaceModelDownloader_WhenRegistered_ProvidesDownloaderService()
    {
        var services = new ServiceCollection();
        services.AddThemisHuggingFaceModelDownloader();
        using var provider = services.BuildServiceProvider();

        Assert.IsNotNull(provider.GetRequiredService<IModelDownloader>());
    }

    [TestMethod]
    public void AddThemisOllamaSystemOneDecisionInference_WhenRegisteredWithThemis_RegistersDecisionProviderOnly()
    {
        var services = new ServiceCollection();
        services.AddThemis(
            options =>
            {
                options.DefaultModel = "nimble";
                options.RouteUnspecifiedRequestsToDefaultModel = true;
            },
            configureServices: registrations =>
                registrations.AddThemisOllamaSystemOneDecisionInference(
                    options => options.Endpoint = new Uri("http://localhost:11434/")));
        using var provider = services.BuildServiceProvider();

        var decisionProvider = provider.GetRequiredService<IDecisionInferenceProvider>();
        var decisionRouter = provider.GetRequiredService<ThemisDecisionRouter>();

        Assert.IsInstanceOfType<OllamaSystemOneDecisionInferenceProvider>(decisionProvider);
        Assert.AreEqual("nimble", decisionRouter.Route(new DecisionRequest(
            JsonSerializer.SerializeToElement(new { state = "test" }),
            "Evaluate this test state.",
            new Dictionary<string, QuestionDefinition>
            {
                ["is_test"] = new(QuestionType.Noul, "Is this a test?")
            })).Model);
    }

    [TestMethod]
    public void AddThemisOllamaSystemOneDecisionInference_WhenRegisteredKeyedAndUnkeyed_UsesIndependentConfiguration()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddThemisOllamaSystemOneDecisionInference(options =>
            options.Endpoint = new Uri("http://default.example/"));
        services.AddThemisOllamaSystemOneDecisionInference(
            "secondary",
            options => options.Endpoint = new Uri("http://secondary.example/"));
        using var provider = services.BuildServiceProvider();

        // Act
        var unkeyedProvider = provider.GetRequiredService<IDecisionInferenceProvider>();
        var keyedProvider = provider.GetRequiredKeyedService<IDecisionInferenceProvider>("secondary");
        var clientFactory = provider.GetRequiredService<IHttpClientFactory>();
        var unkeyedClient = clientFactory.CreateClient(nameof(OllamaSystemOneDecisionInferenceProvider));
        var keyedClient = clientFactory.CreateClient("Themis.Ollama:secondary");

        // Assert
        Assert.AreNotSame(unkeyedProvider, keyedProvider);
        Assert.AreEqual(new Uri("http://default.example/"), unkeyedClient.BaseAddress);
        Assert.AreEqual(new Uri("http://secondary.example/"), keyedClient.BaseAddress);
    }

    [TestMethod]
    public void AddThemisDecisionRouter_WhenUsedWithOllama_DoesNotRegisterOnnxServices()
    {
        var services = new ServiceCollection();
        services.AddThemisDecisionRouter(new DecisionRouterOptions("nimble")
        {
            RouteUnspecifiedRequestsToDefaultModel = true
        });
        services.AddThemisOllamaSystemOneDecisionInference(
            options => options.Endpoint = new Uri("http://localhost:11434/"));
        using var provider = services.BuildServiceProvider();
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { state = "test" }),
            "Evaluate this test state.",
            new Dictionary<string, QuestionDefinition>
            {
                ["is_test"] = new(QuestionType.Noul, "Is this a test?")
            });

        var decisionProvider = provider.GetRequiredService<IDecisionInferenceProvider>();
        var decisionRouter = provider.GetRequiredService<ThemisDecisionRouter>();

        Assert.IsInstanceOfType<OllamaSystemOneDecisionInferenceProvider>(decisionProvider);
        Assert.AreEqual("nimble", decisionRouter.Route(request).Model);
        Assert.IsNull(provider.GetService<IInferenceRuntimeInitializer>());
        Assert.IsNull(provider.GetService<IModelArtifactSource>());
    }

    private static string CreateBundle(string modelId)
    {
        var directory = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "model.onnx"), "fixture");
        File.WriteAllText(Path.Combine(directory, "weights.bin"), "fixture");
        File.WriteAllText(
            Path.Combine(directory, "tokenizer.json"),
            """
            {
              "model": {
                "type": "BPE",
                "vocab": {"<unk>": 0},
                "merges": []
              }
            }
            """);

        var manifest = new
        {
            schemaVersion = 1,
            modelId,
            architecture = "onnx-decision-fixture",
            runtime = "onnx",
            weightsFile = "weights.bin",
            tokenizerFile = "tokenizer.json",
            tokenizerFormat = "huggingface-tokenizer-json",
            onnxModelFile = "model.onnx",
            typedHeadsModelContract = new
            {
                tokenIdsInput = "input_ids",
                attentionMaskInput = "attention_mask",
                tokenTypeIdsInput = (string?)null,
                sequenceLength = 8,
                choiceLogitsOutput = "choice",
                scoreLogitsOutput = "score",
                noulLogitsOutput = "noul"
            },
            inputShape = new[] { 1L, 8L },
            outputShapes = new Dictionary<string, long[]>
            {
                ["choice"] = [1, 1],
                ["score"] = [1, 1],
                ["noul"] = [1, 1]
            },
            files = new[]
            {
                new { path = "weights.bin" },
                new { path = "tokenizer.json" },
                new { path = "model.onnx" }
            }
        };

        File.WriteAllText(
            Path.Combine(directory, "manifest.json"),
            JsonSerializer.Serialize(manifest));
        return directory;
    }

    private static string CreateRlcdBundle(int sequenceLength)
    {
        var directory = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "model.onnx"), "fixture");
        File.WriteAllText(Path.Combine(directory, "weights.bin"), "fixture");
        File.WriteAllText(
            Path.Combine(directory, "tokenizer.json"),
            """
            {
              "model": {
                "type": "BPE",
                "vocab": {
                  "[CLS]": 0,
                  "[SEP]": 1,
                  "[MASK]": 2,
                  "[PAD]": 3,
                  "<unk>": 4
                },
                "merges": []
              }
            }
            """);

        var manifest = new
        {
            schemaVersion = 1,
            modelId = "rlcd-settings-fixture",
            architecture = "rlcd-fixture",
            runtime = "onnx",
            contractType = "rlcd-v1",
            rlcdContractType = "rlcd-v1",
            weightsFile = "weights.bin",
            tokenizerFile = "tokenizer.json",
            tokenizerFormat = "huggingface-tokenizer-json",
            onnxModelFile = "model.onnx",
            rlcdModelContract = new
            {
                tokenIdsInput = "input_ids",
                attentionMaskInput = "attention_mask",
                markerPositionsInput = "marker_pos",
                markerMaskInput = "marker_mask",
                questionTypeInput = "qtype",
                decisionLogitsOutput = "decision",
                actionLogitsOutput = "action",
                sequenceLength,
                maxOptions = 2
            },
            inputShape = new[] { 1L, (long)sequenceLength },
            outputShapes = new Dictionary<string, long[]>
            {
                ["decision"] = [1, 2],
                ["action"] = [1, 2]
            },
            files = new[]
            {
                new { path = "weights.bin" },
                new { path = "tokenizer.json" },
                new { path = "model.onnx" }
            }
        };

        File.WriteAllText(
            Path.Combine(directory, "manifest.json"),
            JsonSerializer.Serialize(manifest));
        return directory;
    }

    private sealed class DeferredArtifactSource : IModelArtifactSource
    {
        private readonly TaskCompletionSource<string> _pendingPath =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<string> ResolveAsync(
            ModelArtifactReference reference,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(reference);
            return _pendingPath.Task;
        }
    }

    private sealed class TestInferenceRuntimeInitializer : IInferenceRuntimeInitializer
    {
        public Task InitializeAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
