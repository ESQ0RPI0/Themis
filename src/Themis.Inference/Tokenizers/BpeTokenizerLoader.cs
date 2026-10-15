using System.Text;
using System.Text.Json;
using Microsoft.ML.Tokenizers;

namespace Themis.Inference.Tokenizers;

/// <summary>Creates BPE tokenizers from Hugging Face tokenizer JSON.</summary>
internal static class BpeTokenizerLoader
{
    /// <summary>Loads a BPE tokenizer from a tokenizer JSON file.</summary>
    /// <param name="tokenizerPath">Path to the Hugging Face tokenizer JSON file.</param>
    /// <returns>The initialized BPE tokenizer.</returns>
    public static BpeTokenizer Load(string tokenizerPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(tokenizerPath));
        return Load(document.RootElement);
    }

    /// <summary>Loads a BPE tokenizer from an already parsed tokenizer JSON document.</summary>
    /// <param name="tokenizerRoot">Root element of the tokenizer JSON document.</param>
    /// <returns>The initialized BPE tokenizer.</returns>
    public static BpeTokenizer Load(JsonElement tokenizerRoot)
    {
        var model = tokenizerRoot.GetProperty("model");
        var vocabulary = model.GetProperty("vocab").GetRawText();
        var merges = string.Join(
            Environment.NewLine,
            model.GetProperty("merges").EnumerateArray().Select(merge => merge.ValueKind switch
            {
                JsonValueKind.String => merge.GetString()!,
                JsonValueKind.Array when merge.GetArrayLength() == 2 =>
                    $"{merge[0].GetString()} {merge[1].GetString()}",
                _ => throw new InvalidDataException("BPE tokenizer merge entries must be strings or two-item arrays.")
            }));
        using var vocabularyStream = new MemoryStream(Encoding.UTF8.GetBytes(vocabulary));
        using var mergesStream = new MemoryStream(Encoding.UTF8.GetBytes(merges));
        return BpeTokenizer.Create(vocabularyStream, mergesStream);
    }
}
