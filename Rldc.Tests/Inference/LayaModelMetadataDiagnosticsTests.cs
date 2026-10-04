using Microsoft.ML.OnnxRuntime;
using Rldc.TestSupport;

namespace Rldc.Tests.Inference;

[TestClass]
[TestCategory("ModelIntegration")]
public sealed class LayaModelMetadataDiagnosticsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task InspectDownloadedLayaModels_WhenMetadataIsRead_PrintsTensorShapes()
    {
        try
        {
            var modelPaths = new[]
            {
                Path.Combine(
                    await LayaIntegrationModelBundles.EnsureBundleAsync(LayaIntegrationModelVariant.Default),
                    "laya.onnx"),
                Path.Combine(
                    await LayaIntegrationModelBundles.EnsureBundleAsync(LayaIntegrationModelVariant.Int8),
                    "int8",
                    "laya_int8.onnx")
            };

            foreach (var modelPath in modelPaths)
            {
                using var session = new InferenceSession(modelPath);
                foreach (var input in session.InputMetadata)
                {
                    TestContext.WriteLine(
                        $"{Path.GetFileName(modelPath)} input {input.Key}: type={input.Value.ElementType}, shape=[{string.Join(",", input.Value.Dimensions)}]");
                }

                foreach (var output in session.OutputMetadata)
                {
                    TestContext.WriteLine(
                        $"{Path.GetFileName(modelPath)} output {output.Key}: type={output.Value.ElementType}, shape=[{string.Join(",", output.Value.Dimensions)}]");
                }
            }
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"ONNX model metadata integration failed: {exception.Message}");
            throw;
        }
    }
}
