using System.Text.Json.Nodes;
using Themis.Common;

namespace Themis.Inference.Remote.SystemOne.Mappers;

/// <summary>Pairs a System One wire question with the labels needed to validate its mapped answer.</summary>
/// <param name="RequestQuestion">The System One question sent to the service.</param>
/// <param name="Type">The expected Themis answer type.</param>
/// <param name="Labels">The consumer-facing answer labels.</param>
/// <param name="ScoreDescriptions">The ordered descriptions expected in a score response.</param>
internal sealed record SystemOnePreparedQuestion(
    JsonObject RequestQuestion,
    QuestionType Type,
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> ScoreDescriptions);
