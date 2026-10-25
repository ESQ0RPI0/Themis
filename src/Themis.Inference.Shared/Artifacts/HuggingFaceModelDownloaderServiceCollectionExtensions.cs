using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core.Interfaces;

namespace Themis.Inference.Artifacts;

/// <summary>Registers the built-in Hugging Face model downloader.</summary>
public static class HuggingFaceModelDownloaderServiceCollectionExtensions
{
    /// <summary>Adds the downloader used by opted-in model acquisition and packing operations.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisHuggingFaceModelDownloader(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddHttpClient<HuggingFaceModelDownloader>(client =>
            client.BaseAddress = new Uri("https://huggingface.co/"));
        services.TryAddTransient<IModelDownloader>(provider =>
            provider.GetRequiredService<HuggingFaceModelDownloader>());
        return services;
    }
}
