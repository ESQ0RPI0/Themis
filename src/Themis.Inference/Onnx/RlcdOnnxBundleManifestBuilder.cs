using Microsoft.ML.OnnxRuntime;
using System.Security.Cryptography;
using System.Text.Json;
using Themis.Core;
using Themis.Inference.Artifacts;

namespace Themis.Inference.Onnx;

/// <summary>Validates an RLCD ONNX graph and writes its artifact-bound bundle manifest.</summary>
internal static class RlcdOnnxBundleManifestBuilder
{
    private static readonly JsonSerializerOptions ManifestSerializerOptions = new()
    {
        WriteIndented = true
    };

    /// <summary>Builds and atomically writes a manifest for a staged ONNX bundle.</summary>
    /// <param name="outputDirectory">The bundle output directory.</param>
    /// <param name="modelPath">The staged ONNX model path.</param>
    /// <param name="modelTarget">The bundle-relative ONNX model file name.</param>
    /// <param name="tokenizerTarget">The bundle-relative tokenizer file name.</param>
    /// <param name="modelFile">The source-relative model file path.</param>
    /// <param name="tokenizerFile">The source-relative tokenizer file path.</param>
    /// <param name="copiedFiles">The bundle-relative artifact files.</param>
    /// <param name="settings">Resolved request and configuration values.</param>
    /// <param name="reference">The optional remote model reference.</param>
    /// <param name="manifestTemplatePath">The staged optional template path.</param>
    /// <param name="manifestTemplateSourcePath">The source-relative template path for diagnostics.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The generated artifact manifest.</returns>
    internal static async Task<InferenceArtifactManifest> BuildAndWriteAsync(
        string outputDirectory,
        string modelPath,
        string modelTarget,
        string tokenizerTarget,
        string modelFile,
        string tokenizerFile,
        IReadOnlyList<string> copiedFiles,
        RlcdOnnxPackSettings settings,
        ModelArtifactReference? reference,
        string? manifestTemplatePath,
        string? manifestTemplateSourcePath,
        CancellationToken cancellationToken)
    {
        var manifestTemplate = manifestTemplatePath is null
            ? null
            : await ReadManifestTemplateAsync(
                manifestTemplatePath,
                manifestTemplateSourcePath
                    ?? throw new InvalidOperationException("The manifest template source path was not initialized."),
                cancellationToken).ConfigureAwait(false);
        RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, settings.SequenceLength);
        using var session = new InferenceSession(modelPath);
        var calibration = await ReadCalibrationAsync(
            outputDirectory,
            copiedFiles,
            settings.ConfigFile,
            cancellationToken).ConfigureAwait(false);
        var (contract, actionOutputWidth) = RlcdOnnxModelContractResolver.Resolve(
            session,
            settings,
            manifestTemplate,
            calibration?.Temperature,
            calibration?.TemperatureByOptions);
        var manifest = new InferenceArtifactManifest
        {
            SchemaVersion = 1,
            ModelId = manifestTemplate?.ModelId
                      ?? reference?.RepositoryId.Split('/').Last()
                      ?? Path.GetFileName(outputDirectory),
            Architecture = manifestTemplate?.Architecture ?? "rlcd-onnx-import",
            Runtime = "onnx",
            ContractType = "rlcd-v1",
            RlcdContractType = "rlcd-v1",
            WeightsFile = modelTarget,
            TokenizerFile = tokenizerTarget,
            TokenizerFormat = "huggingface-tokenizer-json",
            OnnxModelFile = modelTarget,
            RlcdModelContract = contract,
            InputShape = [1, settings.SequenceLength],
            OutputShapes = new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal)
            {
                ["decision"] = [1, contract.MaxOptions],
                ["action"] = [1, actionOutputWidth]
            },
            Files = copiedFiles.Distinct(StringComparer.Ordinal).Select(path => new InferenceArtifactFile
            {
                Path = path,
                Sha256 = ComputeHash(Path.Combine(outputDirectory, path)),
                ByteLength = new FileInfo(Path.Combine(outputDirectory, path)).Length
            }).ToArray(),
            Source = new InferenceArtifactSource
            {
                RepositoryId = reference?.RepositoryId ?? "local",
                Revision = reference?.Revision ?? "local",
                ModelFile = modelFile,
                TokenizerFile = tokenizerFile
            }
        };

        await WriteManifestAtomicallyAsync(outputDirectory, manifest, cancellationToken).ConfigureAwait(false);
        return manifest;
    }

    /// <summary>Resolves the selected calibration file, preserving the legacy Laya fallback.</summary>
    /// <param name="files">The bundle-relative copied file names.</param>
    /// <param name="requestedConfigFile">The optional requested config path.</param>
    /// <returns>The matching config file name, or <see langword="null"/> when none exists.</returns>
    internal static string? ResolveConfigFileName(
        IReadOnlyCollection<string> files,
        string? requestedConfigFile)
    {
        ArgumentNullException.ThrowIfNull(files);
        var requestedName = string.IsNullOrWhiteSpace(requestedConfigFile)
            ? null
            : Path.GetFileName(requestedConfigFile);
        return (requestedName is null
                   ? null
                   : files.FirstOrDefault(file =>
                       file.Equals(requestedName, StringComparison.OrdinalIgnoreCase)))
               ?? files.FirstOrDefault(static file =>
                   file.Equals("laya_config.json", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<Calibration?> ReadCalibrationAsync(
        string outputDirectory,
        IReadOnlyList<string> files,
        string? requestedConfigFile,
        CancellationToken cancellationToken)
    {
        var configFile = ResolveConfigFileName(files, requestedConfigFile);
        if (configFile is null)
            return null;
        using var document = JsonDocument.Parse(
            await File.ReadAllTextAsync(
                Path.Combine(outputDirectory, configFile),
                cancellationToken).ConfigureAwait(false));
        var root = document.RootElement;
        var temperature = root.TryGetProperty("temperature", out var values) &&
                          values.ValueKind == JsonValueKind.Array
            ? values.EnumerateArray().Select(value => value.GetDouble()).ToArray()
            : null;
        var byOptions = root.TryGetProperty("temperature_by_options", out var grouped) &&
                        grouped.ValueKind == JsonValueKind.Object
            ? grouped.EnumerateObject().ToDictionary(
                item => item.Name,
                item => item.Value.GetDouble(),
                StringComparer.Ordinal)
            : null;
        return new Calibration(temperature, byOptions);
    }

    private static async Task<RlcdOnnxManifestTemplate> ReadManifestTemplateAsync(
        string templatePath,
        string sourcePath,
        CancellationToken cancellationToken)
    {
        try
        {
            var json = await File.ReadAllTextAsync(templatePath, cancellationToken).ConfigureAwait(false);
            return RlcdOnnxManifestTemplate.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                $"RLCD ONNX manifest template '{sourcePath}' is invalid JSON.",
                exception);
        }
    }

    private static async Task WriteManifestAtomicallyAsync(
        string outputDirectory,
        InferenceArtifactManifest manifest,
        CancellationToken cancellationToken)
    {
        var manifestPath = Path.Combine(outputDirectory, "manifest.json");
        var stagingPath = Path.Combine(outputDirectory, $".{Guid.NewGuid():N}.manifest");
        try
        {
            await File.WriteAllTextAsync(
                stagingPath,
                JsonSerializer.Serialize(manifest, ManifestSerializerOptions) + Environment.NewLine,
                cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(stagingPath, manifestPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(stagingPath))
                File.Delete(stagingPath);
        }
    }

    private static string ComputeHash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private sealed record Calibration(
        IReadOnlyList<double>? Temperature,
        IReadOnlyDictionary<string, double>? TemperatureByOptions);
}
