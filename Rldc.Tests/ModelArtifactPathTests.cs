using Rldc.Inference.Artifacts;

namespace Rldc.Tests;

[TestClass]
public sealed class ModelArtifactPathTests
{
    [TestMethod]
    public void ResolveUnderRoot_WhenModelRootIsMissing_ThrowsInvalidOperationException()
    {
        Assert.ThrowsExactly<InvalidOperationException>(
            () => ModelArtifactPath.ResolveUnderRoot("bundle", null));
    }

    [TestMethod]
    public void ResolveUnderRoot_WhenRequestedPathEscapesRoot_ThrowsArgumentException()
    {
        var modelRoot = Path.Combine(Path.GetTempPath(), "rldc-models");
        var outsidePath = Path.Combine(Path.GetTempPath(), "outside-model");

        Assert.ThrowsExactly<ArgumentException>(
            () => ModelArtifactPath.ResolveUnderRoot(outsidePath, modelRoot));
    }

    [TestMethod]
    public void ResolveUnderRoot_WhenRelativePathIsContained_ReturnsAbsolutePath()
    {
        var modelRoot = Path.Combine(Path.GetTempPath(), "rldc-models");
        var relativePath = Path.Combine("bundles", "production");

        var result = ModelArtifactPath.ResolveUnderRoot(relativePath, modelRoot);

        Assert.AreEqual(Path.GetFullPath(Path.Combine(modelRoot, relativePath)), result);
    }
}
