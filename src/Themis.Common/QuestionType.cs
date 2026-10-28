using System.Text.Json.Serialization;
namespace Themis.Common;

/// <summary>Identifies the supported decision answer shapes.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum QuestionType
{
    /// <summary>A selection among named choices.</summary>
    Choice,

    /// <summary>A score over an ordered legend.</summary>
    Score,

    /// <summary>A binary yes/no decision.</summary>
    Noul
}
