using System.IO;
using System.Threading.Tasks;

namespace Themis.Tests;

[TestClass]
public sealed class ModelToolsTests
{
    [TestMethod]
    public async Task RunAsync_WhenQuickTestHelpIsRequested_PrintsAvailableOptions()
    {
        var originalOutput = Console.Out;
        using var output = new StringWriter();

        try
        {
            Console.SetOut(output);

            var exitCode = await ModelTools.RunAsync(["quick-test", "--help"]);

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output.ToString(), "--scenario");
            StringAssert.Contains(output.ToString(), "--device");
        }
        finally
        {
            Console.SetOut(originalOutput);
        }
    }

    [TestMethod]
    public async Task RunAsync_WhenUnknownQuickTestOptionIsPassed_ReturnsActionableError()
    {
        var originalError = Console.Error;
        using var error = new StringWriter();

        try
        {
            Console.SetError(error);

            var exitCode = await ModelTools.RunAsync(["quick-test", "--unknown", "value"]);

            Assert.AreEqual(1, exitCode);
            StringAssert.Contains(error.ToString(), "Unknown option '--unknown'.");
        }
        finally
        {
            Console.SetError(originalError);
        }
    }

    [TestMethod]
    [DataRow("rlcd-onnx", "rlcd-onnx", false)]
    [DataRow("rlcd-gguf", "rlcd-gguf", true)]
    public void ResolveFormat_WhenCanonicalFormatIsProvided_ReturnsCanonicalRegistryKey(
        string inputFormat,
        string expectedFormat,
        bool expectedIsGguf)
    {
        var result = ModelTools.ResolveFormat(inputFormat);

        Assert.AreEqual(expectedFormat, result.Format);
        Assert.AreEqual(expectedIsGguf, result.IsGguf);
    }

    [TestMethod]
    [DataRow("laya-onnx")]
    [DataRow("laya-gguf")]
    public void ResolveFormat_WhenLegacyFormatIsProvided_ThrowsArgumentException(string format)
    {
        Assert.ThrowsExactly<ArgumentException>(() => ModelTools.ResolveFormat(format));
    }
}
