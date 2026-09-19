using System.Text.Json.Serialization;
namespace Rldc.Common;

[JsonConverter(typeof(JsonStringEnumConverter))]
/// <summary>Identifies the supported decision answer shapes.</summary>
public enum QuestionType
{
    Choice,
    Score,
    Noul
}
