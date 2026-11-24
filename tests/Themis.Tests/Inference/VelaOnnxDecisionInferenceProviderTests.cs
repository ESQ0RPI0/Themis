using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Core;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Core.Interfaces;
using Themis.Tests.Inference.Providers.Examples;

namespace Themis.Tests.Inference;

[TestClass]
[TestCategory("ModelIntegration")]
[DoNotParallelize]
public sealed class VelaOnnxDecisionInferenceProviderTests
{
    private const string RepositoryId = "andreped/vela3.1-onnx";
    private const string RepositoryRevision = "e72f6de845198d882d6e30a2c0b58c761e043e7c";
    private const string ExistingCandidateDirectoryName = "andreped-vela3.1-onnx-e72f6de8-model_quantized";
    private const string CachedBundleDirectoryName = "andreped-vela3.1-onnx-e72f6de8-pico-150m";
    private const string ModelId = "vela3.1-pico-150m";

    [TestMethod]
    public async Task InferAsync_WhenVelaChoiceMatchesPublishedParity_ReturnsChoiceAnswer()
    {
        var bundleDirectory = await ResolveBundleDirectoryAsync(CancellationToken.None);
        using var services = CreateProviderServices(bundleDirectory);
        var provider = services.GetRequiredService<IDecisionInferenceProvider>();
        var instructions = "What should the AndreOS assistant do for this request?";
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement("Visitor said: \"open research\""),
            instructions,
            new Dictionary<string, QuestionDefinition>
            {
                ["action"] = new(
                    QuestionType.Choice,
                    instructions,
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["open"] = "Open or show an app window by name, e.g. \"open research\", \"show his resume\"",
                        ["close"] = "Close the window",
                        ["browse"] = "Visit an external website or search the web",
                        ["chat"] = "Answer a question or write a reply, e.g. \"summarise it\"",
                        ["none"] = "Just filler, e.g. \"ok\", \"thanks\""
                    }))
            });

        var response = await provider.InferAsync(request, ModelId, CancellationToken.None);

        var answer = response.Answers["action"] as ChoiceAnswer;
        Assert.IsNotNull(answer);
        Assert.AreEqual("open", answer.Choice);
        Assert.IsGreaterThan(0.8, answer.Confidence);
    }

    [TestMethod]
    public async Task InferAsync_WhenVelaNoulUsesNoAndYesOptions_ReturnsTrueProbability()
    {
        var bundleDirectory = await ResolveBundleDirectoryAsync(CancellationToken.None);
        using var services = CreateProviderServices(bundleDirectory);
        var provider = services.GetRequiredService<IDecisionInferenceProvider>();
        var instructions = "Is the visitor polite?";
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement("Besøkende sa: «åpne CV-en hans»"),
            instructions,
            new Dictionary<string, QuestionDefinition>
            {
                ["polite"] = new(QuestionType.Noul, instructions)
            });

        var response = await provider.InferAsync(request, ModelId, CancellationToken.None);

        var answer = response.Answers["polite"] as NoulAnswer;
        Assert.IsNotNull(answer);
        Assert.AreEqual(0.4589410538, answer.Noul, 0.12);
    }

    private static ServiceProvider CreateProviderServices(string bundleDirectory) =>
        new ServiceCollection()
            .AddThemis(options => options.ModelBundleDirectory = bundleDirectory)
            .AddThemisOnnxDecisionContractFactory<VelaRender31OnnxDecisionContractFactoryExample>()
            .BuildServiceProvider();

    private static async Task<string> ResolveBundleDirectoryAsync(CancellationToken cancellationToken)
    {
        var modelRoot = ResolveModelRoot();
        var existingCandidate = Path.Combine(
            modelRoot,
            "candidate-screening",
            ExistingCandidateDirectoryName);
        if (HasRequiredFiles(existingCandidate))
        {
            WriteTestManifest(existingCandidate);
            return existingCandidate;
        }

        var bundleDirectory = Path.Combine(
            modelRoot,
            "candidate-screening",
            CachedBundleDirectoryName);
        Directory.CreateDirectory(bundleDirectory);
        using var httpClient = new HttpClient
        {
            BaseAddress = new Uri("https://huggingface.co/")
        };
        var downloader = new HuggingFaceModelDownloader(httpClient);
        var reference = new ModelArtifactReference
        {
            RepositoryId = RepositoryId,
            Revision = RepositoryRevision
        };
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["pico-150m/config.json"] = "config.json",
            ["pico-150m/tokenizer.json"] = "tokenizer.json",
            ["pico-150m/onnx/model_quantized.onnx"] = "model_quantized.onnx"
        };
        foreach (var (repositoryPath, localName) in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destinationPath = Path.Combine(bundleDirectory, localName);
            if (!File.Exists(destinationPath))
            {
                await downloader.DownloadFileAsync(
                    reference,
                    repositoryPath,
                    destinationPath,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        WriteTestManifest(bundleDirectory);
        return bundleDirectory;
    }

    private static void WriteTestManifest(string bundleDirectory) =>
        OnnxContractTestBundleManifestWriter.Write(
            bundleDirectory,
            ModelId,
            "vela-render31",
            "vela-render31-v1",
            "model_quantized.onnx",
            "tokenizer.json",
            "config.json");

    private static bool HasRequiredFiles(string directory) =>
        File.Exists(Path.Combine(directory, "config.json")) &&
        File.Exists(Path.Combine(directory, "tokenizer.json")) &&
        File.Exists(Path.Combine(directory, "model_quantized.onnx"));

    private static string ResolveModelRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable("THEMIS_MODEL_PATH");
        return string.IsNullOrWhiteSpace(configuredRoot)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Themis",
                "test-models")
            : Path.GetFullPath(configuredRoot);
    }
}
