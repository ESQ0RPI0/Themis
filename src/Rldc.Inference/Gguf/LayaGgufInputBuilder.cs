using System.Text.Json;
using Rldc.Common;
using Rldc.Common.Requests;
using Rldc.Inference.Tokenizers;

namespace Rldc.Inference.Gguf;

internal static class LayaGgufInputBuilder
{
    public static IReadOnlyList<LayaGgufInputRow> CreateRows(
        DecisionRequest request,
        LayaGgufModelManifest manifest,
        LayaTokenizer tokenizer,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(tokenizer);

        return request.Questions.Select(item =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return CreateRow(
                request.CentralQuestion,
                request.State,
                item.Value,
                manifest,
                tokenizer);
        }).ToArray();
    }

    private static LayaGgufInputRow CreateRow(
        string centralQuestion,
        JsonElement state,
        QuestionDefinition question,
        LayaGgufModelManifest manifest,
        LayaTokenizer tokenizer)
    {
        var options = RenderOptions(question);
        var instructions = question.Instructions.Replace("[MASK]", " ", StringComparison.Ordinal);
        var prompt = $"{question.Type.ToString().ToLowerInvariant()} question: {centralQuestion}\n{instructions}";
        var headIds = tokenizer.EncodeToIds(prompt).ToArray();
        var optionIds = options.Select(option => new[] { tokenizer.MaskTokenId }
                .Concat(tokenizer.EncodeToIds($" {option.Replace("[MASK]", " ", StringComparison.Ordinal)}").Take(48))
                .ToArray())
            .ToArray();

        var optionBudget = manifest.HeadSequenceLength - optionIds.Sum(static option => option.Length);
        if (optionBudget < 16)
        {
            var perOptionLimit = Math.Max(4, (manifest.HeadSequenceLength - 16) / Math.Max(1, optionIds.Length));
            optionIds = optionIds.Select(option => option.Take(perOptionLimit).ToArray()).ToArray();
            optionBudget = manifest.HeadSequenceLength - optionIds.Sum(static option => option.Length);
        }

        var ids = new List<int>(manifest.SequenceLength) { tokenizer.ClsTokenId };
        ids.AddRange(headIds.Take(Math.Max(8, optionBudget)));
        ids.Add(tokenizer.SepTokenId);
        var markers = new List<int>(optionIds.Length);
        foreach (var option in optionIds)
        {
            markers.Add(ids.Count);
            ids.AddRange(option);
        }

        ids.Add(tokenizer.SepTokenId);
        var stateText = state.ValueKind is JsonValueKind.String
            ? state.GetString() ?? string.Empty
            : state.GetRawText();
        var stateTokens = tokenizer.EncodeToIds(stateText.Replace("[MASK]", " ", StringComparison.Ordinal));
        var room = Math.Max(0, manifest.SequenceLength - ids.Count - 1);
        ids.AddRange(stateTokens.Take(room));
        ids.Add(tokenizer.SepTokenId);
        if (ids.Count > manifest.SequenceLength)
            ids.RemoveRange(manifest.SequenceLength, ids.Count - manifest.SequenceLength);

        if (markers.Count != options.Count || markers.Any(marker => marker >= ids.Count))
            throw new InvalidDataException("Laya option markers do not fit in the model sequence.");
        return new LayaGgufInputRow(
            ids.ToArray(),
            markers.ToArray(),
            question.Type switch
            {
                QuestionType.Choice => 0,
                QuestionType.Score => 1,
                QuestionType.Noul => 2,
                _ => throw new InvalidDataException($"Unsupported Laya question type '{question.Type}'.")
            });
    }

    private static IReadOnlyList<string> RenderOptions(QuestionDefinition question)
    {
        return question.Type switch
        {
            QuestionType.Choice when question.Criteria.ValueKind is JsonValueKind.Object =>
                question.Criteria.EnumerateObject()
                    .Select(property => IsFalsy(property.Value)
                        ? property.Name
                        : $"{property.Name}: {RenderValue(property.Value)}")
                    .ToArray(),
            QuestionType.Choice when question.Criteria.ValueKind is JsonValueKind.Array =>
                question.Criteria.EnumerateArray()
                    .Select(RenderValue)
                    .ToArray(),
            QuestionType.Score when question.Criteria.ValueKind is JsonValueKind.Array =>
                question.Criteria.EnumerateArray()
                    .Select((value, index) => $"level {index}: {RenderValue(value)}")
                    .ToArray(),
            QuestionType.Noul =>
            [
                $"false: {GetNoulOption(question.Criteria, "false") ?? "no, the statement does not hold"}",
                $"true: {GetNoulOption(question.Criteria, "true") ?? "yes, the statement holds"}"
            ],
            _ => throw new InvalidDataException(
                $"Laya {question.Type} criteria must use the supported object or array format.")
        };
    }

    private static string? GetNoulOption(JsonElement criteria, string name)
    {
        if (criteria.ValueKind is not JsonValueKind.Object ||
            !criteria.TryGetProperty(name, out var value) ||
            IsFalsy(value))
            return null;
        return RenderValue(value);
    }

    private static bool IsFalsy(JsonElement value) =>
        value.ValueKind is JsonValueKind.Null or JsonValueKind.False ||
        (value.ValueKind is JsonValueKind.String && string.IsNullOrEmpty(value.GetString())) ||
        (value.ValueKind is JsonValueKind.Number && value.TryGetDouble(out var number) && number == 0);

    private static string RenderValue(JsonElement value) =>
        value.ValueKind is JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : value.GetRawText();
}

internal sealed record LayaGgufInputRow(
    IReadOnlyList<int> TokenIds,
    IReadOnlyList<int> MarkerPositions,
    int QuestionType);
