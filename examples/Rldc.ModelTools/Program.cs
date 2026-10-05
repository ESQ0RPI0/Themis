using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Rldc.Common;
using Rldc.Common.Interfaces;
using Rldc.Common.Requests;
using Rldc.Core.Packing;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Extensions;
using Rldc.Inference.Gguf;
using Rldc.Inference.Providers;

using var cancellationSource = new CancellationTokenSource();
ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellationSource.Cancel();
};
Console.CancelKeyPress += cancelHandler;
try
{
    return await ModelTools.RunAsync(args, cancellationSource.Token).ConfigureAwait(false);
}
finally
{
    Console.CancelKeyPress -= cancelHandler;
}

/// <summary>Dispatches user-facing model preparation, validation, and smoke-test commands.</summary>
internal static class ModelTools
{
    /// <summary>Runs one ModelTools command and returns its process exit code.</summary>
    /// <param name="args">Command and options passed to the application.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Zero for success, one for failure, or a nonzero status for skipped/cancelled work.</returns>
    internal static async Task<int> RunAsync(string[] args, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        try
        {
            if (args.Length == 0)
                return await QuickTestRunner.RunInteractiveAsync(cancellationToken).ConfigureAwait(false);

            if (args[0] is "--help" or "-h" or "help")
            {
                PrintUsage();
                return 0;
            }

            return args[0].ToLowerInvariant() switch
            {
                "pack" => await PackAsync(args[1..], cancellationToken).ConfigureAwait(false),
                "validate" => await ValidateAsync(args[1..], cancellationToken).ConfigureAwait(false),
                "quick-test" or "smoke" => args.Length == 1
                    ? await QuickTestRunner.RunInteractiveAsync(cancellationToken).ConfigureAwait(false)
                    : await QuickTestRunner.RunAsync(args[1..], cancellationToken).ConfigureAwait(false),
                _ => UnknownCommand()
            };
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Operation cancelled.");
            return 130;
        }
        catch (Exception exception) when (exception is
            ArgumentException or
            FormatException or
            InvalidDataException or
            InvalidOperationException or
            IOException or
            HttpRequestException or
            NotSupportedException or
            Microsoft.ML.OnnxRuntime.OnnxRuntimeException)
        {
            Console.Error.WriteLine($"Error: {exception.Message}");
            return 1;
        }
    }

    private static async Task<int> PackAsync(string[] args, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = CommandLine.Parse(args);
        options.ValidateAllowedOptions(
            "source",
            "output",
            "format",
            "model-file",
            "tokenizer-file",
            "config-file",
            "external-data-file",
            "revision",
            "sequence-length",
            "max-options",
            "allow-download");
        var (format, isGguf) = ResolveFormat(options.Get(
            "format",
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey));
        var modelRoot = ResolveModelRoot(isGguf);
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
            .PackAsync(request, cancellationToken)
            .ConfigureAwait(false);
        Console.WriteLine($"Packed {format} bundle '{request.OutputDirectory}'.");
        return 0;
    }

    private static async Task<int> ValidateAsync(string[] args, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = CommandLine.Parse(args);
        options.ValidateAllowedOptions("format", "bundle");
        var (format, isGguf) = ResolveFormat(options.Get(
            "format",
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey));
        var modelRoot = ResolveModelRoot(isGguf);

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

        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());

