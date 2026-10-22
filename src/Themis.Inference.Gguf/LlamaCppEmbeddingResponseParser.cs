using System.Text.Json;

namespace Themis.Inference.Gguf.Runtime;

internal static class LlamaCppEmbeddingResponseParser
{
    /// <summary>Reads the per-token embeddings for one input sequence.</summary>
    /// <param name="root">JSON response from a llama.cpp embeddings endpoint.</param>
    /// <returns>The token embeddings in sequence order.</returns>
    public static IReadOnlyList<float[]> Read(JsonElement root)
    {
        return ReadBatch(root, 1)[0];
    }

    /// <summary>Reads per-token embeddings for a batch and restores the request order.</summary>
    /// <param name="root">JSON response from a llama.cpp embeddings endpoint.</param>
    /// <param name="inputCount">Number of input sequences sent to the endpoint.</param>
    /// <returns>One token-embedding sequence for each input, in input order.</returns>
    public static IReadOnlyList<IReadOnlyList<float[]>> ReadBatch(JsonElement root, int inputCount)
    {
        if (inputCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(inputCount), "At least one input sequence is required.");

        if (root.ValueKind is JsonValueKind.Array &&
            root.GetArrayLength() > 0 &&
            root[0].ValueKind is JsonValueKind.Object &&
            root[0].TryGetProperty("embedding", out _))
        {
            return ReadIndexedResults(root, inputCount);
        }

        if (root.ValueKind is JsonValueKind.Object &&
            root.TryGetProperty("embedding", out var objectEmbedding))
        {
            if (inputCount == 1)
                return [ReadSequence(objectEmbedding)];

            return ReadNestedBatch(objectEmbedding, inputCount);
        }

        if (root.ValueKind is JsonValueKind.Array && inputCount == 1)
            return [ReadSequence(root)];

        if (root.ValueKind is JsonValueKind.Array)
            return ReadNestedBatch(root, inputCount);

        throw new InvalidDataException("The llama.cpp response does not contain token embeddings.");
    }

    private static IReadOnlyList<IReadOnlyList<float[]>> ReadIndexedResults(JsonElement root, int inputCount)
    {
        if (root.GetArrayLength() != inputCount)
            throw new InvalidDataException(
                $"The llama.cpp embeddings endpoint returned {root.GetArrayLength()} results for {inputCount} input sequences.");

        var results = new IReadOnlyList<float[]>?[inputCount];
        var responseIndex = 0;
        foreach (var item in root.EnumerateArray())
        {
            if (item.ValueKind is not JsonValueKind.Object)
                throw new InvalidDataException("A llama.cpp embedding result must be a JSON object.");
            if (!item.TryGetProperty("embedding", out var embedding))
                throw new InvalidDataException("A llama.cpp embedding result does not contain an embedding.");

            // Indexed responses may arrive out of order; unindexed responses retain their returned order.
            var index = responseIndex;
            if (item.TryGetProperty("index", out var indexElement) &&
                (!indexElement.TryGetInt32(out index) || index < 0 || index >= inputCount))
            {
                throw new InvalidDataException("A llama.cpp embedding result contains an invalid input index.");
            }

            if (results[index] is not null)
                throw new InvalidDataException($"The llama.cpp embeddings endpoint returned duplicate input index {index}.");

            results[index] = ReadSequence(embedding);
            responseIndex++;
        }

        if (results.Any(static result => result is null))
            throw new InvalidDataException("The llama.cpp embeddings endpoint omitted one or more input sequences.");

        var orderedResults = new IReadOnlyList<float[]>[inputCount];
        for (var index = 0; index < inputCount; index++)
            orderedResults[index] = results[index]
                ?? throw new InvalidDataException($"The llama.cpp embeddings endpoint omitted input sequence {index}.");
        return orderedResults;
    }

    private static IReadOnlyList<IReadOnlyList<float[]>> ReadNestedBatch(JsonElement payload, int inputCount)
    {
        if (payload.ValueKind is not JsonValueKind.Array || payload.GetArrayLength() != inputCount)
            throw new InvalidDataException(
                $"The llama.cpp embeddings endpoint did not return {inputCount} input sequences.");

        return payload.EnumerateArray().Select(ReadSequence).ToArray();
    }

    private static IReadOnlyList<float[]> ReadSequence(JsonElement payload)
    {
        if (payload.ValueKind is not JsonValueKind.Array || payload.GetArrayLength() == 0)
            throw new InvalidDataException("The llama.cpp response does not contain token embeddings.");

        if (payload[0].ValueKind is JsonValueKind.Number)
            return [ReadVector(payload)];

        if (payload[0].ValueKind is JsonValueKind.Object)
        {
            return payload.EnumerateArray().Select(item =>
            {
                if (item.ValueKind is not JsonValueKind.Object ||
                    !item.TryGetProperty("embedding", out var vector))
                    throw new InvalidDataException("A llama.cpp token embedding does not contain a vector.");
                return ReadVector(vector);
            }).ToArray();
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
