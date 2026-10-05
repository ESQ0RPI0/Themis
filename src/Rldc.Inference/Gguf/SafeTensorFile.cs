using System.Buffers.Binary;
using System.Text.Json;

namespace Rldc.Inference.Gguf;

internal sealed record SafeTensor(
    string DataType,
    IReadOnlyList<long> Shape,
    float[]? Float32Values);

internal sealed class SafeTensorFile
{
    private const int MaximumHeaderBytes = 16 * 1024 * 1024;

    private SafeTensorFile(IReadOnlyDictionary<string, SafeTensor> tensors, JsonElement metadata)
    {
        Tensors = tensors;
        Metadata = metadata;
    }

    public IReadOnlyDictionary<string, SafeTensor> Tensors { get; }

    public JsonElement Metadata { get; }

    public static SafeTensorFile Load(string path, bool readFloat32Tensors)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = File.OpenRead(path);
        Span<byte> lengthBytes = stackalloc byte[sizeof(ulong)];
        stream.ReadExactly(lengthBytes);
        var headerLength = BinaryPrimitives.ReadUInt64LittleEndian(lengthBytes);
        if (headerLength is 0 or > MaximumHeaderBytes || headerLength > (ulong)(stream.Length - sizeof(ulong)))
            throw new InvalidDataException("Laya safetensors header has an invalid length.");

        var headerBytes = new byte[(int)headerLength];
        stream.ReadExactly(headerBytes);
        using var header = JsonDocument.Parse(headerBytes);
        var root = header.RootElement;
        if (root.ValueKind is not JsonValueKind.Object)
            throw new InvalidDataException("Laya safetensors header must be a JSON object.");

        var metadata = root.TryGetProperty("__metadata__", out var metadataElement)
            ? metadataElement.Clone()
            : default;
        var dataStart = checked(sizeof(ulong) + (long)headerLength);
        var tensors = new Dictionary<string, SafeTensor>(StringComparer.Ordinal);
        foreach (var property in root.EnumerateObject())
        {
            if (property.NameEquals("__metadata__"))
                continue;
            var tensor = ParseTensor(property.Value, dataStart, stream.Length, readFloat32Tensors, stream);
            if (!tensors.TryAdd(property.Name, tensor))
                throw new InvalidDataException($"Laya safetensors contains duplicate tensor '{property.Name}'.");
        }

        if (tensors.Count == 0)
            throw new InvalidDataException("Laya safetensors contains no tensors.");
        return new SafeTensorFile(tensors, metadata);
    }

    private static SafeTensor ParseTensor(
        JsonElement descriptor,
        long dataStart,
        long fileLength,
        bool readFloat32Tensors,
        FileStream stream)
    {
        if (descriptor.ValueKind is not JsonValueKind.Object ||
            !descriptor.TryGetProperty("dtype", out var dtypeElement) ||
            dtypeElement.GetString() is not { } dtype ||
            !descriptor.TryGetProperty("shape", out var shapeElement) ||
            shapeElement.ValueKind is not JsonValueKind.Array ||
            !descriptor.TryGetProperty("data_offsets", out var offsetsElement) ||
            offsetsElement.ValueKind is not JsonValueKind.Array ||
            offsetsElement.GetArrayLength() != 2)
        {
            throw new InvalidDataException("Laya safetensors contains an invalid tensor descriptor.");
        }

        var shape = shapeElement.EnumerateArray().Select(item =>
        {
            if (!item.TryGetInt64(out var dimension) || dimension < 0)
                throw new InvalidDataException("Laya safetensors tensor shape is invalid.");
            return dimension;
        }).ToArray();
        var offsets = offsetsElement.EnumerateArray().Select(item =>
        {
            if (!item.TryGetInt64(out var offset) || offset < 0)
                throw new InvalidDataException("Laya safetensors tensor offsets are invalid.");
            return offset;
        }).ToArray();
        if (offsets[1] < offsets[0])
            throw new InvalidDataException("Laya safetensors tensor offsets are invalid.");

        var elementSize = dtype switch
        {
            "F32" => sizeof(float),
            "F16" or "BF16" => sizeof(ushort),
            _ => throw new InvalidDataException($"Laya safetensors tensor type '{dtype}' is unsupported.")
        };
        var elementCount = shape.Aggregate(1L, (count, dimension) => checked(count * dimension));
        var expectedLength = checked(elementCount * elementSize);
        if (offsets[1] - offsets[0] != expectedLength ||
            offsets[1] > fileLength - dataStart)
            throw new InvalidDataException("Laya safetensors tensor size or offsets do not match its shape.");

        float[]? values = null;
        if (dtype is "F32" && readFloat32Tensors)
        {
            if (elementCount > int.MaxValue)
                throw new InvalidDataException("Laya safetensors tensor is too large to load.");
            values = new float[(int)elementCount];
            stream.Position = dataStart + offsets[0];
            var byteCount = checked(values.Length * sizeof(float));
            var tensorBytes = new byte[byteCount];
            stream.ReadExactly(tensorBytes);
            for (var index = 0; index < values.Length; index++)
                values[index] = BitConverter.Int32BitsToSingle(
                    BinaryPrimitives.ReadInt32LittleEndian(tensorBytes.AsSpan(index * sizeof(float))));
        }

        return new SafeTensor(dtype, shape, values);
    }
}
