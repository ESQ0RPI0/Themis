using System.Buffers.Binary;
using System.Text;

namespace Themis.Inference.Onnx;

/// <summary>Fixes the pinned RLCD export's dynamic reshape metadata for DirectML.</summary>
/// <remarks>
/// The export declares dynamic shapes for a graph whose reshape subgraphs assume batch size one.
/// Concrete shape tensors use the bundle's sequence length, and stale intermediate value metadata is removed.
/// </remarks>
internal static class RlcdDirectMlModelCompatibilityPatcher
{
    private const int ModelGraphField = 7;
    private const int GraphNodeField = 1;
    private const int GraphInitializerField = 5;
    private const int GraphValueInfoField = 13;
    private const int NodeOutputField = 2;
    private const int NodeOperationField = 4;
    private const int TensorDimensionsField = 1;
    private const int TensorDataTypeField = 2;
    private const int TensorInt64DataField = 7;
    private const int TensorNameField = 8;
    private const int TensorRawDataField = 9;
    private const int Int64DataType = 7;
    private const int BatchSize = 1;
    private const int AttentionProjectionCount = 3;
    private const int AttentionHeadCount = 16;
    private const int AttentionHeadSize = 64;
    private const int HiddenSize = 1024;
    private const int SingletonDimension = 1;
    private const int InferredDimension = -1;
    private const string AttentionShapeTensorName = "val_59";
    private const string SequenceShapeTensorName = "val_163";
    private const string HeadShapeTensorName = "val_3553";
    private const string ProjectionShapeTensorName = "val_3764";
    private const string FlattenedProjectionShapeTensorName = "val_3765";
    private static readonly string[] ReplacedShapeTensorNames =
    [
        AttentionShapeTensorName,
        SequenceShapeTensorName,
        HeadShapeTensorName
    ];
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Applies the DirectML shape correction when the known RLCD graph is present.</summary>
    /// <param name="modelPath">ONNX model file to inspect and update.</param>
    /// <param name="sequenceLength">Fixed token sequence length used by the bundle.</param>
    /// <returns>True when the model is now DirectML-compatible; otherwise false for other graph layouts.</returns>
    internal static bool EnsurePatched(string modelPath, int sequenceLength)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        if (sequenceLength <= 0)
            throw new ArgumentOutOfRangeException(nameof(sequenceLength));

        var originalModel = File.ReadAllBytes(modelPath);
        var modelFields = ParseFields(originalModel);
        var graphField = GetSingleField(modelFields, ModelGraphField, "ONNX model graph");
        RequireWireType(graphField, 2, "ONNX model graph");
        var graphFields = ParseFields(graphField.Payload);

        var producers = FindShapeProducers(graphFields);
        if (producers.Count == 0)
            return IsAlreadyPatched(graphFields, sequenceLength);
        if (producers.Count != ReplacedShapeTensorNames.Length)
            throw new InvalidDataException("The RLCD ONNX graph contains only part of the known DirectML shape subgraph.");

        EnsureShapeInitializersAbsent(graphFields);
        var replacementShapes = new Dictionary<string, long[]>(StringComparer.Ordinal)
        {
            [AttentionShapeTensorName] =
            [
                BatchSize,
                sequenceLength,
                AttentionProjectionCount,
                AttentionHeadCount,
                AttentionHeadSize
            ],
            [SequenceShapeTensorName] = [BatchSize, sequenceLength, HiddenSize],
            [HeadShapeTensorName] = [BatchSize, AttentionHeadCount, SingletonDimension, sequenceLength]
        };
        var projectionShape = new long[]
        {
            sequenceLength,
            SingletonDimension,
            AttentionProjectionCount,
            HiddenSize
        };
        var flattenedProjectionShape = new long[] { sequenceLength, HiddenSize };
        var rewrittenGraphFields = new List<ProtoField>(graphFields.Count + replacementShapes.Count);
        var patchedProjectionShape = false;
        var patchedFlattenedProjectionShape = false;

