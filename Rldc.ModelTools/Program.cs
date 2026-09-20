using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Rldc.Common;
using Rldc.Inference;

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
        var source = options.Required("source");
        var output = Path.GetFullPath(options.Required("output"));
        var modelFile = options.Get("model-file", "laya.onnx");
        var tokenizerFile = options.Get("tokenizer-file", "tokenizer.json");
        var revision = options.Get("revision", "main");
        var sequenceLength = options.GetInt("sequence-length", 512);
        var maxOptions = options.GetInt("max-options", 32);
        if (sequenceLength <= 0 || maxOptions < 2)
            throw new ArgumentException("Sequence length must be positive and max options must be at least two.");

        var reference = HuggingFaceReference.Parse(source, revision);
        Directory.CreateDirectory(output);
        using var client = new HttpClient { BaseAddress = new Uri("https://huggingface.co/") };
        var token = Environment.GetEnvironmentVariable("HF_TOKEN");
        if (!string.IsNullOrWhiteSpace(token))
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);

        var modelTarget = await DownloadAsync(client, reference, modelFile, output).ConfigureAwait(false);
        var tokenizerTarget = await DownloadAsync(client, reference, tokenizerFile, output).ConfigureAwait(false);
        var repositoryFiles = await ListFilesAsync(client, reference).ConfigureAwait(false);
        var externalFiles = options.GetMany("external-data-file").ToArray();
        if (externalFiles.Length == 0)
        {
            externalFiles = repositoryFiles
                .Where(static file => file.EndsWith(".onnx.data", StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }

        var copiedFiles = new List<string> { modelTarget, tokenizerTarget };
        foreach (var externalFile in externalFiles.Distinct(StringComparer.Ordinal))
        {
            copiedFiles.Add(await DownloadAsync(client, reference, externalFile, output).ConfigureAwait(false));
        }

        var configFile = options.Get("config-file", "laya_config.json");
        if (repositoryFiles.Contains(configFile, StringComparer.Ordinal))
            copiedFiles.Add(await DownloadAsync(client, reference, configFile, output).ConfigureAwait(false));

        using var session = new InferenceSession(Path.Combine(output, modelTarget));
        var requiredInputs = new[] { "input_ids", "attention_mask", "marker_pos", "marker_mask", "qtype" };
        var missingInputs = requiredInputs
            .Where(input => !session.InputMetadata.ContainsKey(input))
            .ToArray();
        if (missingInputs.Length > 0)
            throw new InvalidDataException($"ONNX graph is missing Laya inputs: {string.Join(", ", missingInputs)}.");
        if (session.OutputMetadata.Count == 0)
            throw new InvalidDataException("ONNX graph does not declare outputs.");

        var outputNames = session.OutputMetadata.Keys.ToArray();
        var temperatures = await ReadCalibrationAsync(output, copiedFiles).ConfigureAwait(false);
        var manifest = new
        {
            schemaVersion = 1,
            modelId = reference.RepositoryId.Split('/').Last(),
            architecture = "laya-onnx-import",
            runtime = "onnx",
            contractType = "laya-v1",
            weightsFile = modelTarget,
            tokenizerFile = tokenizerTarget,
            tokenizerFormat = "huggingface-tokenizer-json",
            onnxModelFile = modelTarget,
            layaModelContract = new
            {
                tokenIdsInput = "input_ids",
                attentionMaskInput = "attention_mask",
                markerPositionsInput = "marker_pos",
                markerMaskInput = "marker_mask",
                questionTypeInput = "qtype",
                decisionLogitsOutput = outputNames[0],
                actionLogitsOutput = outputNames.Length > 1 ? outputNames[1] : outputNames[0],
                sequenceLength,
                maxOptions,
                temperature = temperatures?.Temperature,
                temperatureByOptions = temperatures?.TemperatureByOptions
            },
            inputShape = new[] { 1, sequenceLength },
            outputShapes = new Dictionary<string, int[]>
            {
                ["decision"] = [1, maxOptions],
                ["action"] = [1, 2]
            },
            files = copiedFiles
                .Distinct(StringComparer.Ordinal)
                .Select(path => new
                {
                    path,
                    sha256 = ComputeHash(Path.Combine(output, path)),
                    byteLength = new FileInfo(Path.Combine(output, path)).Length
                })
                .ToArray(),
            source = new
            {
                repositoryId = reference.RepositoryId,
                revision = reference.Revision,
                modelFile,
                tokenizerFile
            }
        };

        await File.WriteAllTextAsync(
            Path.Combine(output, "manifest.json"),
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine)
            .ConfigureAwait(false);
        Console.WriteLine($"Created Rldc ONNX bundle at {output}");
        return 0;
    }

    private static async Task<int> ValidateAsync(string[] args)
    {
        var options = CommandLine.Parse(args);
        var bundlePath = Path.GetFullPath(options.Required("bundle"));
        using var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        using var provider = new OnnxDecisionInferenceProvider(bundle);
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { text = "Rldc ONNX validation fixture" }),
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

    private static async Task<string[]> ListFilesAsync(HttpClient client, HuggingFaceReference reference)
    {
        var path = $"api/models/{reference.RepositoryId}/tree/{Uri.EscapeDataString(reference.Revision)}?recursive=true&limit=1000";
        using var response = await client.GetAsync(path).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return document.RootElement.EnumerateArray()
            .Where(static item => item.TryGetProperty("type", out var type) &&
                                  type.GetString() == "file")
            .Select(item => item.GetProperty("path").GetString()!)
            .ToArray();
    }

    private static async Task<string> DownloadAsync(
        HttpClient client,
        HuggingFaceReference reference,
        string relativePath,
        string output)
    {
        if (string.IsNullOrWhiteSpace(relativePath) ||
            Path.IsPathRooted(relativePath) ||
            relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
                .Any(static segment => segment is "." or ".."))
            throw new InvalidDataException($"Unsafe model path '{relativePath}'.");

        var uri = $"{reference.RepositoryId}/resolve/{Uri.EscapeDataString(reference.Revision)}/{string.Join("/", relativePath.Split('/').Select(Uri.EscapeDataString))}";
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidDataException($"Hugging Face access was denied for '{reference.RepositoryId}'.");
        response.EnsureSuccessStatusCode();

        var target = Path.GetFileName(relativePath);
        var targetPath = Path.Combine(output, target);
        await using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        await using var file = File.Create(targetPath);
        await input.CopyToAsync(file).ConfigureAwait(false);
        return target;
    }

    private static async Task<Calibration?> ReadCalibrationAsync(string output, IReadOnlyList<string> files)
    {
        var configFile = files.FirstOrDefault(static file => file.Equals("laya_config.json", StringComparison.OrdinalIgnoreCase));
        if (configFile is null)
            return null;
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(output, configFile)).ConfigureAwait(false));
        var root = document.RootElement;
        var temperature = root.TryGetProperty("temperature", out var values) && values.ValueKind == JsonValueKind.Array
            ? values.EnumerateArray().Select(value => value.GetDouble()).ToArray()
            : null;
        var byOptions = root.TryGetProperty("temperature_by_options", out var grouped) &&
                        grouped.ValueKind == JsonValueKind.Object
            ? grouped.EnumerateObject().ToDictionary(item => item.Name, item => item.Value.GetDouble(), StringComparer.Ordinal)
            : null;
        return new Calibration(temperature, byOptions);
    }

    private static string ComputeHash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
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
            [--model-file laya.onnx] [--tokenizer-file tokenizer.json]
            [--external-data-file file] [--sequence-length 512] [--max-options 32]
          rldc-model-tools validate --bundle <directory>
        """);

    private sealed record Calibration(
        IReadOnlyList<double>? Temperature,
        IReadOnlyDictionary<string, double>? TemperatureByOptions);
}

internal sealed record HuggingFaceReference(string RepositoryId, string Revision)
{
    public static HuggingFaceReference Parse(string source, string defaultRevision)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri))
        {
            if (!string.Equals(uri.Host, "huggingface.co", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The model URL must point to huggingface.co.", nameof(source));
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 2)
                throw new ArgumentException("The Hugging Face URL must contain owner and repository.", nameof(source));
            var revision = segments.Length >= 4 &&
                           (segments[2] is "tree" or "resolve")
                ? segments[3]
                : defaultRevision;
            return new($"{segments[0]}/{segments[1]}", revision);
        }

        var parts = source.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
            throw new ArgumentException("The source must be a Hugging Face URL or owner/name.", nameof(source));
        return new(source, defaultRevision);
    }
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
