using System.Text.Json.Serialization;
namespace Rldc.Common;

/// <summary>Represents ChatMessage data exchanged by the library.</summary>
/// <param name="Role">Gets the Role value.</param>
/// <param name="Content">Gets the Content value.</param>
public sealed record ChatMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content
);