        foreach (var field in graphFields)
        {
            if (field.Number == GraphNodeField && field.WireType == 2 &&
                IsShapeProducer(field.Payload, producers))
            {
                continue;
            }

            if (field.Number == GraphInitializerField && field.WireType == 2)
            {
                var initializerName = GetTensorName(field.Payload);
                if (initializerName == ProjectionShapeTensorName)
                {
                    if (patchedProjectionShape)
                        throw new InvalidDataException($"The RLCD ONNX graph has multiple '{ProjectionShapeTensorName}' initializers.");
                    rewrittenGraphFields.Add(CreateLengthDelimitedField(
                        GraphInitializerField,
                        RewriteInt64ShapeTensor(
                            field.Payload,
                            ProjectionShapeTensorName,
                            [InferredDimension, SingletonDimension, AttentionProjectionCount, HiddenSize],
                            projectionShape)));
                    patchedProjectionShape = true;
                    continue;
                }

                if (initializerName == FlattenedProjectionShapeTensorName)
                {
                    if (patchedFlattenedProjectionShape)
                    {
                        throw new InvalidDataException(
                            $"The RLCD ONNX graph has multiple '{FlattenedProjectionShapeTensorName}' initializers.");
                    }

                    rewrittenGraphFields.Add(CreateLengthDelimitedField(
                        GraphInitializerField,
                        RewriteInt64ShapeTensor(
                            field.Payload,
                            FlattenedProjectionShapeTensorName,
                            [InferredDimension, HiddenSize],
                            flattenedProjectionShape)));
                    patchedFlattenedProjectionShape = true;
                    continue;
                }
            }

            if (field.Number != GraphValueInfoField)
                rewrittenGraphFields.Add(field);
        }

        if (!patchedProjectionShape || !patchedFlattenedProjectionShape)
        {
            throw new InvalidDataException(
                "The RLCD ONNX graph is missing the expected DirectML projection shape tensors.");
        }

        foreach (var (name, dimensions) in replacementShapes)
            rewrittenGraphFields.Add(CreateLengthDelimitedField(
                GraphInitializerField,
                CreateInt64Tensor(name, dimensions)));

        var rewrittenGraph = EncodeFields(rewrittenGraphFields);
        using var outputModel = new MemoryStream(originalModel.Length);
        foreach (var field in modelFields)
        {
            if (field.Number == ModelGraphField)
                WriteBytes(outputModel, CreateLengthDelimitedField(ModelGraphField, rewrittenGraph).Encoded);
            else
                WriteBytes(outputModel, field.Encoded);
        }

        var temporaryPath = $"{modelPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temporaryPath, outputModel.ToArray());
            File.Move(temporaryPath, modelPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }

