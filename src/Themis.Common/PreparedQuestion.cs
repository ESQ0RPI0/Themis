using Themis.Common.Requests;

namespace Themis.Common;

/// <summary>Stores a question type and its allowed answer labels for a response contract.</summary>
/// <param name="Type">The answer type.</param>
/// <param name="Labels">The allowed labels in request order.</param>
internal sealed record PreparedQuestion(QuestionType Type, IReadOnlyList<string> Labels);
