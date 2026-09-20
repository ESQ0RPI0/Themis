namespace Rldc.TorchSharp;

/// <summary>Configures Hugging Face Hub model acquisition.</summary>
public sealed class HuggingFaceModelSourceOptions
{
    /// <summary>Gets or sets the local cache directory.</summary>
    public string CacheDirectory { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rldc", "models");

    /// <summary>Gets or sets the optional Hugging Face access token.</summary>
    public string? AccessToken { get; set; }

    /// <summary>Gets or sets whether an access token may be read from HF_TOKEN.</summary>
    public bool ReadTokenFromEnvironment { get; set; } = true;

    /// <summary>Gets or sets the Hub hostname.</summary>
    public Uri HubBaseUri { get; set; } = new("https://huggingface.co/");
}
