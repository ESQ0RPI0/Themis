using System.Text.Json.Nodes;
using Themis.Common;

namespace Themis.Inference.Remote.Jev.Mappers;

/// <summary>Pairs a Jev wire question with the labels needed to validate its mapped answer.</summary>
/// <param name="RequestQuestion">The Jev question sent to the service.</param>
/// <param name="Type">The expected Themis answer type.</param>
/// <param name="Labels">The consumer-facing answer labels.</param>
/// <param name="ScoreDescriptions">The ordered descriptions expected in a score response.</param>
internal sealed record JevPreparedQuestion(
    JsonObject RequestQuestion,
    QuestionType Type,
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> ScoreDescriptions);
