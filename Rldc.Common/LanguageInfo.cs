using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record LanguageInfo([property: JsonPropertyName("language")] string Language, [property: JsonPropertyName("script")] string Script, [property: JsonPropertyName("confidence")] double Confidence);
