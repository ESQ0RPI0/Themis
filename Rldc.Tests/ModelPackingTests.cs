using Microsoft.Extensions.DependencyInjection;
using Rldc.Core.Packing;
using Rldc.Inference.Extensions;
using Rldc.Inference.Gguf;
using Rldc.Inference.Onnx;

namespace Rldc.Tests;

[TestClass]
public sealed class ModelPackingTests
{
    [TestMethod]
    public void AddRldcModelPackers_WhenBuiltInFormatIsRequested_ReturnsLayaPacker()
    {
        var services = new ServiceCollection()
            .AddRldcOnnxModelPackers();
        using var provider = services.BuildServiceProvider();

        var packer = provider.GetRequiredService<IModelPackerRegistry>().Get(
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey);

        Assert.AreEqual(
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey,
            packer.FormatKey);
    }

    [TestMethod]
    public void AddRldcLayaGgufModelPacker_WhenBuiltInFormatIsRequested_ReturnsGgufPacker()
    {
        var services = new ServiceCollection()
            .AddRldcLayaGgufModelPacker();
        using var provider = services.BuildServiceProvider();

        var packer = provider.GetRequiredService<IModelPackerRegistry>().Get(
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaGgufFormatKey);

        Assert.AreEqual(
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaGgufFormatKey,
            packer.FormatKey);
    }

    [TestMethod]
    public async Task LayaGgufPacker_WhenDownloadIsNotAllowed_ExplainsLocalArtifactRequirement()
    {
        var root = CreateTemporaryDirectory();
        using var provider = new ServiceCollection().BuildServiceProvider();
        try
        {
            var packer = new LayaGgufModelPacker(provider);
            var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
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
    public async Task LayaGgufPacker_WhenDownloaderIsMissing_ExplainsRequiredRegistration()
    {
        var root = CreateTemporaryDirectory();
        using var provider = new ServiceCollection().BuildServiceProvider();
        try
        {
            var packer = new LayaGgufModelPacker(provider);
            var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
                packer.PackAsync(new ModelPackRequest
                {
                    Source = "fr0stbit3/laya-gguf",
                    OutputDirectory = "bundle",
                    ModelRootDirectory = root,
                    AllowDownload = true
                }));

            StringAssert.Contains(exception.Message, "no IModelDownloader is registered");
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
            .AddRldcOnnxModelPackers();
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<KeyNotFoundException>(
            () => provider.GetRequiredService<IModelPackerRegistry>().Get("custom-model"));
    }

    [TestMethod]
    public void ModelPackerRegistry_WhenNoPackerIsRegistered_ThrowsKeyNotFoundException()
    {
        var services = new ServiceCollection()
            .AddRldcModelPackers();
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<KeyNotFoundException>(
            () => provider.GetRequiredService<IModelPackerRegistry>().Get(
                Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey));
    }

    [TestMethod]
    public void AddRldcModelPackers_WhenCustomKeyedPackerIsRegistered_ResolvesCustomImplementation()
    {
        var services = new ServiceCollection()
            .AddRldcModelPackers()
            .AddKeyedSingleton<IModelPacker, TestModelPacker>("custom-model");
        using var provider = services.BuildServiceProvider();

        var packer = provider.GetRequiredService<IModelPackerRegistry>().Get("custom-model");

        Assert.IsInstanceOfType<TestModelPacker>(packer);
    }

    [TestMethod]
    public void AddRldcOnnxModelPackers_WhenBuiltInKeyIsCustomized_PreservesCustomImplementation()
    {
        var services = new ServiceCollection()
            .AddKeyedSingleton<IModelPacker, TestLayaModelPacker>(
                Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey)
            .AddRldcOnnxModelPackers();
        using var provider = services.BuildServiceProvider();

        var packer = provider.GetRequiredService<IModelPackerRegistry>().Get(
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey);

        Assert.IsInstanceOfType<TestLayaModelPacker>(packer);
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

        var result = LayaOnnxModelPacker.SelectExternalDataFiles(request, repositoryFiles);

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

        var result = LayaOnnxModelPacker.SelectExternalDataFiles(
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

        var result = LayaOnnxModelPacker.SelectExternalDataFiles(
            request,
            ["custom/model.onnx.data", "laya.onnx.data"]);

        CollectionAssert.AreEqual(new[] { "custom/weights.bin" }, result.ToArray());
    }

    [TestMethod]
    public void ResolveMaxOptions_WhenGraphHasFixedTwoOptionTensors_CapsTheBundleContract()
    {
        var result = LayaOnnxModelPacker.ResolveMaxOptions(
            32,
            [-1, 2],
            [-1, 2],
            [-1, 2]);

        Assert.AreEqual(2, result);
    }

    [TestMethod]
    public void ResolveMaxOptions_WhenGraphOptionWidthsAreDynamic_PreservesTheRequestLimit()
    {
        var result = LayaOnnxModelPacker.ResolveMaxOptions(
            32,
            [-1, -1],
            [-1, -1],
            [-1, -1]);

        Assert.AreEqual(32, result);
    }

    private sealed class TestModelPacker : IModelPacker
    {
        public string FormatKey => "custom-model";

        public Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "rldc-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class TestLayaModelPacker : IModelPacker
    {
        public string FormatKey => Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey;

        public Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
