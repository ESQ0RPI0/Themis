using Themis.Common.Exceptions;
using Themis.Inference.Artifacts;
using Themis.Verdict.Tool;

namespace Themis.Tests.Tools;

[TestClass]
public sealed class DiagnoseBundleCommandTests
{
    private const string BundlePath = "missing-bundle";
    private const string ModelId = "bundle-model";

    [TestMethod]
    public async Task ExecuteAsync_WhenBundleIsMissing_ProvidesRecoveryGuidanceAndInnerException()
    {
        var original = new DirectoryNotFoundException("ONNX model bundle directory was not found.");
        var command = new DiagnoseBundleCommand(
            _ => throw original,
            (_, _, _) => Task.CompletedTask);

        var exception = await Assert.ThrowsExactlyAsync<ThemisConfigurationException>(
            () => command.ExecuteAsync(["--bundle", BundlePath], CancellationToken.None));

        Assert.AreSame(original, exception.InnerException);
        StringAssert.Contains(exception.Message, "restore or download");
        StringAssert.Contains(exception.Message, "--bundle");
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenArtifactIsMissing_ProvidesManifestArtifactGuidance()
    {
        var original = new InvalidDataException("ONNX model file 'model.onnx' is missing.");
        var command = new DiagnoseBundleCommand(
            _ => throw original,
            (_, _, _) => Task.CompletedTask);

        var exception = await Assert.ThrowsExactlyAsync<ThemisConfigurationException>(
            () => command.ExecuteAsync(["--bundle", BundlePath], CancellationToken.None));

        Assert.AreSame(original, exception.InnerException);
        StringAssert.Contains(exception.Message, "manifest-listed artifacts");
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenExplicitModelDoesNotMatch_ProvidesModelSelectionGuidance()
    {
        var command = new DiagnoseBundleCommand(
            _ => CreateBundle(),
            (_, _, _) => Task.CompletedTask);

        var exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(
            () => command.ExecuteAsync(
                ["--bundle", BundlePath, "--model", "other-model"],
                CancellationToken.None));

        StringAssert.Contains(exception.Message, $"--model '{ModelId}'");
        StringAssert.Contains(exception.Message, "Remove --model");
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenRequiredExecutionProviderIsUnavailable_AddsGuidanceAndRetainsFailure()
    {
        var providerFailure = new ThemisException(
            "No ONNX Runtime device matches the required execution provider 'TestExecutionProvider'.");
        var original = new InvalidDataException("ONNX model bundle could not be loaded.", providerFailure);
        var command = new DiagnoseBundleCommand(
            _ => CreateBundle(),
            (_, _, _) => Task.FromException(original));

        var exception = await Assert.ThrowsExactlyAsync<ThemisConfigurationException>(
            () => command.ExecuteAsync(["--bundle", BundlePath], CancellationToken.None));

        Assert.AreSame(original, exception.InnerException);
        StringAssert.Contains(exception.Message, "matching native runtime");
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenSmokeCheckIsCancelled_PropagatesOperationCanceledExceptionUnchanged()
    {
        var original = new OperationCanceledException("Provider operation cancelled.");
        var command = new DiagnoseBundleCommand(
            _ => CreateBundle(),
            (_, _, _) => Task.FromException(original));

        var exception = await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => command.ExecuteAsync(["--bundle", BundlePath], CancellationToken.None));

        Assert.AreSame(original, exception);
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenSmokeCheckHasOtherFailure_PreservesProviderException()
    {
        var original = new ThemisException("The model graph uses an unsupported operation.");
        var command = new DiagnoseBundleCommand(
            _ => CreateBundle(),
            (_, _, _) => Task.FromException(original));

        var exception = await Assert.ThrowsExactlyAsync<ThemisException>(
            () => command.ExecuteAsync(["--bundle", BundlePath], CancellationToken.None));

        Assert.AreSame(original, exception);
    }

    [TestMethod]
    public async Task RunAsync_WhenDiagnoseProviderFailureIsContextualized_ReturnsOne()
    {
        var providerFailure = new ThemisException(
            "The required execution provider is unavailable.");
        var command = new DiagnoseBundleCommand(
            _ => CreateBundle(),
            (_, _, _) => Task.FromException(providerFailure));
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost([command], output, error);

        var exitCode = await host.RunAsync(
            ["diagnose", "bundle", "--bundle", BundlePath],
            CancellationToken.None);

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(error.ToString(), "matching native runtime");
    }

    [TestMethod]
    public async Task RunAsync_WhenDiagnoseIsCancelled_Returns130()
    {
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();
        var command = new DiagnoseBundleCommand(
            _ => CreateBundle(),
            (_, _, _) => Task.CompletedTask);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost([command], output, error);

        var exitCode = await host.RunAsync(
            ["diagnose", "bundle", "--bundle", BundlePath],
            cancellationSource.Token);

        Assert.AreEqual(130, exitCode);
    }

    private static InferenceArtifactBundle CreateBundle() =>
        new(
            Path.GetFullPath(BundlePath),
            new InferenceArtifactManifest
            {
                SchemaVersion = 1,
                ModelId = ModelId,
                Architecture = "test",
                ContractType = "typed-heads",
                OnnxModelFile = "model.onnx",
                Files = []
            });
}
