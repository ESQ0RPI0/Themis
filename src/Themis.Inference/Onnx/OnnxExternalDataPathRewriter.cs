using System.Text;

namespace Themis.Inference.Onnx;

internal static class OnnxExternalDataPathRewriter
{
    private const int ModelGraphField = 7;
    private const int GraphInitializerField = 5;
    private const int TensorExternalDataField = 13;
    private const int ExternalDataKeyField = 1;
    private const int ExternalDataValueField = 2;
    private const string ExternalDataLocationKey = "location";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static void RewriteLocations(
        string modelPath,
        string sourceModelPath,
        IReadOnlyDictionary<string, string> sourceToFlatPathMap)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceModelPath);
        ArgumentNullException.ThrowIfNull(sourceToFlatPathMap);

        var model = File.ReadAllBytes(modelPath);
        var modelFields = ParseFields(model);
        var graphField = GetSingleField(modelFields, ModelGraphField, "ONNX graph");
        RequireWireType(graphField, 2, "ONNX graph");
        var graphFields = ParseFields(graphField.Payload);
        var rewrittenGraphFields = new List<ProtoField>(graphFields.Count);
        var changed = false;
        foreach (var graphEntry in graphFields)
        {
            if (graphEntry.Number != GraphInitializerField || graphEntry.WireType != 2)
            {
                rewrittenGraphFields.Add(graphEntry);
                continue;
            }

            var tensorFields = ParseFields(graphEntry.Payload);
            var rewrittenTensorFields = new List<ProtoField>(tensorFields.Count);
            var tensorChanged = false;
            foreach (var tensorEntry in tensorFields)
            {
                if (tensorEntry.Number != TensorExternalDataField || tensorEntry.WireType != 2)
                {
                    rewrittenTensorFields.Add(tensorEntry);
                    continue;
                }

                var externalDataFields = ParseFields(tensorEntry.Payload);
                var key = ReadRequiredString(externalDataFields, ExternalDataKeyField, "external-data key");
                if (!key.Equals(ExternalDataLocationKey, StringComparison.Ordinal))
                {
                    rewrittenTensorFields.Add(tensorEntry);
                    continue;
                }

                var location = ReadRequiredString(externalDataFields, ExternalDataValueField, "external-data location");
                var sourcePath = ResolveSourcePath(sourceModelPath, location);
                if (!sourceToFlatPathMap.TryGetValue(sourcePath, out var flatPath))
                {
                    throw new InvalidDataException(
                        $"ONNX model external-data location '{location}' was not selected for the flat bundle.");
                }

                if (!location.Equals(flatPath, StringComparison.Ordinal))
                {
                    var rewrittenExternalData = externalDataFields
                        .Select(field => field.Number == ExternalDataValueField
                            ? CreateLengthDelimitedField(ExternalDataValueField, StrictUtf8.GetBytes(flatPath))
                            : field)
                        .ToArray();
                    rewrittenTensorFields.Add(CreateLengthDelimitedField(
                        TensorExternalDataField,
                        EncodeFields(rewrittenExternalData)));
                    tensorChanged = true;
                }
                else
                {
                    rewrittenTensorFields.Add(tensorEntry);
                }
            }

            if (tensorChanged)
            {
                rewrittenGraphFields.Add(CreateLengthDelimitedField(
                    GraphInitializerField,
                    EncodeFields(rewrittenTensorFields)));
                changed = true;
            }
            else
            {
                rewrittenGraphFields.Add(graphEntry);
            }
        }

        if (!changed)
            return;

        var rewrittenGraph = EncodeFields(rewrittenGraphFields);
        var rewrittenModel = EncodeFields(modelFields.Select(field =>
            field.Number == ModelGraphField
                ? CreateLengthDelimitedField(ModelGraphField, rewrittenGraph)
                : field));
        WriteAtomically(modelPath, rewrittenModel);
    }

    public static IReadOnlyList<string> GetExternalDataSourcePaths(
        string modelPath,
        string sourceModelPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceModelPath);

        var modelFields = ParseFields(File.ReadAllBytes(modelPath));
        var graphField = GetSingleField(modelFields, ModelGraphField, "ONNX graph");
        RequireWireType(graphField, 2, "ONNX graph");
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var graphEntry in ParseFields(graphField.Payload)
                     .Where(static field => field.Number == GraphInitializerField && field.WireType == 2))
        {
            foreach (var tensorEntry in ParseFields(graphEntry.Payload)
                         .Where(static field => field.Number == TensorExternalDataField && field.WireType == 2))
            {
                var externalDataFields = ParseFields(tensorEntry.Payload);
                var key = ReadRequiredString(externalDataFields, ExternalDataKeyField, "external-data key");
                if (key.Equals(ExternalDataLocationKey, StringComparison.Ordinal))
                {
                    var location = ReadRequiredString(
                        externalDataFields,
                        ExternalDataValueField,
                        "external-data location");
                    paths.Add(ResolveSourcePath(sourceModelPath, location));
                }
            }
        }

        return paths.ToArray();
    }

    private static string ResolveSourcePath(string sourceModelPath, string externalLocation)
    {
        if (string.IsNullOrWhiteSpace(externalLocation) || Path.IsPathRooted(externalLocation))
            throw new InvalidDataException($"Unsafe ONNX external-data location '{externalLocation}'.");

        var modelPath = NormalizePath(sourceModelPath);
        var segments = modelPath.Split('/').SkipLast(1).ToList();
        foreach (var segment in externalLocation.Replace('\\', '/').Split('/'))
        {
            if (segment.Length == 0 || segment == ".")
                continue;
            if (segment == "..")
            {
                if (segments.Count == 0)
                    throw new InvalidDataException($"ONNX external-data location '{externalLocation}' escapes the repository.");
                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        if (segments.Count == 0)
            throw new InvalidDataException($"Unsafe ONNX external-data location '{externalLocation}'.");
        return string.Join('/', segments);
    }

    private static string NormalizePath(string path)
    {
        var normalized = path.Replace('\\', '/').Trim('/');
        if (normalized.Length == 0 ||
            normalized.Split('/').Any(static segment => segment is "." or ".."))
        {
            throw new InvalidDataException($"Unsafe ONNX artifact path '{path}'.");
        }

        return normalized;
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

            var payload = Array.Empty<byte>();
            switch (wireType)
            {
                case 0:
                    _ = ReadVarint(bytes, ref position);
                    break;
                case 1:
                    EnsureAvailable(bytes, position, sizeof(ulong));
                    position += sizeof(ulong);
                    break;
                case 2:
                    var length = checked((int)ReadVarint(bytes, ref position));
                    EnsureAvailable(bytes, position, length);
                    payload = bytes.Slice(position, length).ToArray();
                    position += length;
                    break;
                case 5:
                    EnsureAvailable(bytes, position, sizeof(uint));
                    position += sizeof(uint);
                    break;
                default:
                    throw new InvalidDataException($"The ONNX model uses unsupported protobuf wire type {wireType}.");
            }

            fields.Add(new(fieldNumber, wireType, bytes.Slice(fieldStart, position - fieldStart).ToArray(), payload));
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

    private static ProtoField CreateLengthDelimitedField(int fieldNumber, ReadOnlySpan<byte> payload)
    {
        using var encoded = new MemoryStream(payload.Length + 8);
        WriteVarint(encoded, checked(((ulong)fieldNumber << 3) | 2));
        WriteVarint(encoded, (ulong)payload.Length);
        encoded.Write(payload);
        return new(fieldNumber, 2, encoded.ToArray(), payload.ToArray());
    }

    private static byte[] EncodeFields(IEnumerable<ProtoField> fields)
    {
        using var encoded = new MemoryStream();
        foreach (var field in fields)
            encoded.Write(field.Encoded);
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

    private static void WriteAtomically(string path, byte[] contents)
    {
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temporaryPath, contents);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private sealed record ProtoField(int Number, int WireType, byte[] Encoded, byte[] Payload);
}
