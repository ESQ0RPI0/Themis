using System.Buffers.Binary;
using System.Text;

namespace Themis.Tests.Inference.Onnx;

/// <summary>Builds minimal valid ONNX protobuf graphs and tokenizer JSON fixtures for unit tests.</summary>
internal static class SyntheticOnnxModelBuilder
{
    internal const int TensorFloat = 1;
    internal const int TensorInt64 = 7;
    internal const int TensorBool = 9;
    internal const int TensorFloat16 = 10;
    internal const int TensorBFloat16 = 16;

    /// <summary>Creates a valid Hugging Face BPE tokenizer JSON with RLCD special tokens.</summary>
    internal static string CreateRlcdTokenizerJson()
    {
        var vocabEntries = new List<string>
        {
            "\"[PAD]\": 0",
            "\"[CLS]\": 1",
            "\"[SEP]\": 2",
            "\"[MASK]\": 3"
        };
        var nextId = 4;
        for (var ch = 32; ch < 127; ch++)
        {
            var token = ((char)ch).ToString();
            var escaped = token switch
            {
                "\\" => "\\\\",
                "\"" => "\\\"",
                _ => token
            };
            vocabEntries.Add($"\"{escaped}\": {nextId++}");
        }

        vocabEntries.Add($"\"\\n\": {nextId++}");
        return $$"""
        {
          "version": "1.0",
          "added_tokens": [
            {"id": 0, "content": "[PAD]", "special": true},
            {"id": 1, "content": "[CLS]", "special": true},
            {"id": 2, "content": "[SEP]", "special": true},
            {"id": 3, "content": "[MASK]", "special": true}
          ],
          "model": {
            "type": "BPE",
            "vocab": { {{string.Join(", ", vocabEntries)}} },
            "merges": []
          }
        }
        """;
    }

    /// <summary>Creates a runnable ONNX model whose outputs are constant float tensors.</summary>
    internal static byte[] CreateConstantOutputsModel(
        IReadOnlyList<(string Name, int ElementType, long[] Dims)> inputs,
        IReadOnlyList<(string Name, long[] Dims, float[] Values)> outputs)
    {
        var graphParts = new List<byte[]>();

        foreach (var (name, dims, values) in outputs)
        {
            var initializerName = $"{name}_const";
            graphParts.Add(EncodeLengthDelimited(5, EncodeFloatTensor(initializerName, dims, values)));
            graphParts.Add(EncodeLengthDelimited(1, EncodeNode("Identity", [initializerName], [name])));
        }

        graphParts.Add(EncodeLengthDelimited(2, Encoding.UTF8.GetBytes("synthetic_graph")));

        foreach (var (name, elementType, dims) in inputs)
            graphParts.Add(EncodeLengthDelimited(11, EncodeValueInfo(name, elementType, dims)));

        foreach (var (name, dims, _) in outputs)
            graphParts.Add(EncodeLengthDelimited(12, EncodeValueInfo(name, TensorFloat, dims)));

        return EncodeModelProto(EncodeFields([.. graphParts]));
    }

    /// <summary>Creates a runnable RLCD ONNX model with standard RLCD inputs and constant outputs.</summary>
    internal static byte[] CreateRlcdModel(
        int batchSize = 1,
        int sequenceLength = 32,
        int maxOptions = 4,
        float[]? decisionLogits = null,
        float[]? actionLogits = null,
        string decisionOutputName = "logits",
        string actionOutputName = "act_logits",
        bool dynamicBatch = false)
    {
        long batchDim = dynamicBatch ? -1 : batchSize;
        var resolvedDecision = decisionLogits ?? Enumerable.Range(0, batchSize * maxOptions)
            .Select(static index => (float)(index % 4) * 0.5f)
            .ToArray();
        var resolvedAction = actionLogits ?? Enumerable.Range(0, batchSize * 2)
            .Select(static index => index % 2 == 0 ? 1.5f : 0.2f)
            .ToArray();

        return CreateConstantOutputsModel(
            [
                ("input_ids", TensorInt64, [batchDim, sequenceLength]),
                ("attention_mask", TensorInt64, [batchDim, sequenceLength]),
                ("marker_pos", TensorInt64, [batchDim, maxOptions]),
                ("marker_mask", TensorBool, [batchDim, maxOptions]),
                ("qtype", TensorInt64, [batchDim])
            ],
            [
                (decisionOutputName, [batchSize, maxOptions], resolvedDecision),
                (actionOutputName, [batchSize, 2], resolvedAction)
            ]);
    }

    /// <summary>Creates a runnable Transformers sequence-classification ONNX model.</summary>
    internal static byte[] CreateTransformersModel(
        int batchSize = 1,
        int sequenceLength = 32,
        int labelCount = 3,
        float[]? logits = null,
        bool includeTokenTypeIds = false)
    {
        var inputs = new List<(string Name, int ElementType, long[] Dims)>
        {
            ("input_ids", TensorInt64, [batchSize, sequenceLength]),
            ("attention_mask", TensorInt64, [batchSize, sequenceLength])
        };
        if (includeTokenTypeIds)
            inputs.Add(("token_type_ids", TensorInt64, [batchSize, sequenceLength]));

        var resolvedLogits = logits ?? Enumerable.Range(0, batchSize * labelCount)
            .Select(static index => (float)(index % 3) * 0.7f)
            .ToArray();

        return CreateConstantOutputsModel(
            inputs,
            [("logits", [batchSize, labelCount], resolvedLogits)]);
    }

