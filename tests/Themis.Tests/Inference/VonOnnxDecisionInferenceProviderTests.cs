using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Tests.Inference.Providers.Examples;

namespace Themis.Tests.Inference;

[TestClass]
[TestCategory("ModelIntegration")]
[DoNotParallelize]
public sealed class VonOnnxDecisionInferenceProviderTests
{
    private const string RepositoryId = "DanKau/von-1.2-onnx";
    private const string RepositoryRevision = "70e45a4a6c274305f6c5c4a5baab8fa729711617";
    private const string ExistingCandidateDirectoryName = "DanKau-von-1.2-onnx-70e45a4a-model";
    private const string CachedBundleDirectoryName = "DanKau-von-1.2-onnx-70e45a4a";
    private const string ModelId = "von-1.2.0";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task InferAsync_WhenVonUsesOptionMarkerContract_ReturnsTypedChoice()
    {
        var bundleDirectory = await ResolveBundleDirectoryAsync(CancellationToken.None);
        using var services = new ServiceCollection()
            .AddThemis(options => options.ModelBundleDirectory = bundleDirectory)
            .AddThemisOnnxDecisionContractFactory<VonOnnxDecisionContractFactoryExample>()
            .BuildServiceProvider();
        var provider = services.GetRequiredService<IDecisionInferenceProvider>();
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { message = "I want to cancel my order 88213." }),
            "A customer message must be routed to one of the following order workflows.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(
                    QuestionType.Choice,
                    "Which workflow does the customer request?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["cancel_order"] = "Cancel an existing order",
                        ["order_status"] = "Check the status or location of an order",
                        ["other"] = "Anything else"
                    }))
            });

        var response = await provider.InferAsync(request, ModelId, CancellationToken.None);

        var answer = response.Answers["route"] as ChoiceAnswer;
        Assert.IsNotNull(answer);
        Assert.HasCount(3, answer.Probabilities);
        Assert.AreEqual("cancel_order", answer.Choice);
        Assert.IsGreaterThan(0.9, answer.Confidence);
        Assert.AreEqual(1d, answer.Probabilities.Values.Sum(), 0.001);
        TestContext.WriteLine($"choice={answer.Choice}; confidence={answer.Confidence:F4}");
    }

    private static async Task<string> ResolveBundleDirectoryAsync(CancellationToken cancellationToken)
    {
        var modelRoot = ResolveModelRoot();
        var existingCandidate = Path.Combine(modelRoot, "candidate-screening", ExistingCandidateDirectoryName);
        if (HasRequiredFiles(existingCandidate))
        {
            WriteTestManifest(existingCandidate);
            return existingCandidate;
        }

        var bundleDirectory = Path.Combine(modelRoot, "candidate-screening", CachedBundleDirectoryName);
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
            ["von_config.json"] = "von_config.json",
            ["tokenizer.json"] = "tokenizer.json",
            ["onnx/model.onnx"] = "model.onnx"
        };
        foreach (var (repositoryPath, localPath) in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destinationPath = Path.Combine(bundleDirectory, localPath);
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
            "von-option-marker",
            "von-option-marker-v1",
            "model.onnx",
            "tokenizer.json",
            "von_config.json");

    private static bool HasRequiredFiles(string directory) =>
        File.Exists(Path.Combine(directory, "von_config.json")) &&
        File.Exists(Path.Combine(directory, "tokenizer.json")) &&
        File.Exists(Path.Combine(directory, "model.onnx"));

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
