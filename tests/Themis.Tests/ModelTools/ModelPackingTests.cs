using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using Themis.Common.Exceptions;
using Themis.Core.Packing;
using Themis.Inference.Extensions;
using Themis.Inference.Gguf;
using Themis.Inference.Gguf.Runtime;
using Themis.Inference.Onnx;

namespace Themis.Tests;

[TestClass]
public sealed class ModelPackingTests
{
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
    public void AddThemisRlcdGgufModelPacker_WhenCalledThroughCompatibilityApi_RegistersGgufPacker()
    {
        var services = new ServiceCollection();
#pragma warning disable CS0618 // Verify the compatibility API remains available until the next major version.
        Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions
            .AddThemisRlcdGgufModelPacker(services);
        using var provider = services.BuildServiceProvider();
        var packer = provider.GetRequiredService<IModelPackerRegistry>().Get(
            Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdGgufFormatKey);
#pragma warning restore CS0618

        Assert.AreEqual(GgufModelPackerServiceCollectionExtensions.RlcdGgufFormatKey, packer.FormatKey);
        Assert.IsInstanceOfType<RlcdGgufModelPacker>(packer);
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
                    ModelRootDirectory = root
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
                    AllowDownload = true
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

        var result = RlcdOnnxModelPacker.SelectExternalDataFiles(request, repositoryFiles);

        CollectionAssert.AreEqual(new[] { "laya.onnx.data" }, result.ToArray());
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

        var result = RlcdOnnxModelPacker.SelectExternalDataFiles(
            request,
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

        var result = RlcdOnnxModelPacker.SelectExternalDataFiles(
            request,
            ["custom/model.onnx.data", "laya.onnx.data"]);

        CollectionAssert.AreEqual(new[] { "custom/weights.bin" }, result.ToArray());
    }

    [TestMethod]
    public void ResolveMaxOptions_WhenGraphHasFixedTwoOptionTensors_CapsTheBundleContract()
    {
        var result = RlcdOnnxModelPacker.ResolveMaxOptions(
            32,
            [-1, 2],
            [-1, 2],
            [-1, 2]);

        Assert.AreEqual(2, result);
    }

    [TestMethod]
    public void ResolveMaxOptions_WhenGraphOptionWidthsAreDynamic_PreservesTheRequestLimit()
    {
        var result = RlcdOnnxModelPacker.ResolveMaxOptions(
            32,
            [-1, -1],
            [-1, -1],
            [-1, -1]);

        Assert.AreEqual(32, result);
    }

    [TestMethod]
    public void ResolveOutputNames_WhenFusedLayaNamesArePresent_MapsDecisionAndActionOutputsByName()
    {
        var result = RlcdOnnxModelPacker.ResolveOutputNames(["act_logits", "logits"]);

        Assert.AreEqual("logits", result.DecisionLogitsOutput);
        Assert.AreEqual("act_logits", result.ActionLogitsOutput);
    }

    [TestMethod]
    public void ResolveOutputNames_WhenLegacyNamesArePresent_PreservesOutputOrder()
    {
        var result = RlcdOnnxModelPacker.ResolveOutputNames(["logits", "linear_123"]);

        Assert.AreEqual("logits", result.DecisionLogitsOutput);
        Assert.AreEqual("linear_123", result.ActionLogitsOutput);
    }

    [TestMethod]
    public void ResolveConfigFileName_WhenRequestedConfigExists_UsesRequestedFile()
    {
        var result = RlcdOnnxModelPacker.ResolveConfigFileName(
            ["rl_agent_config.json", "laya_config.json"],
            "models/rl_agent_config.json");

        Assert.AreEqual("rl_agent_config.json", result);
    }

    [TestMethod]
    public void ResolveConfigFileName_WhenRequestedConfigIsMissing_PreservesLegacyFallback()
    {
        var result = RlcdOnnxModelPacker.ResolveConfigFileName(
            ["laya_config.json"],
            "rl_agent_config.json");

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
