using System.Text.Json;
using System.Text.Json.Serialization;
using Themis.Common.Interfaces;

namespace Themis.Common;

/// <summary>Defines one typed question and its optional answer criteria.</summary>
public sealed record QuestionDefinition
{
    /// <summary>Creates a question definition.</summary>
    /// <param name="type">Question answer type.</param>
    /// <param name="instructions">Instructions presented to the inference provider.</param>
    /// <param name="criteria">Optional criteria used to select an answer.</param>
    public QuestionDefinition(QuestionType type, string instructions, JsonElement criteria = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instructions);
        Type = type;
        Instructions = instructions;
        Criteria = criteria;
    }

    /// <summary>Creates a question definition by serializing an application-owned criteria object.</summary>
    /// <typeparam name="TCriteria">Criteria object type.</typeparam>
    /// <param name="type">Question answer type.</param>
    /// <param name="instructions">Instructions presented to the inference provider.</param>
    /// <param name="criteria">Criteria serialized using the selected JSON settings.</param>
    /// <param name="jsonWrapper">Optional serializer for application-specific JSON settings.</param>
    /// <param name="jsonSerializerDefaults">Defaults used when no custom JSON wrapper is supplied.</param>
    /// <returns>A question definition with JSON criteria.</returns>
    public static QuestionDefinition FromCriteria<TCriteria>(
        QuestionType type,
        string instructions,
        TCriteria criteria,
        IJsonWrapper? jsonWrapper = null,
        JsonSerializerDefaults jsonSerializerDefaults = JsonSerializerDefaults.Web)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var json = jsonWrapper ?? JsonWrapper.ForDefaults(jsonSerializerDefaults);
        using var document = JsonDocument.Parse(json.Serialize(criteria));
        return new(type, instructions, document.RootElement.Clone());
    }

    /// <summary>Gets the answer type.</summary>
    [JsonPropertyName("type")]
    public QuestionType Type { get; init; }

    /// <summary>Gets the provider instructions.</summary>
    [JsonPropertyName("instructions")]
    public string Instructions { get; init; }

    /// <summary>Gets the optional answer criteria.</summary>
    [JsonPropertyName("criteria")]
    public JsonElement Criteria { get; init; }

    /// <summary>Validates values that may have been replaced after construction.</summary>
    /// <exception cref="ArgumentException">The instructions or question type is invalid.</exception>
    public void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Instructions, nameof(Instructions));
        if (Type is not (QuestionType.Choice or QuestionType.Score or QuestionType.Noul))
            throw new ArgumentException($"Question type '{Type}' is not supported.", nameof(Type));
    }
}
