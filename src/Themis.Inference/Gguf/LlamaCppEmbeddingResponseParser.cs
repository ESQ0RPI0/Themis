using System.Text.Json;

namespace Themis.Inference.Gguf;

internal static class LlamaCppEmbeddingResponseParser
{
    public static IReadOnlyList<float[]> Read(JsonElement root)
    {
        var payload = root;
        if (root.ValueKind is JsonValueKind.Array &&
            root.GetArrayLength() > 0 &&
            root[0].ValueKind is JsonValueKind.Object &&
            root[0].TryGetProperty("embedding", out var arrayEmbedding))
        {
            payload = arrayEmbedding;
        }
        else if (root.ValueKind is JsonValueKind.Object &&
                 root.TryGetProperty("embedding", out var objectEmbedding))
        {
            payload = objectEmbedding;
        }

        if (payload.ValueKind is not JsonValueKind.Array || payload.GetArrayLength() == 0)
            throw new InvalidDataException("The llama.cpp response does not contain token embeddings.");
        if (payload[0].ValueKind is JsonValueKind.Number)
            return [ReadVector(payload)];
        if (payload[0].ValueKind is JsonValueKind.Object &&
            payload[0].TryGetProperty("embedding", out _))
        {
            return payload.EnumerateArray()
                .Select(item => ReadVector(item.GetProperty("embedding")))
                .ToArray();
        }

        return payload.EnumerateArray().Select(ReadVector).ToArray();
    }

    private static float[] ReadVector(JsonElement values)
    {
        if (values.ValueKind is not JsonValueKind.Array)
            throw new InvalidDataException("A llama.cpp embedding vector must be a JSON array.");
        return values.EnumerateArray().Select(item =>
        {
            if (!item.TryGetSingle(out var value))
                throw new InvalidDataException("A llama.cpp embedding contains a non-numeric value.");
            return value;
        }).ToArray();
    }
}
