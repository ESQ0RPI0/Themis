using System.Text.Json;
using Microsoft.ML.Tokenizers;

namespace Themis.Inference.Tokenizers;

/// <summary>Owns the BPE tokenizer and special-token IDs used by Themis RLCD inference.</summary>
internal sealed class ThemisRlcdTokenizer
{
    private readonly BpeTokenizer _tokenizer;

    private ThemisRlcdTokenizer(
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

    /// <summary>Gets the ID of the RLCD classification token.</summary>
    public int ClsTokenId { get; }

    /// <summary>Gets the ID of the RLCD separator token.</summary>
    public int SepTokenId { get; }

    /// <summary>Gets the ID of the RLCD mask token.</summary>
    public int MaskTokenId { get; }

    /// <summary>Gets the ID of the RLCD padding token.</summary>
    public int PadTokenId { get; }

    /// <summary>Encodes text without automatically adding special tokens.</summary>
    /// <param name="text">Text to encode.</param>
    /// <returns>The encoded token IDs.</returns>
    public IReadOnlyList<int> EncodeToIds(string text) =>
        _tokenizer.EncodeToIds(text, false, false);

    /// <summary>Loads the BPE tokenizer and required RLCD special-token IDs.</summary>
    /// <param name="tokenizerPath">Path to the Hugging Face tokenizer JSON file.</param>
    /// <returns>The initialized RLCD tokenizer.</returns>
    public static ThemisRlcdTokenizer Load(string tokenizerPath)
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
                    : throw new InvalidDataException($"RLCD tokenizer is missing required token '{token}'.");

        return new ThemisRlcdTokenizer(
            BpeTokenizerLoader.Load(root),
            FindTokenId("[CLS]"),
            FindTokenId("[SEP]"),
            FindTokenId("[MASK]"),
            FindTokenId("[PAD]"));
    }
}
