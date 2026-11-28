using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Json;
using Themis.Common.Exceptions;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Gguf;
using Themis.Inference.Gguf.Runtime;
using Themis.Inference.Onnx;

namespace Themis.Tests;

[TestClass]
public sealed class ModelPackingTests
{
    [TestMethod]
    public void ResolveUnderRoot_WhenOutputParentLinksOutsideRoot_RejectsPath()
    {
        // Arrange
        var parent = Path.Combine(
            Path.GetTempPath(),
            "themis-tests",
            Guid.NewGuid().ToString("N"));
        var modelRoot = Path.Combine(parent, "models");
        var externalRoot = Path.Combine(parent, "external");
        Directory.CreateDirectory(modelRoot);
        Directory.CreateDirectory(externalRoot);
        var linkedRoot = Path.Combine(modelRoot, "linked");
        try
        {
            try
            {
                Directory.CreateSymbolicLink(linkedRoot, externalRoot);
            }
            catch (UnauthorizedAccessException)
            {
                Assert.Inconclusive("The test process cannot create symbolic links.");
            }

            // Act
            void Act() =>
                ModelArtifactPath.ResolveUnderRoot(
                    Path.Combine("linked", "bundle"),
                    modelRoot);

            // Assert
            Assert.ThrowsExactly<ArgumentException>(Act);
        }
        finally
        {
            if (Directory.Exists(parent))
                Directory.Delete(parent, recursive: true);
        }
    }

