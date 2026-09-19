using System.Text.Json.Serialization;
namespace Rldc.Common;

/// <summary>Represents EmailState data exchanged by the library.</summary>
/// <param name="CleanedText">Gets the CleanedText value.</param>
/// <param name="Subject">Gets the Subject value.</param>
/// <param name="Sender">Gets the Sender value.</param>
/// <param name="Recipients">Gets the Recipients value.</param>
/// <param name="QuotedTextRemoved">Gets the QuotedTextRemoved value.</param>
public sealed record EmailState(
    [property: JsonPropertyName("cleanedText")] string CleanedText,
    [property: JsonPropertyName("subject")] string? Subject,
    [property: JsonPropertyName("sender")] string? Sender,
    [property: JsonPropertyName("recipients")] IReadOnlyList<string> Recipients,
    [property: JsonPropertyName("quotedTextRemoved")] bool QuotedTextRemoved
);
