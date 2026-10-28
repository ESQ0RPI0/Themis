using Themis.Inference.Artifacts;

namespace Themis.Tests;

[TestClass]
public sealed class ModelLicenseNoticeFilesTests
{
    [TestMethod]
    public void Select_WhenRepositoryHasRootLegalFiles_ReturnsRecognizedFilesOnly()
    {
        IReadOnlyCollection<string> repositoryFiles =
        [
            "LICENSE",
            "LICENSE-MODEL",
            "NOTICE.md",
            "COPYING.txt",
            "COPYRIGHT.txt",
            "LICENCE",
            "weights/LICENSE",
            "LICENSEE",
            "README.md"
        ];

        var result = ModelLicenseNoticeFiles.Select(repositoryFiles);

        CollectionAssert.AreEqual(
            new[]
            {
                "LICENSE",
                "LICENSE-MODEL",
                "NOTICE.md",
                "COPYING.txt",
                "COPYRIGHT.txt",
                "LICENCE"
            },
            result.ToArray());
    }
}