    /// <summary>Creates a protobuf ONNX graph matching the known DirectML RLCD shape subgraph.</summary>
    internal static byte[] CreateDirectMlPatchableRlcdModel(
        bool includeAllProducers = true,
        bool includeProjectionInitializers = true,
        bool useRawDataForProjections = false,
        bool includeValueInfo = true)
    {
        var graphParts = new List<byte[]>();

        string[] producerNames = includeAllProducers
            ? ["val_59", "val_163", "val_3553"]
            : ["val_59", "val_163"];
        foreach (var outputName in producerNames)
            graphParts.Add(EncodeLengthDelimited(1, EncodeNode("Concat", ["a", "b"], [outputName])));

        graphParts.Add(EncodeLengthDelimited(2, Encoding.UTF8.GetBytes("rlcd_directml_fixture")));

        if (includeProjectionInitializers)
        {
            graphParts.Add(EncodeLengthDelimited(
                5,
                EncodeInt64Tensor("val_3764", [-1L, 1L, 3L, 1024L], useRawDataForProjections)));
            graphParts.Add(EncodeLengthDelimited(
                5,
                EncodeInt64Tensor("val_3765", [-1L, 1024L], useRawDataForProjections)));
        }

        if (includeValueInfo)
            graphParts.Add(EncodeLengthDelimited(13, EncodeValueInfo("stale_intermediate", TensorFloat, [1, 1024])));

        return EncodeModelProto(EncodeFields([.. graphParts]));
    }

    internal static byte[] EncodeModelProto(byte[] graphPayload)
    {
        var opset = EncodeFields(
            EncodeLengthDelimited(1, []),
            EncodeVarintField(2, 13));
        return EncodeFields(
            EncodeVarintField(1, 8),
            EncodeLengthDelimited(7, graphPayload),
            EncodeLengthDelimited(8, opset));
    }

    internal static byte[] EncodeNode(string opType, IReadOnlyList<string> inputs, IReadOnlyList<string> outputs)
    {
        var parts = new List<byte[]>();
        foreach (var input in inputs)
            parts.Add(EncodeLengthDelimited(1, Encoding.UTF8.GetBytes(input)));
        foreach (var output in outputs)
            parts.Add(EncodeLengthDelimited(2, Encoding.UTF8.GetBytes(output)));
        parts.Add(EncodeLengthDelimited(4, Encoding.UTF8.GetBytes(opType)));
        return EncodeFields([.. parts]);
    }

    internal static byte[] EncodeInt64Tensor(string name, long[] values, bool useRawData = false)
    {
        var parts = new List<byte[]>
        {
            EncodeVarintField(1, (ulong)values.Length),
            EncodeVarintField(2, (ulong)TensorInt64),
            EncodeLengthDelimited(8, Encoding.UTF8.GetBytes(name))
        };
        if (useRawData)
        {
            var raw = new byte[values.Length * sizeof(long)];
            for (var index = 0; index < values.Length; index++)
                BinaryPrimitives.WriteInt64LittleEndian(raw.AsSpan(index * sizeof(long), sizeof(long)), values[index]);
            parts.Add(EncodeLengthDelimited(9, raw));
        }
        else
        {
            foreach (var value in values)
                parts.Add(EncodeVarintField(7, unchecked((ulong)value)));
        }

        return EncodeFields([.. parts]);
    }

    internal static byte[] EncodeFloatTensor(string name, long[] dims, float[] values)
    {
        var parts = new List<byte[]>();
        foreach (var dim in dims)
            parts.Add(EncodeVarintField(1, unchecked((ulong)dim)));
        parts.Add(EncodeVarintField(2, (ulong)TensorFloat));
        parts.Add(EncodeLengthDelimited(8, Encoding.UTF8.GetBytes(name)));
        var raw = new byte[values.Length * sizeof(float)];
        for (var index = 0; index < values.Length; index++)
            BinaryPrimitives.WriteSingleLittleEndian(raw.AsSpan(index * sizeof(float), sizeof(float)), values[index]);
        parts.Add(EncodeLengthDelimited(9, raw));
        return EncodeFields([.. parts]);
    }

    internal static byte[] EncodeValueInfo(string name, int elementType, long[] dims)
    {
        var dimFields = new List<byte[]>();
        foreach (var dim in dims)
        {
            var dimProto = dim > 0
                ? EncodeVarintField(1, (ulong)dim)
                : EncodeLengthDelimited(2, Encoding.UTF8.GetBytes("batch_size"));
            dimFields.Add(EncodeLengthDelimited(1, dimProto));
        }

        var shapeProto = EncodeFields([.. dimFields]);
        var tensorTypeProto = EncodeFields(
            EncodeVarintField(1, (ulong)elementType),
            EncodeLengthDelimited(2, shapeProto));
        var typeProto = EncodeLengthDelimited(1, tensorTypeProto);
        return EncodeFields(
            EncodeLengthDelimited(1, Encoding.UTF8.GetBytes(name)),
            EncodeLengthDelimited(2, typeProto));
    }

    internal static byte[] EncodeFields(params byte[][] fields) =>
        fields.SelectMany(static field => field).ToArray();

    internal static byte[] EncodeLengthDelimited(int fieldNumber, byte[] payload)
    {
        using var stream = new MemoryStream();
        WriteVarint(stream, checked(((ulong)fieldNumber << 3) | 2));
        WriteVarint(stream, (ulong)payload.Length);
        stream.Write(payload);
        return stream.ToArray();
    }

    internal static byte[] EncodeVarintField(int fieldNumber, ulong value)
    {
        using var stream = new MemoryStream();
        WriteVarint(stream, checked(((ulong)fieldNumber << 3) | 0));
        WriteVarint(stream, value);
        return stream.ToArray();
    }

    private static void WriteVarint(Stream stream, ulong value)
    {
        while (value >= 0x80)
        {
            stream.WriteByte((byte)((value & 0x7f) | 0x80));
            value >>= 7;
        }

        stream.WriteByte((byte)value);
    }
}
