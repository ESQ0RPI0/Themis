using Microsoft.Extensions.DependencyInjection;
using Rldc.Core.Packing;
using Rldc.Inference.Extensions;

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

    private sealed class TestModelPacker : IModelPacker
    {
        public string FormatKey => "custom-model";

        public Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class TestLayaModelPacker : IModelPacker
    {
        public string FormatKey => Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey;

        public Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
