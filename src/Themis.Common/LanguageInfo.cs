using System.Text.Json.Serialization;
namespace Themis.Common;

/// <summary>Represents LanguageInfo data exchanged by the library.</summary>
/// <param name="Language">Gets the Language value.</param>
/// <param name="Script">Gets the Script value.</param>
/// <param name="Confidence">Gets the Confidence value.</param>
public sealed record LanguageInfo(
    [property: JsonPropertyName("language")] string Language,
    [property: JsonPropertyName("script")] string Script,
    [property: JsonPropertyName("confidence")] double Confidence
);