        return true;
    }

    private static Dictionary<string, ProtoField> FindShapeProducers(IReadOnlyCollection<ProtoField> graphFields)
    {
        var targetNames = ReplacedShapeTensorNames.ToHashSet(StringComparer.Ordinal);
        var producers = new Dictionary<string, ProtoField>(StringComparer.Ordinal);
        var nonConcatTargets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in graphFields)
        {
            if (field.Number != GraphNodeField || field.WireType != 2)
                continue;

            var nodeFields = ParseFields(field.Payload);
            var outputs = ReadStrings(nodeFields, NodeOutputField);
            var matchingOutputs = outputs
                .Where(targetNames.Contains)
                .ToArray();
            if (matchingOutputs.Length == 0)
                continue;
            if (matchingOutputs.Length != 1 || outputs.Count != 1)
            {
                throw new InvalidDataException("Each known RLCD shape tensor must have a single Concat producer output.");
            }

            var operation = ReadRequiredString(nodeFields, NodeOperationField, "RLCD shape producer");
            if (!operation.Equals("Concat", StringComparison.Ordinal))
            {
                nonConcatTargets.Add(matchingOutputs[0]);
                continue;
            }

            foreach (var output in matchingOutputs)
            {
                if (!producers.TryAdd(output, field))
                    throw new InvalidDataException($"The RLCD ONNX graph has multiple producers for '{output}'.");
            }
        }

        if (nonConcatTargets.Count > 0)
        {
            if (producers.Count > 0)
                throw new InvalidDataException("The RLCD ONNX graph contains only part of the known DirectML shape subgraph.");

            return [];
        }

        return producers;
    }

    private static void EnsureShapeInitializersAbsent(IReadOnlyCollection<ProtoField> graphFields)
    {
        var targetNames = ReplacedShapeTensorNames.ToHashSet(StringComparer.Ordinal);
        foreach (var field in graphFields.Where(static field =>
                     field.Number == GraphInitializerField && field.WireType == 2))
        {
            var initializerName = GetTensorName(field.Payload);
            if (targetNames.Contains(initializerName))
            {
                throw new InvalidDataException(
                    $"Shape tensor '{initializerName}' already has an initializer and a graph producer.");
            }
        }
    }

    private static bool IsShapeProducer(
        ReadOnlySpan<byte> nodeBytes,
        IReadOnlyDictionary<string, ProtoField> producers)
    {
        var nodeFields = ParseFields(nodeBytes);
        var outputs = ReadStrings(nodeFields, NodeOutputField);
        return outputs.Any(output =>
            ReplacedShapeTensorNames.Contains(output, StringComparer.Ordinal) &&
            producers.ContainsKey(output));
    }

    private static bool IsAlreadyPatched(IReadOnlyCollection<ProtoField> graphFields, int sequenceLength)
    {
        var initializerFields = graphFields
            .Where(static field => field.Number == GraphInitializerField && field.WireType == 2)
            .ToArray();
        var expectedValues = new Dictionary<string, long[]>(StringComparer.Ordinal)
        {
            [AttentionShapeTensorName] =
            [
                BatchSize,
                sequenceLength,
                AttentionProjectionCount,
                AttentionHeadCount,
                AttentionHeadSize
            ],
            [SequenceShapeTensorName] = [BatchSize, sequenceLength, HiddenSize],
            [HeadShapeTensorName] = [BatchSize, AttentionHeadCount, SingletonDimension, sequenceLength],
            [ProjectionShapeTensorName] =
            [
                sequenceLength,
                SingletonDimension,
                AttentionProjectionCount,
                HiddenSize
            ],
            [FlattenedProjectionShapeTensorName] = [sequenceLength, HiddenSize]
        };

        foreach (var (name, values) in expectedValues)
        {
            var matches = initializerFields
                .Select(static field => field.Payload)
                .Where(payload => GetTensorName(payload).Equals(name, StringComparison.Ordinal))
                .ToArray();
            if (matches.Length != 1 || !ReadTensorInt64Values(matches[0]).SequenceEqual(values))
                return false;
        }

        return !graphFields.Any(static field => field.Number == GraphValueInfoField);
    }

    private static byte[] RewriteInt64ShapeTensor(
        ReadOnlySpan<byte> tensorBytes,
        string tensorName,
        IReadOnlyList<long> expectedValues,
        long[] replacementValues)
    {
        var fields = ParseFields(tensorBytes);
        if (ReadRequiredString(fields, TensorNameField, "shape initializer") != tensorName)
            throw new InvalidDataException($"Expected shape initializer '{tensorName}'.");
        if (ReadSingleVarint(fields, TensorDataTypeField, "shape initializer") != Int64DataType)
            throw new InvalidDataException($"Shape initializer '{tensorName}' must use int64 values.");
        var usesPackedData = fields.Any(static field => field.Number == TensorInt64DataField);
        var usesRawData = fields.Any(static field => field.Number == TensorRawDataField);
        if (usesPackedData == usesRawData)
            throw new InvalidDataException($"Shape initializer '{tensorName}' has an invalid int64 data representation.");

        var actualValues = ReadTensorInt64Values(fields, TensorInt64DataField);
        if (!actualValues.SequenceEqual(expectedValues))
            throw new InvalidDataException(
                $"Shape initializer '{tensorName}' does not match the expected RLCD export.");
        if (!ReadTensorInt64Values(fields, TensorDimensionsField).SequenceEqual([expectedValues.Count]))
            throw new InvalidDataException($"Shape initializer '{tensorName}' has an unexpected tensor rank.");

        var rewrittenFields = new List<ProtoField>(fields.Count + 2);
        var dimensionsAdded = false;
        var valuesAdded = false;
        foreach (var field in fields)
        {
            if (field.Number == TensorDimensionsField)
            {
                if (!dimensionsAdded)
                {
                    rewrittenFields.Add(CreatePackedInt64Field(TensorDimensionsField, [replacementValues.Length]));
                    dimensionsAdded = true;
                }
                continue;
            }

            if (field.Number == TensorInt64DataField ||
                (usesRawData && field.Number == TensorRawDataField))
            {
                if (!valuesAdded)
                {
                    rewrittenFields.Add(usesRawData
                        ? CreateLengthDelimitedField(TensorRawDataField, EncodeRawInt64Values(replacementValues))
                        : CreatePackedInt64Field(TensorInt64DataField, replacementValues));
                    valuesAdded = true;
                }
                continue;
            }

            rewrittenFields.Add(field);
        }

        if (!dimensionsAdded)
            rewrittenFields.Add(CreatePackedInt64Field(TensorDimensionsField, [replacementValues.Length]));
        if (!valuesAdded)
            rewrittenFields.Add(CreatePackedInt64Field(TensorInt64DataField, replacementValues));
        return EncodeFields(rewrittenFields);
    }

    private static byte[] CreateInt64Tensor(string name, long[] values)
    {
        return EncodeFields(
        [
            CreatePackedInt64Field(TensorDimensionsField, [values.Length]),
            CreateVarintField(TensorDataTypeField, Int64DataType),
            CreatePackedInt64Field(TensorInt64DataField, values),
            CreateLengthDelimitedField(TensorNameField, Encoding.UTF8.GetBytes(name))
        ]);
    }

    private static string GetTensorName(ReadOnlySpan<byte> tensorBytes) =>
        ReadRequiredString(ParseFields(tensorBytes), TensorNameField, "tensor initializer");

    private static IReadOnlyList<long> ReadTensorInt64Values(ReadOnlySpan<byte> tensorBytes) =>
        ReadTensorInt64Values(ParseFields(tensorBytes), TensorInt64DataField);

    private static IReadOnlyList<long> ReadTensorInt64Values(
        IReadOnlyCollection<ProtoField> fields,
        int fieldNumber) =>
        ReadPackedInt64Fields(fields, fieldNumber);

    private static IReadOnlyList<long> ReadPackedInt64Fields(
        IReadOnlyCollection<ProtoField> fields,
        int fieldNumber)
    {
        if (fieldNumber == TensorInt64DataField &&
            fields.Any(static field => field.Number == TensorRawDataField))
        {
            if (fields.Any(static field => field.Number == TensorInt64DataField))
                throw new InvalidDataException("An ONNX tensor cannot use both raw_data and int64_data.");

            var rawData = GetSingleField(fields, TensorRawDataField, "int64 tensor raw_data");
            RequireWireType(rawData, 2, "int64 tensor raw_data");
            if (rawData.Payload.Length % sizeof(long) != 0)
                throw new InvalidDataException("An ONNX int64 tensor has a truncated raw_data field.");

            var rawValues = new long[rawData.Payload.Length / sizeof(long)];
            for (var index = 0; index < rawValues.Length; index++)
                rawValues[index] = BinaryPrimitives.ReadInt64LittleEndian(
                    rawData.Payload.AsSpan(index * sizeof(long), sizeof(long)));
            return rawValues;
        }

        var values = new List<long>();
        foreach (var field in fields.Where(field => field.Number == fieldNumber))
        {
            if (field.WireType == 0)
            {
                values.Add(unchecked((long)field.VarintValue));
                continue;
            }

            RequireWireType(field, 2, $"ONNX repeated int64 field {fieldNumber}");
            var position = 0;
            while (position < field.Payload.Length)
                values.Add(unchecked((long)ReadVarint(field.Payload, ref position)));
        }

        return values;
    }

    private static byte[] EncodeRawInt64Values(long[] values)
    {
        var bytes = new byte[checked(values.Length * sizeof(long))];
        for (var index = 0; index < values.Length; index++)
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(index * sizeof(long), sizeof(long)), values[index]);
        return bytes;
    }

    private static string ReadRequiredString(
        IReadOnlyCollection<ProtoField> fields,
        int fieldNumber,
        string description)
    {
        var field = GetSingleField(fields, fieldNumber, description);
        RequireWireType(field, 2, description);
        return StrictUtf8.GetString(field.Payload);
    }

    private static List<string> ReadStrings(
        IReadOnlyCollection<ProtoField> fields,
        int fieldNumber)
    {
        var values = new List<string>();
        foreach (var field in fields.Where(field => field.Number == fieldNumber))
        {
            RequireWireType(field, 2, $"ONNX string field {fieldNumber}");
            values.Add(StrictUtf8.GetString(field.Payload));
        }

        return values;
    }

    private static ulong ReadSingleVarint(
        IReadOnlyCollection<ProtoField> fields,
        int fieldNumber,
        string description)
    {
        var field = GetSingleField(fields, fieldNumber, description);
        RequireWireType(field, 0, description);
        return field.VarintValue;
    }

    private static ProtoField GetSingleField(
        IReadOnlyCollection<ProtoField> fields,
        int fieldNumber,
        string description)
    {
        var matches = fields.Where(field => field.Number == fieldNumber).ToArray();
        if (matches.Length != 1)
            throw new InvalidDataException($"{description} must contain exactly one field {fieldNumber}.");
        return matches[0];
    }

    private static void RequireWireType(ProtoField field, int expectedWireType, string description)
    {
        if (field.WireType != expectedWireType)
            throw new InvalidDataException($"{description} uses unsupported protobuf wire type {field.WireType}.");
    }

    private static List<ProtoField> ParseFields(ReadOnlySpan<byte> bytes)
    {
        var fields = new List<ProtoField>();
        var position = 0;
        while (position < bytes.Length)
        {
            var fieldStart = position;
            var tag = ReadVarint(bytes, ref position);
            var fieldNumber = checked((int)(tag >> 3));
            var wireType = (int)(tag & 7);
            if (fieldNumber == 0)
                throw new InvalidDataException("The ONNX model contains an invalid protobuf field number.");

            ulong varintValue = 0;
            byte[] payload = [];
            switch (wireType)
            {
                case 0:
                    varintValue = ReadVarint(bytes, ref position);
                    break;
                case 1:
                    EnsureAvailable(bytes, position, sizeof(ulong));
                    position += sizeof(ulong);
                    break;
                case 2:
                    var payloadLength = checked((int)ReadVarint(bytes, ref position));
                    EnsureAvailable(bytes, position, payloadLength);
                    payload = bytes.Slice(position, payloadLength).ToArray();
                    position += payloadLength;
                    break;
                case 5:
                    EnsureAvailable(bytes, position, sizeof(uint));
                    position += sizeof(uint);
                    break;
                default:
                    throw new InvalidDataException($"The ONNX model uses unsupported protobuf wire type {wireType}.");
            }

            fields.Add(new(
                fieldNumber,
                wireType,
                bytes.Slice(fieldStart, position - fieldStart).ToArray(),
                payload,
                varintValue));
        }

        return fields;
    }

    private static ulong ReadVarint(ReadOnlySpan<byte> bytes, ref int position)
    {
        ulong value = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            EnsureAvailable(bytes, position, 1);
            var current = bytes[position++];
            if (shift == 63 && current > 1)
                throw new InvalidDataException("The ONNX model contains an invalid protobuf varint.");
            value |= (ulong)(current & 0x7f) << shift;
            if ((current & 0x80) == 0)
                return value;
        }

        throw new InvalidDataException("The ONNX model contains an invalid protobuf varint.");
    }

    private static void EnsureAvailable(ReadOnlySpan<byte> bytes, int position, int requiredLength)
    {
        if (requiredLength < 0 || position < 0 || position > bytes.Length - requiredLength)
            throw new InvalidDataException("The ONNX model contains truncated protobuf data.");
    }

    private static ProtoField CreatePackedInt64Field(int fieldNumber, IReadOnlyList<long> values)
    {
        using var packedValues = new MemoryStream();
        foreach (var value in values)
            WriteVarint(packedValues, unchecked((ulong)value));
        return CreateLengthDelimitedField(fieldNumber, packedValues.ToArray());
    }

    private static ProtoField CreateVarintField(int fieldNumber, ulong value)
    {
        using var encoded = new MemoryStream();
        WriteVarint(encoded, checked((ulong)fieldNumber << 3));
        WriteVarint(encoded, value);
        return new(fieldNumber, 0, encoded.ToArray(), [], value);
    }

    private static ProtoField CreateLengthDelimitedField(int fieldNumber, ReadOnlySpan<byte> payload)
    {
        using var encoded = new MemoryStream(payload.Length + 8);
        WriteVarint(encoded, checked(((ulong)fieldNumber << 3) | 2));
        WriteVarint(encoded, (ulong)payload.Length);
        WriteBytes(encoded, payload);
        return new(fieldNumber, 2, encoded.ToArray(), payload.ToArray(), 0);
    }

    private static byte[] EncodeFields(IEnumerable<ProtoField> fields)
    {
        using var encoded = new MemoryStream();
        foreach (var field in fields)
            WriteBytes(encoded, field.Encoded);
        return encoded.ToArray();
    }

    private static void WriteVarint(Stream destination, ulong value)
    {
        while (value >= 0x80)
        {
            destination.WriteByte((byte)((value & 0x7f) | 0x80));
            value >>= 7;
        }

        destination.WriteByte((byte)value);
    }

    private static void WriteBytes(Stream destination, ReadOnlySpan<byte> bytes) =>
        destination.Write(bytes);

    private sealed record ProtoField(
        int Number,
        int WireType,
        byte[] Encoded,
        byte[] Payload,
        ulong VarintValue);
}
