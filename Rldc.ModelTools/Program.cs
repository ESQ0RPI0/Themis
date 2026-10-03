using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Rldc.Common;
using Rldc.Common.Requests;
using Rldc.Core.Packing;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Extensions;
using Rldc.Inference.Gguf;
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
        var isGguf = string.Equals(
            format,
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaGgufFormatKey,
            StringComparison.OrdinalIgnoreCase);

        if (!isGguf &&
            !string.Equals(
                format,
                Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey,
                StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Unsupported bundle format '{format}'.");

        var modelRoot = isGguf
            ? Environment.GetEnvironmentVariable("RLDC_LAYA_GGUF_MODEL_PATH") ??
              Path.Combine(
                  Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                  "Rldc",
                  "models",
                  "laya-gguf")
            : Environment.GetEnvironmentVariable("RLDC_MODEL_PATH");
        var source = options.Get("source") ??
                     (isGguf
                         ? Rldc.Inference.Gguf.LayaGgufModelPacker.DefaultRepository
                         : throw new ArgumentException("Missing required option '--source'."));
        var defaultRevision = isGguf
            ? LayaGgufModelPacker.DefaultRevision
            : "main";
        var request = new ModelPackRequest
        {
            Source = source,
            OutputDirectory = ModelArtifactPath.ResolveUnderRoot(
                options.Required("output"),
                modelRoot,
                isGguf ? LayaGgufModelPacker.ModelPathEnvironmentVariable : "RLDC_MODEL_PATH"),
            ModelRootDirectory = modelRoot,
            ModelFile = options.Get(
                "model-file",
                isGguf
                    ? LayaGgufModelPacker.DefaultModelFile
                    : "laya.onnx"),
            TokenizerFile = options.Get("tokenizer-file", "tokenizer.json"),
            ConfigFile = options.Get(
                "config-file",
                isGguf
                    ? LayaGgufModelPacker.DefaultConfigFile
                    : "laya_config.json"),
            ExternalDataFiles = options.GetMany("external-data-file").ToArray(),
            Revision = options.Get("revision", defaultRevision),
            SequenceLength = options.GetInt("sequence-length", 512),
            MaxOptions = options.GetInt("max-options", 32),
            AllowDownload = options.GetBool("allow-download", false)
        };
        var registrations = new ServiceCollection()
            .AddRldcOnnxModelPackers()
            .AddRldcLayaGgufModelPacker();
        if (request.AllowDownload)
            registrations.AddRldcHuggingFaceModelDownloader();
        using var services = registrations.BuildServiceProvider();
        await services.GetRequiredService<IModelPackerRegistry>()
            .Get(format)
            .PackAsync(request)
            .ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> ValidateAsync(string[] args)
    {
        var options = CommandLine.Parse(args);
        var format = options.Get(
            "format",
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey);

        var isGguf = string.Equals(
            format,
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaGgufFormatKey,
            StringComparison.OrdinalIgnoreCase);

        if (!isGguf &&
            !string.Equals(
                format,
                Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey,
                StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Unsupported bundle format '{format}'.");

        var modelRoot = isGguf
            ? Environment.GetEnvironmentVariable("RLDC_LAYA_GGUF_MODEL_PATH") ??
              Path.Combine(
                  Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                  "Rldc",
                  "models",
                  "laya-gguf")
            : Environment.GetEnvironmentVariable("RLDC_MODEL_PATH");

        var bundlePath = ModelArtifactPath.ResolveUnderRoot(
            options.Required("bundle"),
            modelRoot,
            isGguf ? LayaGgufModelPacker.ModelPathEnvironmentVariable : "RLDC_MODEL_PATH");

        if (isGguf)
        {
            using var ggufBundle = LayaGgufBundle.Load(bundlePath);
            Console.WriteLine(
                $"Validated Laya GGUF bundle '{ggufBundle.Manifest.ModelId}' and its declared artifacts.");
            return 0;
        }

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
          rldc-model-tools pack --output <directory>
            [--source <HF URL, owner/name, or local directory>]
            [--format laya-onnx|laya-gguf]
            [--allow-download true]
            [--model-file laya.onnx|laya-Q8_0.gguf] [--tokenizer-file tokenizer.json]
            [--external-data-file file] [--sequence-length 512] [--max-options 32]
          rldc-model-tools validate --bundle <directory> [--format laya-onnx|laya-gguf]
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

    public bool GetBool(string name, bool fallback)
    {
        var value = Get(name);
        if (value is null)
            return fallback;
        return bool.TryParse(value, out var parsed)
            ? parsed
            : throw new ArgumentException($"Option '--{name}' must be 'true' or 'false'.");
    }

    public IEnumerable<string> GetMany(string name) =>
        _values.TryGetValue(name, out var values) ? values : [];
}
