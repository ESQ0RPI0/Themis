using System.Text.Json;
using System.Text.Json.Serialization;
using Themis.Common.Answers;

namespace Themis.Common;

/// <summary>Provides the common base type for typed decision answers.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ChoiceAnswer), "choice")]
[JsonDerivedType(typeof(ScoreAnswer), "score")]
[JsonDerivedType(typeof(NoulAnswer), "noul")]
public abstract record DecisionAnswer
{
    private JsonElement? _extras;

    /// <summary>Gets optional provider-specific metadata for this answer.</summary>
    [JsonPropertyName("extras")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Extras
    {
        get => _extras;
        init
        {
            if (value is { ValueKind: JsonValueKind.Undefined })
                throw new ArgumentException("Answer extras must be a defined JSON value.", nameof(Extras));

            _extras = value;
        }
    }
}
