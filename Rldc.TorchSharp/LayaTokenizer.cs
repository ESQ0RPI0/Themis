using System.Text.Json;
using Microsoft.ML.Tokenizers;

namespace Rldc.TorchSharp;

internal sealed class LayaTokenizer
{
    private readonly BpeTokenizer _tokenizer;

    private LayaTokenizer(
        BpeTokenizer tokenizer,
        int clsTokenId,
        int sepTokenId,
        int maskTokenId,
        int padTokenId)
    {
        _tokenizer = tokenizer;
        ClsTokenId = clsTokenId;
        SepTokenId = sepTokenId;
        MaskTokenId = maskTokenId;
        PadTokenId = padTokenId;
    }

    public int ClsTokenId { get; }

    public int SepTokenId { get; }

    public int MaskTokenId { get; }

    public int PadTokenId { get; }

    public IReadOnlyList<int> EncodeToIds(string text) =>
        _tokenizer.EncodeToIds(text, false, false);

    public static LayaTokenizer Load(string tokenizerPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(tokenizerPath));
        var root = document.RootElement;
        var vocabulary = root.GetProperty("model").GetProperty("vocab");

        var addedTokens = root.TryGetProperty("added_tokens", out var added)
            ? added.EnumerateArray()
                .Where(item => item.TryGetProperty("content", out var content) &&
                               item.TryGetProperty("id", out var id) &&
                               content.GetString() is not null &&
                               id.TryGetInt32(out _))
                .ToDictionary(item => item.GetProperty("content").GetString()!, item => item.GetProperty("id").GetInt32(), StringComparer.Ordinal)
            : new Dictionary<string, int>(StringComparer.Ordinal);

        int FindTokenId(string token) =>
            vocabulary.TryGetProperty(token, out var value) && value.TryGetInt32(out var id)
                ? id
                : addedTokens.TryGetValue(token, out id)
                    ? id
                    : throw new InvalidDataException($"Laya tokenizer is missing required token '{token}'.");

        return new LayaTokenizer(
            BpeTokenizerLoader.Load(tokenizerPath),
            FindTokenId("[CLS]"),
            FindTokenId("[SEP]"),
            FindTokenId("[MASK]"),
            FindTokenId("[PAD]"));
    }
}
