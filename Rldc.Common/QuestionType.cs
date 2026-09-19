using System.Text.Json.Serialization;
namespace Rldc.Common;
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum QuestionType { Choice, Score, Noul }
