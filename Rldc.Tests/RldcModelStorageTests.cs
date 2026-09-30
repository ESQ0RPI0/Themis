namespace Rldc.Tests;

[TestClass]
public sealed class RldcModelStorageTests
{
    [TestMethod]
    public void ResolveRequiredRoot_WhenEnvironmentDirectoryIsMissing_ThrowsInvalidOperationException()
    {
        Assert.ThrowsExactly<InvalidOperationException>(
            () => RldcModelStorage.ResolveRequiredRoot(null, null));
    }

    [TestMethod]
    public void ResolveRequiredRoot_WhenEnvironmentDirectoryIsRelative_ThrowsInvalidOperationException()
    {
        Assert.ThrowsExactly<InvalidOperationException>(
            () => RldcModelStorage.ResolveRequiredRoot("models", null));
    }

    [TestMethod]
    public void ResolveRequiredRoot_WhenConfiguredDirectoryDiffers_ThrowsInvalidOperationException()
    {
        var environmentPath = Path.Combine(Path.GetTempPath(), "rldc-models");
        var configuredPath = Path.Combine(Path.GetTempPath(), "other-models");

        Assert.ThrowsExactly<InvalidOperationException>(
            () => RldcModelStorage.ResolveRequiredRoot(environmentPath, configuredPath));
    }

    [TestMethod]
    public void ResolveRequiredRoot_WhenConfiguredDirectoryMatches_ReturnsAbsolutePath()
    {
        var environmentPath = Path.Combine(Path.GetTempPath(), "rldc-models");

        var result = RldcModelStorage.ResolveRequiredRoot(environmentPath, environmentPath);

        Assert.AreEqual(Path.GetFullPath(environmentPath), result);
    }

    [TestMethod]
    public void ResolveCacheDirectory_WhenConfiguredOutsideRoot_ThrowsArgumentException()
    {
        var storagePath = Path.Combine(Path.GetTempPath(), "rldc-models");
        var cachePath = Path.Combine(Path.GetTempPath(), "outside-cache");

        Assert.ThrowsExactly<ArgumentException>(
            () => RldcModelStorage.ResolveCacheDirectory(storagePath, cachePath));
    }

    [TestMethod]
    public void ResolveCacheDirectory_WhenNotConfigured_UsesCacheUnderRoot()
    {
        var storagePath = Path.Combine(Path.GetTempPath(), "rldc-models");

        var result = RldcModelStorage.ResolveCacheDirectory(storagePath, null);

        Assert.AreEqual(
            Path.Combine(Path.GetFullPath(storagePath), RldcModelStorage.CacheDirectoryName),
            result);
    }
}
