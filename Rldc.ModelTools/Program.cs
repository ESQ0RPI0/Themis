using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Rldc.Common;
using Rldc.Common.Requests;
using Rldc.Core.Packing;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Extensions;
using Rldc.Inference.Providers;
using System.Text.Json;

return await ModelTools.RunAsync(args);

internal static class ModelTools
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 2;
        }

        return args[0].ToLowerInvariant() switch
        {
            "pack" => await PackAsync(args[1..]).ConfigureAwait(false),
            "validate" => await ValidateAsync(args[1..]).ConfigureAwait(false),
            _ => UnknownCommand()
        };
    }

    private static async Task<int> PackAsync(string[] args)
    {
        var options = CommandLine.Parse(args);
        var format = options.Get(
            "format",
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey);
        var request = new ModelPackRequest
        {
            Source = options.Required("source"),
            OutputDirectory = ModelArtifactPath.ResolveUnderRoot(
                options.Required("output"),
                Environment.GetEnvironmentVariable("RLDC_MODEL_PATH")),
            ModelRootDirectory = Environment.GetEnvironmentVariable("RLDC_MODEL_PATH"),
            ModelFile = options.Get("model-file", "laya.onnx"),
            TokenizerFile = options.Get("tokenizer-file", "tokenizer.json"),
            ConfigFile = options.Get("config-file", "laya_config.json"),
            ExternalDataFiles = options.GetMany("external-data-file").ToArray(),
            Revision = options.Get("revision", "main"),
            SequenceLength = options.GetInt("sequence-length", 512),
            MaxOptions = options.GetInt("max-options", 32)
        };
        var services = new ServiceCollection().AddRldcOnnxModelPackers().BuildServiceProvider();
        await services.GetRequiredService<IModelPackerRegistry>()
            .Get(format)
            .PackAsync(request)
            .ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> ValidateAsync(string[] args)
    {
        var options = CommandLine.Parse(args);
        var bundlePath = ModelArtifactPath.ResolveUnderRoot(
            options.Required("bundle"),
            Environment.GetEnvironmentVariable("RLDC_MODEL_PATH"));
        using var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { text = "Rldc ONNX validation fixture" }),
            "What typed decision does this state represent?",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which option is correct?",
                    JsonSerializer.SerializeToElement(new { first = "first", second = "second" })),
                ["score"] = new(
                    QuestionType.Score,
                    "How strong is the evidence?",
                    JsonSerializer.SerializeToElement(new[] { "weak", "strong" })),
                ["noul"] = new(QuestionType.Noul, "Does the statement hold?", default)
            });

        var response = await provider.InferAsync(request, bundle.Manifest.ModelId).ConfigureAwait(false);
        if (response.Answers.Count != 3)
            throw new InvalidDataException("Validation fixture did not produce all three typed answers.");
        Console.WriteLine($"Validated ONNX bundle '{bundle.Manifest.ModelId}' and ran three typed decisions.");
        return 0;
    }

    private static int UnknownCommand()
    {
        PrintUsage();
        return 2;
    }

    private static void PrintUsage() =>
        Console.WriteLine("""
        Usage:
          rldc-model-tools pack --source <HF URL or owner/name> --output <directory>
            [--format laya-onnx]
            [--model-file laya.onnx] [--tokenizer-file tokenizer.json]
            [--external-data-file file] [--sequence-length 512] [--max-options 32]
          rldc-model-tools validate --bundle <directory>
        """);

}

internal sealed class CommandLine
{
    private readonly Dictionary<string, List<string>> _values = new(StringComparer.OrdinalIgnoreCase);

    public static CommandLine Parse(string[] args)
    {
        var command = new CommandLine();
        for (var index = 0; index < args.Length; index++)
        {
            if (!args[index].StartsWith("--", StringComparison.Ordinal) || index + 1 >= args.Length)
                throw new ArgumentException($"Expected an option followed by a value near '{args[index]}'.");
            var key = args[index][2..];
            command._values.TryAdd(key, []);
            command._values[key].Add(args[++index]);
        }
        return command;
    }

    public string Required(string name) =>
        Get(name) ?? throw new ArgumentException($"Missing required option '--{name}'.");

    public string? Get(string name) =>
        _values.TryGetValue(name, out var values) && values.Count > 0 ? values[^1] : null;

    public string Get(string name, string fallback) =>
        _values.TryGetValue(name, out var values) && values.Count > 0 ? values[^1] : fallback;

    public int GetInt(string name, int fallback) =>
        int.TryParse(Get(name), out var value) ? value : fallback;

    public IEnumerable<string> GetMany(string name) =>
        _values.TryGetValue(name, out var values) ? values : [];
}
