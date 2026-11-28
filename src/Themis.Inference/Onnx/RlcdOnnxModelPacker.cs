using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Themis.Common.Exceptions;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;

namespace Themis.Inference.Onnx;

/// <summary>Packs local or Hugging Face ONNX artifacts using the RLCD tensor contract.</summary>
internal sealed class RlcdOnnxModelPacker(
    IServiceProvider services,
    ILogger<RlcdOnnxModelPacker>? logger = null,
    IOptionsMonitor<RlcdOnnxPackerOptions>? packerOptions = null,
    IOptionsMonitor<RlcdOnnxContractOptions>? contractOptions = null) : IModelPacker
{
    /// <summary>The default explicit format key for RLCD ONNX bundles.</summary>
    internal const string DefaultFormatKey = "rlcd-onnx";
    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));
    private readonly ILogger<RlcdOnnxModelPacker> _logger = logger ?? NullLogger<RlcdOnnxModelPacker>.Instance;
    private readonly RlcdOnnxPackerOptions _options = packerOptions?.CurrentValue ?? new();
    private readonly RlcdOnnxContractOptions _contractOptions = contractOptions?.CurrentValue ?? new();

    /// <inheritdoc />
    public string FormatKey => DefaultFormatKey;

    /// <inheritdoc />
    public async Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var settings = RlcdOnnxPackSettingsResolver.Resolve(request, _options, _contractOptions);
        RlcdOnnxPackSettingsResolver.ValidateRequest(
            settings.Source,
            request.OutputDirectory,
            settings.ModelFile,
            settings.TokenizerFile,
            settings.SequenceLength,
            settings.MaxOptions);
        var isLocalSource = Directory.Exists(settings.Source);
        IModelDownloader? downloader = null;
        if (!isLocalSource)
        {
            ModelDownloaderResolution.EnsureDownloadsAllowed(request.AllowDownload);
            downloader = ModelDownloaderResolution.Resolve(_services);
        }

        if (_logger.IsEnabled(LogLevel.Information))
            _logger.LogInformation(
                "Packing ONNX model {ModelFile} from {Source} at revision {Revision}",
                settings.ModelFile,
                settings.Source,
                settings.Revision);
        var output = ModelArtifactPath.ResolveUnderRoot(
            request.OutputDirectory,
            request.ModelRootDirectory ?? Environment.GetEnvironmentVariable("THEMIS_MODEL_PATH"));
        var localRoot = isLocalSource ? Path.GetFullPath(settings.Source) : null;
        var reference = isLocalSource
            ? null
            : HuggingFaceModelReferenceParser.Parse(settings.Source, settings.Revision);
        Directory.CreateDirectory(output);

        IReadOnlyCollection<string> repositoryFiles;
        if (localRoot is { } sourceRoot)
        {
            repositoryFiles = Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(sourceRoot, path).Replace('\\', '/'))
                .Order(StringComparer.Ordinal)
                .ToArray();
        }
        else
        {
            var remoteReference = reference
                ?? throw new InvalidOperationException("The remote ONNX source reference was not initialized.");
            var remoteDownloader = downloader
                ?? throw new InvalidOperationException("The Hugging Face model downloader was not initialized.");
            repositoryFiles = await remoteDownloader.ListFilesAsync(remoteReference, cancellationToken)
                .ConfigureAwait(false);
        }

        if (isLocalSource && repositoryFiles.Count == 0)
            throw new InvalidDataException($"Local ONNX model directory '{localRoot}' contains no files.");

        var modelFile = settings.ModelFile;
        var tokenizerFile = settings.TokenizerFile;
        var manifestTemplateFile = string.IsNullOrWhiteSpace(settings.ManifestTemplateFile)
            ? null
            : ModelArtifactFileSelection.NormalizeRepositoryPath(settings.ManifestTemplateFile);
        if (localRoot is not null)
        {
            modelFile = RlcdOnnxPackSettingsResolver.ResolveLocalArtifact(
                modelFile,
                repositoryFiles,
                "ONNX model",
                ".onnx",
                preferredFileName: "model.onnx",
                allowUniqueExtensionFallback: true);
            tokenizerFile = RlcdOnnxPackSettingsResolver.ResolveLocalArtifact(
                tokenizerFile,
                repositoryFiles,
                "tokenizer",
                ".json",
                preferredFileName: "tokenizer.json",
                allowUniqueExtensionFallback: false);
            if (manifestTemplateFile is not null && !repositoryFiles.Contains(manifestTemplateFile, StringComparer.Ordinal))
                throw new InvalidDataException(
                    $"Local ONNX model directory '{localRoot}' is missing manifest template '{manifestTemplateFile}'.");
        }

        var sourceModelPath = InferenceArtifactPathValidator.ResolveFile(
            output,
            $".{Guid.NewGuid():N}.source-model",
            "ONNX staging",
            requireExistingFile: false);
        try
        {
            if (localRoot is { } modelSourceRoot)
            {
                File.Copy(
                    RlcdOnnxPackSettingsResolver.ResolveLocalFile(modelSourceRoot, modelFile),
                    sourceModelPath,
                    overwrite: true);
            }
            else
            {
                var remoteReference = reference
                    ?? throw new InvalidOperationException("The remote ONNX source reference was not initialized.");
                var remoteDownloader = downloader
                    ?? throw new InvalidOperationException("The Hugging Face model downloader was not initialized.");
                await remoteDownloader.DownloadFileAsync(
                    remoteReference,
                    modelFile,
                    sourceModelPath,
                    cancellationToken).ConfigureAwait(false);
            }

            var graphExternalFiles = OnnxExternalDataPathRewriter.GetExternalDataSourcePaths(
                sourceModelPath,
                modelFile);
            var externalFiles = graphExternalFiles.Count > 0
                ? graphExternalFiles
                : RlcdOnnxPackSettingsResolver.SelectExternalDataFiles(
                    modelFile,
                    settings.ExternalDataFiles,
                    repositoryFiles);

            var requiredFiles = new[] { modelFile, tokenizerFile }
                .Concat(externalFiles)
                .Concat(manifestTemplateFile is null
                    ? Array.Empty<string>()
                    : new[] { manifestTemplateFile })
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            foreach (var file in requiredFiles)
            {
                if (!repositoryFiles.Contains(file, StringComparer.Ordinal))
                    throw new InvalidDataException(
                        localRoot is { } localSourceRoot
                            ? $"Local ONNX model directory '{localSourceRoot}' is missing required file '{file}'."
                            : $"Hugging Face repository '{reference?.RepositoryId}' is missing required file '{file}'.");
            }

            var optionalFiles = ModelLicenseNoticeFiles.Select(repositoryFiles)
                .Concat(repositoryFiles.Contains(settings.ConfigFile, StringComparer.Ordinal)
                    ? [settings.ConfigFile]
                    : [])
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var flatPathMap = ModelArtifactFileSelection.CreateFlatPathMap(
                requiredFiles.Concat(optionalFiles),
                settings.IncludeFileNames,
                settings.IncludeExtensions,
                settings.ExcludeFileNames,
                settings.ExcludeExtensions);
            var missingRequiredFile = requiredFiles
                .FirstOrDefault(file => !flatPathMap.ContainsKey(
                    ModelArtifactFileSelection.NormalizeRepositoryPath(file)));
            if (missingRequiredFile is not null)
            {
                throw new ThemisConfigurationException(
                    $"The configured model file filter excludes required artifact '{missingRequiredFile}'.");
            }
            if (flatPathMap.Values.Any(static path => path.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("A model artifact cannot use the reserved flat-bundle name 'manifest.json'.");

            var modelSourcePath = ModelArtifactFileSelection.NormalizeRepositoryPath(modelFile);
            var modelTarget = flatPathMap[modelSourcePath];
            var tokenizerTarget = flatPathMap[ModelArtifactFileSelection.NormalizeRepositoryPath(tokenizerFile)];
            var stagedModelPath = InferenceArtifactPathValidator.ResolveFile(
                output,
                modelTarget,
                "ONNX staged model",
                requireExistingFile: false);
            File.Move(sourceModelPath, stagedModelPath, overwrite: true);

            var copiedFiles = new List<string> { modelTarget };
            foreach (var (sourcePath, targetName) in flatPathMap)
            {
                if (sourcePath.Equals(modelSourcePath, StringComparison.Ordinal))
                    continue;

                var targetPath = InferenceArtifactPathValidator.ResolveFile(
                    output,
                    targetName,
                    "ONNX staged artifact",
                    requireExistingFile: false);
                if (localRoot is { } artifactSourceRoot)
                {
                    var sourcePathOnDisk = RlcdOnnxPackSettingsResolver.ResolveLocalFile(artifactSourceRoot, sourcePath);
                    if (!RlcdOnnxPackSettingsResolver.PathEquals(sourcePathOnDisk, targetPath))
                        File.Copy(sourcePathOnDisk, targetPath, overwrite: true);
                }
                else
                {
                    var remoteReference = reference
                        ?? throw new InvalidOperationException("The remote ONNX source reference was not initialized.");
                    var remoteDownloader = downloader
                        ?? throw new InvalidOperationException("The Hugging Face model downloader was not initialized.");
                    await remoteDownloader.DownloadFileAsync(
                        remoteReference,
                        sourcePath,
                        targetPath,
                        cancellationToken).ConfigureAwait(false);
                }

                copiedFiles.Add(targetName);
            }

            OnnxExternalDataPathRewriter.RewriteLocations(
                stagedModelPath,
                modelSourcePath,
                flatPathMap);

            var manifestTemplatePath = manifestTemplateFile is null
                ? null
                : InferenceArtifactPathValidator.ResolveFile(
                    output,
                    flatPathMap[manifestTemplateFile],
                    "ONNX manifest template",
                    requireExistingFile: true);
            var manifest = await RlcdOnnxBundleManifestBuilder.BuildAndWriteAsync(
                output,
                stagedModelPath,
                modelTarget,
                tokenizerTarget,
                modelFile,
                tokenizerFile,
                copiedFiles,
                settings,
                reference,
                manifestTemplatePath,
                manifestTemplateFile,
                cancellationToken).ConfigureAwait(false);
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Packed ONNX model bundle {ModelId} with {ArtifactCount} artifacts at {OutputDirectory}",
                    manifest.ModelId,
                    manifest.Files.Count,
                    output);
        }
        finally
        {
            if (File.Exists(sourceModelPath))
                File.Delete(sourceModelPath);
        }
    }

}
