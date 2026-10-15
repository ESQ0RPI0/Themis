using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rldc.Common;
using Rldc.Common.Requests;
using Rldc.Core;
using Rldc.Core.Interfaces;
using Rldc.Inference;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Models;
using Rldc.Inference.Ollama.Extensions;
using Rldc.Inference.Providers;
using Rldc.Tests.Models;

namespace Rldc.Tests;

[TestClass]
public sealed class RldcServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddRldc_WhenModelBundleIsMissing_FailsFastOnProviderResolution()
    {
        var services = new ServiceCollection();
        services.AddRldc();
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<InvalidOperationException>(
            () => provider.GetRequiredService<IDecisionInferenceProvider>());
    }

    [TestMethod]
    public void AddRldc_WhenBundleDirectoryIsConfigured_RoutesUnspecifiedRequestsToManifestModelId()
    {
        var bundleDirectory = CreateBundle("mattepiu-laya-onnx");
        try
        {
            var services = new ServiceCollection();
            services.AddRldc(options => options.ModelBundleDirectory = bundleDirectory);
            using var provider = services.BuildServiceProvider();
            var request = new DecisionRequest(
                JsonSerializer.SerializeToElement("A customer needs a response."),
                "Which action should be taken?",
                new Dictionary<string, QuestionDefinition>());

            var route = provider.GetRequiredService<RldcDecisionRouter>().Route(request);

            Assert.AreEqual("mattepiu-laya-onnx", route.Model);
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void AddRldc_WhenBundleDirectoryIsRelative_ThrowsInvalidOperationException()
    {
        var services = new ServiceCollection();
        services.AddRldc(options => options.ModelBundleDirectory = "models\\prepared");
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<InvalidOperationException>(
            () => provider.GetRequiredService<IDecisionInferenceProvider>());
    }

    [TestMethod]
    public void AddRldc_WhenDefaultModelDoesNotMatchBundleId_ThrowsInvalidOperationException()
    {
        var bundleDirectory = CreateBundle("mattepiu-laya-onnx");
        try
        {
            var services = new ServiceCollection();
            services.AddRldc(options =>
            {
                options.ModelBundleDirectory = bundleDirectory;
                options.DefaultModel = "english";
            });
            using var provider = services.BuildServiceProvider();

            Assert.ThrowsExactly<InvalidOperationException>(
                () => provider.GetRequiredService<RldcDecisionRouter>());
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void AddRldc_WhenCustomSingleModelProviderIsConfigured_RoutesToConfiguredDefaultModel()
    {
        var services = new ServiceCollection();
        services.AddRldc(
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

        var route = provider.GetRequiredService<RldcDecisionRouter>().Route(request);

        Assert.AreEqual("vendor-model-v1", route.Model);
    }

    [TestMethod]
    public void AddRldc_WhenHuggingFaceRepositoryIsConfigured_ResolvesLazyRemoteProvider()
    {
        var services = new ServiceCollection();
        services.AddRldc(options =>
        {
            options.Model = "https://huggingface.co/owner/model/tree/revision";
        });
        services.AddSingleton<IModelArtifactSource, DeferredArtifactSource>();
        using var provider = services.BuildServiceProvider();

        var inferenceProvider = provider.GetRequiredService<IDecisionInferenceProvider>();

        Assert.IsNotNull(inferenceProvider);
    }

    [TestMethod]
    public void AddRldc_WhenServicesAreConfigured_UsesCustomProvidersAndArtifactSource()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new TestDeterministicProvider();
        var artifactSource = new DeferredArtifactSource();
        services.AddRldc(
            options => options.Model = "https://huggingface.co/owner/model",
            configuredServices =>
            {
                configuredServices.AddSingleton<IInferenceProvider>(inferenceProvider);
                configuredServices.AddSingleton<IDecisionInferenceProvider>(inferenceProvider);
                configuredServices.AddSingleton<IModelArtifactSource>(artifactSource);
            });
        using var provider = services.BuildServiceProvider();

        Assert.AreSame(inferenceProvider, provider.GetRequiredService<IInferenceProvider>());
        Assert.AreSame(inferenceProvider, provider.GetRequiredService<IDecisionInferenceProvider>());
        Assert.AreSame(artifactSource, provider.GetRequiredService<IModelArtifactSource>());
    }

    [TestMethod]
    public void AddRldc_WhenRuntimeInitializerIsCustomized_PreservesCustomRegistration()
    {
        var initializer = new TestInferenceRuntimeInitializer();
        var services = new ServiceCollection();
        services.AddRldc(
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceRuntimeInitializer>(initializer));
        using var provider = services.BuildServiceProvider();

        Assert.AreSame(initializer, provider.GetRequiredService<IInferenceRuntimeInitializer>());
    }

    [TestMethod]
    public void AddRldc_WhenRuntimeInitializerIsNotCustomized_RegistersDefault()
    {
        var services = new ServiceCollection();
        services.AddRldc();
        using var provider = services.BuildServiceProvider();

        Assert.IsNotNull(provider.GetRequiredService<IInferenceRuntimeInitializer>());
    }

    [TestMethod]
    public void AddRldc_WhenRegistered_ProvidesHttpClientFactory()
    {
        var services = new ServiceCollection();
        services.AddRldc();
        using var provider = services.BuildServiceProvider();

        Assert.IsNotNull(provider.GetRequiredService<IHttpClientFactory>());
    }

    [TestMethod]
    public void AddRldc_WhenDownloadsAreNotConfigured_DisablesModelDownloads()
    {
        var services = new ServiceCollection();
        services.AddRldc();
        using var provider = services.BuildServiceProvider();

        Assert.IsFalse(
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<RldcOptions>>()
                .Value.AllowModelDownloads);
    }

    [TestMethod]
    public void AddRldcHuggingFaceModelDownloader_WhenRegistered_ProvidesDownloaderService()
    {
        var services = new ServiceCollection();
        services.AddRldcHuggingFaceModelDownloader();
        using var provider = services.BuildServiceProvider();

        Assert.IsNotNull(provider.GetRequiredService<IModelDownloader>());
    }

    [TestMethod]
    public void AddRldcOllama_WhenDefaultModelIsConfigured_RegistersProviderAndCatalog()
    {
        var services = new ServiceCollection();
        services.AddRldc();
        services.AddRldcOllama(options => options.DefaultModel = "qwen2.5:latest");
        using var provider = services.BuildServiceProvider();

        var inferenceProvider = provider.GetRequiredService<IInferenceProvider>();
        var modelCatalog = provider.GetRequiredService<IOllamaModelCatalog>();

        Assert.IsInstanceOfType<OllamaInferenceProvider>(inferenceProvider);
        Assert.IsNotNull(modelCatalog);
        Assert.AreEqual(
            "qwen2.5:latest",
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<OllamaOptions>>().Value.DefaultModel);
    }

    [TestMethod]
    public void AddRldcOllamaChat_WhenRegistered_DoesNotRegisterDecisionRuntime()
    {
        var services = new ServiceCollection();
        services.AddRldcOllamaChat(options => options.DefaultModel = "qwen2.5:latest");
        using var provider = services.BuildServiceProvider();

        Assert.IsFalse(services.Any(descriptor => descriptor.ServiceType == typeof(IDecisionInferenceProvider)));
        Assert.IsInstanceOfType(
            provider.GetRequiredService<IInferenceProvider>(),
            typeof(OllamaInferenceProvider));
        Assert.IsNotNull(provider.GetRequiredService<IOllamaModelCatalog>());
    }

    [TestMethod]
    public void AddRldcOllamaSystemOneDecisionInference_WhenRegisteredWithRldc_ReplacesDecisionProviderOnly()
    {
        var services = new ServiceCollection();
        services.AddRldc(
            options =>
            {
                options.DefaultModel = "nimble";
                options.RouteUnspecifiedRequestsToDefaultModel = true;
            },
            configureServices: registrations =>
                registrations.AddRldcOllamaSystemOneDecisionInference(
                    options => options.Endpoint = new Uri("http://localhost:11434/")));
        services.AddRldcOllamaChat(options => options.DefaultModel = "qwen2.5:latest");
        using var provider = services.BuildServiceProvider();

        var decisionProvider = provider.GetRequiredService<IDecisionInferenceProvider>();
        var chatProvider = provider.GetRequiredService<IInferenceProvider>();
        var decisionRouter = provider.GetRequiredService<RldcDecisionRouter>();

        Assert.IsInstanceOfType<OllamaSystemOneDecisionInferenceProvider>(decisionProvider);
        Assert.IsInstanceOfType<OllamaInferenceProvider>(chatProvider);
        Assert.AreEqual("nimble", decisionRouter.Route(new DecisionRequest(
            JsonSerializer.SerializeToElement(new { state = "test" }),
            "Evaluate this test state.",
            new Dictionary<string, QuestionDefinition>
            {
                ["is_test"] = new(QuestionType.Noul, "Is this a test?")
            })).Model);
    }

    private static string CreateBundle(string modelId)
    {
        var directory = Path.Combine(Path.GetTempPath(), "rldc-tests", Guid.NewGuid().ToString("N"));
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
