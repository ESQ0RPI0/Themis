using Microsoft.Extensions.DependencyInjection;
using Themis.Core.Interfaces;
using Themis.Common.Exceptions;

namespace Themis.Inference.Artifacts;

internal static class ModelDownloaderResolution
{
    public static IModelDownloader Resolve(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var registrationProbe = services.GetService<IServiceProviderIsService>();
        var isRegistered = registrationProbe?.IsService(typeof(IModelDownloader));
        try
        {
            return services.GetRequiredService<IModelDownloader>();
        }
        catch (InvalidOperationException exception) when (isRegistered is false)
        {
            throw new ThemisConfigurationException(
                "A model download was requested, but no IModelDownloader is registered. " +
                "Register a downloader with AddThemisHuggingFaceModelDownloader(), or provide the model files locally.",
                exception);
        }
    }

    public static void EnsureDownloadsAllowed(bool allowDownloads)
    {
        if (!allowDownloads)
        {
            throw new ThemisConfigurationException(
                "Model downloads are disabled. Provide the model locally, or enable model downloads and register " +
                "an IModelDownloader before requesting a remote model.");
        }
    }
}