    [TestMethod]
    public void ResolveUnderRoot_WhenOutputFileIsDanglingLink_RejectsPath()
    {
        // Arrange
        var modelRoot = Path.Combine(
            Path.GetTempPath(),
            "themis-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(modelRoot);
        var linkedFile = Path.Combine(modelRoot, "model.onnx");
        var missingExternalFile = Path.Combine(
            Path.GetTempPath(),
            "themis-tests",
            Guid.NewGuid().ToString("N"),
            "model.onnx");
        try
        {
            try
            {
                File.CreateSymbolicLink(linkedFile, missingExternalFile);
            }
            catch (UnauthorizedAccessException)
            {
                Assert.Inconclusive("The test process cannot create symbolic links.");
            }

            // Act
            void Act() => ModelArtifactPath.ResolveUnderRoot(linkedFile, modelRoot);

            // Assert
            Assert.ThrowsExactly<ArgumentException>(Act);
        }
        finally
        {
            if (Directory.Exists(modelRoot))
                Directory.Delete(modelRoot, recursive: true);
        }
    }

    [TestMethod]
    public void AddThemisModelPackers_WhenBuiltInFormatIsRequested_ReturnsRlcdPacker()
    {
        var services = new ServiceCollection()
            .AddThemisOnnxModelPackers();
        using var provider = services.BuildServiceProvider();

        var packer = provider.GetRequiredService<IModelPackerRegistry>().Get(
            Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey);

        Assert.AreEqual(
            Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey,
            packer.FormatKey);
    }

    [TestMethod]
    public void AddThemisOnnxModelPackers_WhenRegistered_ProvidesLoggerFactory()
    {
        var services = new ServiceCollection()
            .AddThemisOnnxModelPackers();
        using var provider = services.BuildServiceProvider();

        Assert.IsNotNull(provider.GetService<ILoggerFactory>());
    }

    [TestMethod]
    public void AddThemisOnnxModelPackers_WhenDefaultsAreConfigured_ExposesOptionsMonitorValues()
    {
        var services = new ServiceCollection()
            .AddThemisOnnxModelPackers(options =>
            {
                options.DefaultRepository = "owner/model";
                options.DefaultModelFile = "model.onnx";
            });
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptionsMonitor<RlcdOnnxPackerOptions>>().CurrentValue;

        Assert.AreEqual("owner/model", options.DefaultRepository);
        Assert.AreEqual("model.onnx", options.DefaultModelFile);
    }

    [TestMethod]
    public void ConfigureThemisRlcdOnnxContractDefaults_WhenConfigured_ExposesTensorNameOptions()
    {
        var services = new ServiceCollection()
            .ConfigureThemisRlcdOnnxContractDefaults(options =>
            {
                options.DefaultTokenIdsInput = "tokens";
                options.DefaultDecisionLogitsOutput = "scores";
            })
            .AddThemisOnnxModelPackers();
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptionsMonitor<RlcdOnnxContractOptions>>().CurrentValue;

        Assert.AreEqual("tokens", options.DefaultTokenIdsInput);
        Assert.AreEqual("scores", options.DefaultDecisionLogitsOutput);
    }

    [TestMethod]
    public void AddThemisOnnxModelPackers_WhenConfigurationSectionIsBound_ExposesConfiguredDefaults()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RlcdOnnxPacker:defaultRepository"] = "owner/model",
                ["RlcdOnnxPacker:defaultRevision"] = "release-1",
                ["RlcdOnnxPacker:defaultModelFile"] = "model.onnx",
                ["RlcdOnnxPacker:defaultTokenizerFile"] = "tokenizer.json",
                ["RlcdOnnxPacker:defaultManifestTemplateFile"] = "manifest-template.json",
                ["RlcdOnnxContract:defaultTokenIdsInput"] = "tokens",
                ["RlcdOnnxContract:defaultDecisionLogitsOutput"] = "scores",
                ["RlcdOnnxPacker:defaultSequenceLength"] = "256",
                ["RlcdOnnxPacker:defaultMaxOptions"] = "12",
                ["RlcdOnnxPacker:includeExtensions:0"] = ".onnx"
            })
            .Build();
        var services = new ServiceCollection();
        services.Configure<RlcdOnnxPackerOptions>(configuration.GetSection("RlcdOnnxPacker"));
        services.Configure<RlcdOnnxContractOptions>(configuration.GetSection("RlcdOnnxContract"));
        services.AddThemisOnnxModelPackers();
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptionsMonitor<RlcdOnnxPackerOptions>>().CurrentValue;
        var contractOptions = provider.GetRequiredService<IOptionsMonitor<RlcdOnnxContractOptions>>().CurrentValue;

        Assert.AreEqual("owner/model", options.DefaultRepository);
        Assert.AreEqual("release-1", options.DefaultRevision);
        Assert.AreEqual("model.onnx", options.DefaultModelFile);
        Assert.AreEqual("tokenizer.json", options.DefaultTokenizerFile);
        Assert.AreEqual("manifest-template.json", options.DefaultManifestTemplateFile);
        Assert.AreEqual("tokens", contractOptions.DefaultTokenIdsInput);
        Assert.AreEqual("scores", contractOptions.DefaultDecisionLogitsOutput);
        Assert.AreEqual(256, options.DefaultSequenceLength);
        Assert.AreEqual(12, options.DefaultMaxOptions);
        CollectionAssert.AreEqual(new[] { ".onnx" }, options.IncludeExtensions.ToArray());
    }

    [TestMethod]
    public void AddThemisRlcdGgufModelPacker_WhenBuiltInFormatIsRequested_ReturnsGgufPacker()
    {
        var services = new ServiceCollection();
        GgufModelPackerServiceCollectionExtensions.AddThemisRlcdGgufModelPacker(services);
        using var provider = services.BuildServiceProvider();

        var packer = provider.GetRequiredService<IModelPackerRegistry>().Get(
            GgufModelPackerServiceCollectionExtensions.RlcdGgufFormatKey);

        Assert.AreEqual(
            GgufModelPackerServiceCollectionExtensions.RlcdGgufFormatKey,
            packer.FormatKey);
    }

    [TestMethod]
    public async Task RlcdGgufPacker_WhenDownloadIsNotAllowed_ThrowsThemisConfigurationException()
    {
        var root = CreateTemporaryDirectory();
        using var provider = new ServiceCollection().BuildServiceProvider();
        try
        {
            var packer = new RlcdGgufModelPacker(provider);
            var exception = await Assert.ThrowsExactlyAsync<ThemisConfigurationException>(() =>
                packer.PackAsync(new ModelPackRequest
                {
                    Source = "fr0stbit3/laya-gguf",
                    OutputDirectory = "bundle",
                    ModelRootDirectory = root,
                    ModelFile = "laya-Q8_0.gguf",
                    HeadFile = "laya-head.safetensors",
                    TokenizerFile = "tokenizer.json",
                    ConfigFile = "rl_agent_config.json"
                }));

            StringAssert.Contains(exception.Message, "Model downloads are disabled");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public async Task RlcdGgufPacker_WhenDownloaderIsMissing_ThrowsThemisConfigurationException()
    {
        var root = CreateTemporaryDirectory();
        using var provider = new ServiceCollection().BuildServiceProvider();
        try
        {
            var packer = new RlcdGgufModelPacker(provider);
            var exception = await Assert.ThrowsExactlyAsync<ThemisConfigurationException>(() =>
                packer.PackAsync(new ModelPackRequest
                {
                    Source = "fr0stbit3/laya-gguf",
                    OutputDirectory = "bundle",
                    ModelRootDirectory = root,
                    AllowDownload = true,
                    ModelFile = "laya-Q8_0.gguf",
                    HeadFile = "laya-head.safetensors",
                    TokenizerFile = "tokenizer.json",
                    ConfigFile = "rl_agent_config.json"
                }));

            StringAssert.Contains(exception.Message, "no IModelDownloader is registered");
            Assert.IsInstanceOfType<InvalidOperationException>(exception.InnerException);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void ModelPackerRegistry_WhenFormatIsMissing_ThrowsKeyNotFoundException()
    {
        var services = new ServiceCollection()
            .AddThemisOnnxModelPackers();
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<KeyNotFoundException>(
            () => provider.GetRequiredService<IModelPackerRegistry>().Get("custom-model"));
    }

    [TestMethod]
    public void ModelPackerRegistry_WhenNoPackerIsRegistered_ThrowsKeyNotFoundException()
    {
        var services = new ServiceCollection()
            .AddThemisModelPackers();
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<KeyNotFoundException>(
            () => provider.GetRequiredService<IModelPackerRegistry>().Get(
                Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey));
    }

    [TestMethod]
    public void AddThemisModelPackers_WhenCustomKeyedPackerIsRegistered_ResolvesCustomImplementation()
    {
        var services = new ServiceCollection()
            .AddThemisModelPackers()
            .AddKeyedSingleton<IModelPacker, TestModelPacker>("custom-model");
        using var provider = services.BuildServiceProvider();

        var packer = provider.GetRequiredService<IModelPackerRegistry>().Get("custom-model");

        Assert.IsInstanceOfType<TestModelPacker>(packer);
    }

    [TestMethod]
    public void AddThemisOnnxModelPackers_WhenBuiltInKeyIsCustomized_PreservesCustomImplementation()
    {
        var services = new ServiceCollection()
            .AddKeyedSingleton<IModelPacker, TestRlcdModelPacker>(
                Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey)
            .AddThemisOnnxModelPackers();
        using var provider = services.BuildServiceProvider();

        var packer = provider.GetRequiredService<IModelPackerRegistry>().Get(
            Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey);

        Assert.IsInstanceOfType<TestRlcdModelPacker>(packer);
    }

    [TestMethod]
    public void SelectExternalDataFiles_WhenSelectedModelSidecarExists_ReturnsOnlyMatchingSidecar()
    {
        var request = new ModelPackRequest
        {
            Source = "Mattepiu/laya-onnx",
            OutputDirectory = "bundle",
            ModelFile = "laya.onnx"
        };
        var repositoryFiles = new[]
        {
            "laya.onnx.data",
            "fp16_onlygpu_unverified/laya_fp16.onnx.data"
        };

        var result = RlcdOnnxPackSettingsResolver.SelectExternalDataFiles(
            request.ModelFile,
            request.ExternalDataFiles,
            repositoryFiles);

        CollectionAssert.AreEqual(new[] { "laya.onnx.data" }, result.ToArray());
    }

    [TestMethod]
    public void ResolveSettings_WhenRequestValuesAreMissing_UsesConfiguredDefaults()
    {
        var request = new ModelPackRequest { OutputDirectory = "bundle" };
        var options = new RlcdOnnxPackerOptions
        {
            DefaultRepository = "owner/model",
            DefaultRevision = "release-1",
            DefaultModelFile = "models/decision.onnx",
            DefaultTokenizerFile = "tokenizer/tokenizer.json",
            DefaultConfigFile = "config/model.json",
            DefaultManifestTemplateFile = "config/manifest-template.json",
            DefaultSequenceLength = 256,
            DefaultMaxOptions = 12,
            ExternalDataFiles = ["weights/model.bin"],
            IncludeFileNames = ["decision.onnx"],
            IncludeExtensions = [".json"],
            ExcludeFileNames = ["README.md"],
            ExcludeExtensions = [".md"]
        };

        var settings = RlcdOnnxPackSettingsResolver.Resolve(
            request,
            options,
            new RlcdOnnxContractOptions());

        Assert.AreEqual("owner/model", settings.Source);
        Assert.AreEqual("release-1", settings.Revision);
        Assert.AreEqual("models/decision.onnx", settings.ModelFile);
        Assert.AreEqual("tokenizer/tokenizer.json", settings.TokenizerFile);
        Assert.AreEqual("config/model.json", settings.ConfigFile);
        Assert.AreEqual("config/manifest-template.json", settings.ManifestTemplateFile);
        Assert.IsNull(settings.DefaultTokenIdsInput);
        Assert.AreEqual(256, settings.SequenceLength);
        Assert.AreEqual(12, settings.MaxOptions);
        CollectionAssert.AreEqual(new[] { "weights/model.bin" }, settings.ExternalDataFiles.ToArray());
        CollectionAssert.AreEqual(new[] { "decision.onnx" }, settings.IncludeFileNames.ToArray());
        CollectionAssert.AreEqual(new[] { ".json" }, settings.IncludeExtensions.ToArray());
        CollectionAssert.AreEqual(new[] { "README.md" }, settings.ExcludeFileNames.ToArray());
        CollectionAssert.AreEqual(new[] { ".md" }, settings.ExcludeExtensions.ToArray());
    }

    [TestMethod]
    public void ResolveSettings_WhenRequestValuesAreProvided_PrefersRequestValues()
    {
        var request = new ModelPackRequest
        {
            OutputDirectory = "bundle",
            Source = "other/model",
            Revision = "commit-2",
            ModelFile = "export.onnx",
            TokenizerFile = "vocab/tokenizer.json",
            ManifestTemplateFile = "custom/manifest-template.json",
            SequenceLength = 128,
            MaxOptions = 8,
            IncludeExtensions = [".onnx"]
        };
        var options = new RlcdOnnxPackerOptions
        {
            DefaultRepository = "owner/model",
            DefaultRevision = "release-1",
            DefaultModelFile = "model.onnx",
            DefaultTokenizerFile = "tokenizer.json",
            DefaultManifestTemplateFile = "manifest-template.json",
            DefaultSequenceLength = 256,
            DefaultMaxOptions = 12,
            IncludeExtensions = [".json"]
        };

        var settings = RlcdOnnxPackSettingsResolver.Resolve(
            request,
            options,
            new RlcdOnnxContractOptions());

        Assert.AreEqual("other/model", settings.Source);
        Assert.AreEqual("commit-2", settings.Revision);
        Assert.AreEqual("export.onnx", settings.ModelFile);
        Assert.AreEqual("vocab/tokenizer.json", settings.TokenizerFile);
        Assert.AreEqual("custom/manifest-template.json", settings.ManifestTemplateFile);
        Assert.AreEqual(128, settings.SequenceLength);
        Assert.AreEqual(8, settings.MaxOptions);
        CollectionAssert.AreEqual(new[] { ".onnx" }, settings.IncludeExtensions.ToArray());
    }

    [TestMethod]
    public void ResolveSettings_WhenTensorNameDefaultsAreConfigured_UsesConfiguredDefaults()
    {
        var request = new ModelPackRequest { OutputDirectory = "bundle" };
        var options = new RlcdOnnxPackerOptions();
        var contractOptions = new RlcdOnnxContractOptions
        {
            DefaultTokenIdsInput = "tokens",
            DefaultAttentionMaskInput = "mask",
            DefaultMarkerPositionsInput = "positions",
            DefaultMarkerMaskInput = "positions_mask",
            DefaultQuestionTypeInput = "question_type",
            DefaultDecisionLogitsOutput = "scores",
            DefaultActionLogitsOutput = "actions"
        };

        var settings = RlcdOnnxPackSettingsResolver.Resolve(request, options, contractOptions);

        Assert.AreEqual("tokens", settings.DefaultTokenIdsInput);
        Assert.AreEqual("mask", settings.DefaultAttentionMaskInput);
        Assert.AreEqual("positions", settings.DefaultMarkerPositionsInput);
        Assert.AreEqual("positions_mask", settings.DefaultMarkerMaskInput);
        Assert.AreEqual("question_type", settings.DefaultQuestionTypeInput);
        Assert.AreEqual("scores", settings.DefaultDecisionLogitsOutput);
        Assert.AreEqual("actions", settings.DefaultActionLogitsOutput);
    }

    [TestMethod]
    public void ResolveSettings_WhenTensorNameDefaultIsWhitespace_ThrowsThemisConfigurationException()
    {
        var request = new ModelPackRequest { OutputDirectory = "bundle" };
        var options = new RlcdOnnxPackerOptions();
        var contractOptions = new RlcdOnnxContractOptions { DefaultTokenIdsInput = " " };

        Assert.ThrowsExactly<ThemisConfigurationException>(
            () => RlcdOnnxPackSettingsResolver.Resolve(request, options, contractOptions));
    }

    [TestMethod]
    public void ResolveContractName_WhenTemplateAndOptionsAreConfigured_PrefersTemplateValue()
    {
        var result = RlcdOnnxModelContractResolver.ResolveContractName(
            "template_name",
            "configured_name",
            "graph_name");

        Assert.AreEqual("template_name", result);
    }

    [TestMethod]
    public void ResolveContractName_WhenOnlyOptionsAreConfigured_PrefersConfiguredValue()
    {
        var result = RlcdOnnxModelContractResolver.ResolveContractName(
            null,
            "configured_name",
            "graph_name");

        Assert.AreEqual("configured_name", result);
    }

    [TestMethod]
    public void SelectExternalDataFiles_WhenModelHasNoSidecar_DoesNotSelectUnrelatedWeights()
    {
        var request = new ModelPackRequest
        {
            Source = "Mattepiu/laya-onnx",
            OutputDirectory = "bundle",
            ModelFile = "int8/laya_int8.onnx"
        };

        var result = RlcdOnnxPackSettingsResolver.SelectExternalDataFiles(
            request.ModelFile,
            request.ExternalDataFiles,
            ["laya.onnx.data", "fp16_onlygpu_unverified/laya_fp16.onnx.data"]);

        Assert.IsEmpty(result);
    }

    [TestMethod]
    public void SelectExternalDataFiles_WhenRequestSpecifiesExternalFiles_UsesOnlyThoseFiles()
    {
        var request = new ModelPackRequest
        {
            Source = "Mattepiu/laya-onnx",
            OutputDirectory = "bundle",
            ModelFile = "custom/model.onnx",
            ExternalDataFiles = ["custom/weights.bin", "custom/weights.bin"]
        };

        var result = RlcdOnnxPackSettingsResolver.SelectExternalDataFiles(
            request.ModelFile,
            request.ExternalDataFiles,
            ["custom/model.onnx.data", "laya.onnx.data"]);

        CollectionAssert.AreEqual(new[] { "custom/weights.bin" }, result.ToArray());
    }

    [TestMethod]
    public void ResolveLocalArtifact_WhenConfiguredNameIsMissingAndOneOnnxExists_UsesTheLocalModel()
    {
        var result = RlcdOnnxPackSettingsResolver.ResolveLocalArtifact(
            "model.onnx",
            ["onnx/decision-export.onnx", "tokenizer.json"],
            "ONNX model",
            ".onnx",
            "model.onnx",
            allowUniqueExtensionFallback: true);

        Assert.AreEqual("onnx/decision-export.onnx", result);
    }

    [TestMethod]
    public void ResolveLocalArtifact_WhenSeveralOnnxFilesExist_RequiresExplicitSelection()
    {
        Assert.ThrowsExactly<ThemisConfigurationException>(() =>
            RlcdOnnxPackSettingsResolver.ResolveLocalArtifact(
                "model.onnx",
                ["model-a.onnx", "model-b.onnx", "tokenizer.json"],
                "ONNX model",
                ".onnx",
                "model.onnx",
                allowUniqueExtensionFallback: true));
    }

    [TestMethod]
    public void ResolveLocalArtifact_WhenTokenizerIsMissing_DoesNotSelectAnUnrelatedJsonFile()
    {
        Assert.ThrowsExactly<InvalidDataException>(() =>
            RlcdOnnxPackSettingsResolver.ResolveLocalArtifact(
                "tokenizer.json",
                ["config.json"],
                "tokenizer",
                ".json",
                "tokenizer.json",
                allowUniqueExtensionFallback: false));
    }

    [TestMethod]
    public void ModelArtifactFileSelection_WhenExtensionIsAllowedButNameIsExcluded_ExcludesFile()
    {
        var result = ModelArtifactFileSelection.IsIncluded(
            "nested/model.gguf",
            [],
            [".gguf"],
            ["model.gguf"],
            []);

        Assert.IsFalse(result);
    }

    [TestMethod]
    public void ModelArtifactFileSelection_WhenNestedFilesShareBasename_RejectsFlatMapping()
    {
        Assert.ThrowsExactly<InvalidDataException>(() =>
            ModelArtifactFileSelection.CreateFlatPathMap(
                ["models/one/model.onnx", "models/two/model.onnx"],
                [],
                [],
                [],
                []));
    }

    [TestMethod]
    public void ModelArtifactFileSelection_WhenRepositoryPathIsNested_MapsToBasename()
    {
        var result = ModelArtifactFileSelection.CreateFlatPathMap(
            ["models/decision.onnx"],
            [],
            [],
            [],
            []);

        Assert.AreEqual("decision.onnx", result["models/decision.onnx"]);
    }

    [TestMethod]
    public void ResolveMaxOptions_WhenGraphHasFixedTwoOptionTensors_CapsTheBundleContract()
    {
        var result = RlcdOnnxModelContractResolver.ResolveMaxOptions(
            32,
            [-1, 2],
            [-1, 2],
            [-1, 2]);

        Assert.AreEqual(2, result);
    }

    [TestMethod]
    public void ResolveMaxOptions_WhenGraphOptionWidthsAreDynamic_PreservesTheRequestLimit()
    {
        var result = RlcdOnnxModelContractResolver.ResolveMaxOptions(
            32,
            [-1, -1],
            [-1, -1],
            [-1, -1]);

        Assert.AreEqual(32, result);
    }

    [TestMethod]
    public void ResolveOutputNames_WhenFusedLayaNamesArePresent_MapsDecisionAndActionOutputsByName()
    {
        var result = RlcdOnnxModelContractResolver.ResolveOutputNames(["act_logits", "logits"]);

        Assert.AreEqual("logits", result.DecisionLogitsOutput);
        Assert.AreEqual("act_logits", result.ActionLogitsOutput);
    }

    [TestMethod]
    public void ResolveOutputNames_WhenLegacyNamesArePresent_PreservesOutputOrder()
    {
        var result = RlcdOnnxModelContractResolver.ResolveOutputNames(["logits", "linear_123"]);

        Assert.AreEqual("logits", result.DecisionLogitsOutput);
        Assert.AreEqual("linear_123", result.ActionLogitsOutput);
    }

    [TestMethod]
    public void Parse_WhenOverridesAreValid_ParsesSupportedValues()
    {
        const string templateJson = """
            {
              "modelId": "laya-custom",
              "architecture": "custom-laya-export",
              "rlcdModelContract": {
                "tokenIdsInput": "tokens",
                "markerPositionsInput": "positions",
                "decisionLogitsOutput": "scores",
                "temperature": [1.1, 1.2],
                "temperatureByOptions": {"choice:2": 1.3}
              }
            }
            """;

        var template = RlcdOnnxManifestTemplate.Parse(templateJson);

        Assert.AreEqual("laya-custom", template.ModelId);
        Assert.AreEqual("custom-laya-export", template.Architecture);
        Assert.AreEqual("tokens", template.TokenIdsInput);
        Assert.AreEqual("positions", template.MarkerPositionsInput);
        Assert.AreEqual("scores", template.DecisionLogitsOutput);
        var temperatures = template.Temperature;
        Assert.IsNotNull(temperatures);
        CollectionAssert.AreEqual(new[] { 1.1, 1.2 }, temperatures.ToArray());
        var optionTemperatures = template.TemperatureByOptions;
        Assert.IsNotNull(optionTemperatures);
        Assert.AreEqual(1.3, optionTemperatures["choice:2"]);
    }

    [TestMethod]
    [DataRow("""{"contractType":"custom"}""")]
    [DataRow("""{"rlcdModelContract":{"inputNames":["input_ids"]}}""")]
    public void Parse_WhenUnsupportedPropertiesAreProvided_ThrowsInvalidDataException(
        string templateJson)
    {
        Assert.ThrowsExactly<InvalidDataException>(() =>
            RlcdOnnxManifestTemplate.Parse(templateJson));
    }

    [TestMethod]
    public void Parse_WhenTemperatureIsNotPositive_ThrowsInvalidDataException()
    {
        const string templateJson = """{"rlcdModelContract":{"temperature":[0]}}""";

        Assert.ThrowsExactly<InvalidDataException>(() =>
            RlcdOnnxManifestTemplate.Parse(templateJson));
    }

    [TestMethod]
    public void ResolveConfigFileName_WhenRequestedConfigExists_UsesRequestedFile()
    {
        var result = RlcdOnnxBundleManifestBuilder.ResolveConfigFileName(
            ["rl_agent_config.json", "laya_config.json"],
            "models/rl_agent_config.json");

        Assert.AreEqual("rl_agent_config.json", result);
    }

    [TestMethod]
    public void ResolveConfigFileName_WhenRequestedConfigIsMissing_PreservesLegacyFallback()
    {
        var result = RlcdOnnxBundleManifestBuilder.ResolveConfigFileName(
            ["laya_config.json"],
            "rl_agent_config.json");

        Assert.AreEqual("laya_config.json", result);
    }

    [TestMethod]
    public void ResolveConfigFileName_WhenNoConfigIsRequestedAndLegacyConfigIsMissing_ReturnsNull()
    {
        var result = RlcdOnnxBundleManifestBuilder.ResolveConfigFileName(
            ["model.onnx", "tokenizer.json"],
            string.Empty);

        Assert.IsNull(result);
    }

    [TestMethod]
    public void ResolveConfigFileName_WhenNoConfigIsRequested_PreservesLegacyFallback()
    {
        var result = RlcdOnnxBundleManifestBuilder.ResolveConfigFileName(
            ["model.onnx", "laya_config.json"],
            string.Empty);

        Assert.AreEqual("laya_config.json", result);
    }

    private sealed class TestModelPacker : IModelPacker
    {
        public string FormatKey => "custom-model";

        public Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class TestRlcdModelPacker : IModelPacker
    {
        public string FormatKey => Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey;

        public Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
