namespace Themis.Tests;

[TestClass]
public sealed class ThemisModelStorageTests
{
    [TestMethod]
    public void ResolveRequiredRoot_WhenEnvironmentDirectoryIsMissing_ThrowsInvalidOperationException()
    {
        Assert.ThrowsExactly<InvalidOperationException>(
            () => ThemisModelStorage.ResolveRequiredRoot(null, null));
    }

    [TestMethod]
    public void ResolveRequiredRoot_WhenEnvironmentDirectoryIsRelative_ThrowsInvalidOperationException()
    {
        Assert.ThrowsExactly<InvalidOperationException>(
            () => ThemisModelStorage.ResolveRequiredRoot("models", null));
    }

    [TestMethod]
    public void ResolveRequiredRoot_WhenConfiguredDirectoryDiffers_ThrowsInvalidOperationException()
    {
        var environmentPath = Path.Combine(Path.GetTempPath(), "themis-models");
        var configuredPath = Path.Combine(Path.GetTempPath(), "other-models");

        Assert.ThrowsExactly<InvalidOperationException>(
            () => ThemisModelStorage.ResolveRequiredRoot(environmentPath, configuredPath));
    }

    [TestMethod]
    public void ResolveRequiredRoot_WhenConfiguredDirectoryMatches_ReturnsAbsolutePath()
    {
        var environmentPath = Path.Combine(Path.GetTempPath(), "themis-models");

        var result = ThemisModelStorage.ResolveRequiredRoot(environmentPath, environmentPath);

        Assert.AreEqual(Path.GetFullPath(environmentPath), result);
    }

    [TestMethod]
    public void ResolveCacheDirectory_WhenConfiguredOutsideRoot_ThrowsArgumentException()
    {
        var storagePath = Path.Combine(Path.GetTempPath(), "themis-models");
        var cachePath = Path.Combine(Path.GetTempPath(), "outside-cache");

        Assert.ThrowsExactly<ArgumentException>(
            () => ThemisModelStorage.ResolveCacheDirectory(storagePath, cachePath));
    }

    [TestMethod]
    public void ResolveCacheDirectory_WhenNotConfigured_UsesCacheUnderRoot()
    {
        var storagePath = Path.Combine(Path.GetTempPath(), "themis-models");

        var result = ThemisModelStorage.ResolveCacheDirectory(storagePath, null);

        Assert.AreEqual(
            Path.Combine(Path.GetFullPath(storagePath), ThemisModelStorage.CacheDirectoryName),
            result);
    }
}
