using System.Text.Json.Serialization;

namespace Themis.Tests.Fixtures;

public sealed record EmailState(
    [property: JsonPropertyName("cleanedText")] string CleanedText,
    [property: JsonPropertyName("subject")] string? Subject,
    [property: JsonPropertyName("sender")] string? Sender,
    [property: JsonPropertyName("recipients")] IReadOnlyList<string> Recipients,
    [property: JsonPropertyName("quotedTextRemoved")] bool QuotedTextRemoved);
