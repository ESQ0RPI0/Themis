using System.Buffers.Binary;
using System.Text.Json;

namespace Themis.Benchmarks;

/// <summary>Creates compact deterministic safetensors fixtures for local benchmarks.</summary>
internal static class SyntheticRlcdGgufHeadWeights
{
    private const int QueryKeyValueProjectionFactor = 3;
    private const int FeedForwardExpansionFactor = 4;

    /// <summary>Writes one transformer-layer weight bundle to a safetensors file.</summary>
    /// <param name="path">Destination file path.</param>
    /// <param name="hiddenSize">Hidden dimension used by the generated tensors.</param>
    public static void Write(string path, int hiddenSize)
    {
        var tensors = CreateTensors(hiddenSize);
        var header = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["__metadata__"] = new Dictionary<string, string>(StringComparer.Ordinal)
        };
        long offset = 0;
        foreach (var (name, tensor) in tensors)
        {
            var endOffset = checked(offset + tensor.ElementCount * sizeof(float));
            header[name] = new
            {
                dtype = "F32",
                shape = tensor.Shape,
                data_offsets = new[] { offset, endOffset }
            };
            offset = endOffset;
        }

        var headerBytes = JsonSerializer.SerializeToUtf8Bytes(header);
        using var stream = File.Create(path);
        Span<byte> headerLength = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(headerLength, (ulong)headerBytes.Length);
        stream.Write(headerLength);
        stream.Write(headerBytes);

        Span<byte> buffer = stackalloc byte[16 * 1024];
        foreach (var tensor in tensors.Values)
        {
            for (var offsetInBuffer = 0; offsetInBuffer < buffer.Length; offsetInBuffer += sizeof(float))
                BinaryPrimitives.WriteInt32LittleEndian(
                    buffer[offsetInBuffer..],
                    BitConverter.SingleToInt32Bits(tensor.Value));

            var elementsPerBuffer = buffer.Length / sizeof(float);
            var remainingElements = tensor.ElementCount;
            while (remainingElements > 0)
            {
                var elementCount = (int)Math.Min(remainingElements, elementsPerBuffer);
                stream.Write(buffer[..(elementCount * sizeof(float))]);
                remainingElements -= elementCount;
            }
        }
    }

    private static Dictionary<string, SyntheticTensor> CreateTensors(int hiddenSize)
    {
        var tensors = new Dictionary<string, SyntheticTensor>(StringComparer.Ordinal)
        {
            ["type_emb.weight"] = new([3, hiddenSize], 0.001f),
            ["scorer.0.weight"] = new([hiddenSize], 1f),
            ["scorer.0.bias"] = new([hiddenSize], 0f),
            ["scorer.1.weight"] = new([hiddenSize, hiddenSize], 0.0001f),
            ["scorer.1.bias"] = new([hiddenSize], 0f),
            ["scorer.3.weight"] = new([1, hiddenSize], 0.0001f),
            ["scorer.3.bias"] = new([1], 0f)
        };

        var prefix = "head.layers.0.";
        var feedForwardSize = checked(hiddenSize * FeedForwardExpansionFactor);
        tensors[$"{prefix}norm1.weight"] = new([hiddenSize], 1f);
        tensors[$"{prefix}norm1.bias"] = new([hiddenSize], 0f);
        tensors[$"{prefix}self_attn.in_proj_weight"] =
            new([hiddenSize * QueryKeyValueProjectionFactor, hiddenSize], 0.0001f);
        tensors[$"{prefix}self_attn.in_proj_bias"] =
            new([hiddenSize * QueryKeyValueProjectionFactor], 0f);
        tensors[$"{prefix}self_attn.out_proj.weight"] = new([hiddenSize, hiddenSize], 0.0001f);
        tensors[$"{prefix}self_attn.out_proj.bias"] = new([hiddenSize], 0f);
        tensors[$"{prefix}norm2.weight"] = new([hiddenSize], 1f);
        tensors[$"{prefix}norm2.bias"] = new([hiddenSize], 0f);
        tensors[$"{prefix}linear1.weight"] = new([feedForwardSize, hiddenSize], 0.0001f);
        tensors[$"{prefix}linear1.bias"] = new([feedForwardSize], 0f);
        tensors[$"{prefix}linear2.weight"] = new([hiddenSize, feedForwardSize], 0.0001f);
        tensors[$"{prefix}linear2.bias"] = new([hiddenSize], 0f);
        return tensors;
    }

    private sealed record SyntheticTensor(int[] Shape, float Value)
    {
        public long ElementCount => Shape.Aggregate(1L, static (count, dimension) => checked(count * dimension));
    }
}