        var jsonWrapper = new JsonWrapper();
        var request = new DecisionRequest(
            JsonElementFactory.Create(jsonWrapper, new { text = "Rldc ONNX validation fixture" }),
            "What typed decision does this state represent?",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which option is correct?",
                    JsonElementFactory.Create(jsonWrapper, new { first = "first", second = "second" })),
                ["score"] = new(
                    QuestionType.Score,
                    "How strong is the evidence?",
                    JsonElementFactory.Create(jsonWrapper, new[] { "weak", "strong" })),
                ["noul"] = new(QuestionType.Noul, "Does the statement hold?", default)
            });

        var response = await provider.InferAsync(request, bundle.Manifest.ModelId, cancellationToken)
            .ConfigureAwait(false);
        if (response.Answers.Count != 3)
            throw new InvalidDataException("Validation fixture did not produce all three typed answers.");
        Console.WriteLine($"Validated ONNX bundle '{bundle.Manifest.ModelId}' and ran three typed decisions.");
        return 0;
    }

    private static (string Format, bool IsGguf) ResolveFormat(string format)
    {
        var isGguf = string.Equals(
            format,
            Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaGgufFormatKey,
            StringComparison.OrdinalIgnoreCase);
        if (!isGguf &&
            !string.Equals(
                format,
                Rldc.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Unsupported bundle format '{format}'.");
        }

        return (format, isGguf);
    }

    private static string? ResolveModelRoot(bool isGguf) =>
        isGguf
            ? Environment.GetEnvironmentVariable(LayaGgufModelPacker.ModelPathEnvironmentVariable) ??
              Path.Combine(
                  Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                  "Rldc",
                  "models",
                  "laya-gguf")
            : Environment.GetEnvironmentVariable("RLDC_MODEL_PATH");

    private static int UnknownCommand()
    {
        PrintUsage();
        return 2;
    }

    private static void PrintUsage() =>
        Console.WriteLine("""
        Rldc ModelTools
          Run without arguments for a guided quick test.

        Commands:
          quick-test [--bundle <directory>] [--scenario decision,engine,maf|all]
                     [--device cpu|gpu|both] [--chat-model <name>]
                     [--ollama-endpoint <URL>]
          pack --output <directory> [--source <URL, owner/name, or local directory>]
               [--format laya-onnx|laya-gguf] [--allow-download true]
               [--model-file <file>] [--tokenizer-file <file>] [--config-file <file>]
               [--revision <revision>]
               [--external-data-file <file>] [--sequence-length 512] [--max-options 32]
          validate --bundle <directory> [--format laya-onnx|laya-gguf]

        Set RLDC_MODEL_PATH to an absolute model-data directory before packing,
        validating, or running ONNX quick tests. GPU quick tests require the
        Windows-targeted ModelTools framework and a registered Windows ML GPU.
        """);

}

/// <summary>Parses and validates name/value command-line options.</summary>
internal sealed class CommandLine
{
    private readonly Dictionary<string, List<string>> _values = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Parses alternating option names and values.</summary>
    /// <param name="args">Option arguments without the command name.</param>
    /// <returns>The parsed option collection.</returns>
    internal static CommandLine Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var command = new CommandLine();
        for (var index = 0; index < args.Length; index++)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(args[index]);
            if (!args[index].StartsWith("--", StringComparison.Ordinal) || index + 1 >= args.Length)
                throw new ArgumentException($"Expected an option followed by a value near '{args[index]}'.");
            var key = args[index][2..];
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            ArgumentException.ThrowIfNullOrWhiteSpace(args[index + 1]);
            command._values.TryAdd(key, []);
            command._values[key].Add(args[++index]);
        }
        return command;
    }

    /// <summary>Gets a required option value.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <returns>The supplied option value.</returns>
    internal string Required(string name) =>
        Get(name) ?? throw new ArgumentException($"Missing required option '--{name}'.");

    /// <summary>Gets an optional option value.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <returns>The last supplied value, or <see langword="null"/> when absent.</returns>
    internal string? Get(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return _values.TryGetValue(name, out var values) && values.Count > 0 ? values[^1] : null;
    }

    /// <summary>Gets an optional option value or its default.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <param name="fallback">Value returned when the option is absent.</param>
    /// <returns>The last supplied value, or <paramref name="fallback"/> when absent.</returns>
    internal string Get(string name, string fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return Get(name) ?? fallback;
    }

    /// <summary>Gets an optional integer option value.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <param name="fallback">Value returned when the option is absent.</param>
    /// <returns>The parsed value, or <paramref name="fallback"/> when absent.</returns>
    internal int GetInt(string name, int fallback)
    {
        var rawValue = Get(name);
        if (rawValue is null)
            return fallback;
        return int.TryParse(rawValue, out var value)
            ? value
            : throw new ArgumentException($"Option '--{name}' must be an integer.");
    }

    /// <summary>Gets an optional Boolean option value.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <param name="fallback">Value returned when the option is absent.</param>
    /// <returns>The parsed value, or <paramref name="fallback"/> when absent.</returns>
    internal bool GetBool(string name, bool fallback)
    {
        var value = Get(name);
        if (value is null)
            return fallback;
        return bool.TryParse(value, out var parsed)
            ? parsed
            : throw new ArgumentException($"Option '--{name}' must be 'true' or 'false'.");
    }

    /// <summary>Gets every value supplied for a repeatable option.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <returns>All supplied values in their original order.</returns>
    internal IEnumerable<string> GetMany(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return _values.TryGetValue(name, out var values) ? values : [];
    }

    /// <summary>Rejects options not listed for the selected command.</summary>
    /// <param name="names">Allowed option names without leading dashes.</param>
    internal void ValidateAllowedOptions(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        foreach (var name in names)
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var allowed = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = _values.Keys.FirstOrDefault(key => !allowed.Contains(key));
        if (unknown is not null)
            throw new ArgumentException($"Unknown option '--{unknown}'.");
    }
}
