using System.Text;
using Themis.Inference.Onnx;

namespace Themis.Tests;

[TestClass]
public sealed class OnnxExternalDataPathRewriterTests
{
    [TestMethod]
    public void RewriteLocations_WhenModelIsFlattened_RewritesExternalDataLocation()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var modelPath = Path.Combine(directory, "model.onnx");
            File.WriteAllBytes(modelPath, CreateModel("../weights/shard.bin"));
            var pathMap = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["onnx/weights/shard.bin"] = "shard.bin"
            };

            var sourcePaths = OnnxExternalDataPathRewriter.GetExternalDataSourcePaths(
                modelPath,
                "onnx/sub/model.onnx");
            OnnxExternalDataPathRewriter.RewriteLocations(
                modelPath,
                "onnx/sub/model.onnx",
                pathMap);
            var rewritten = Encoding.UTF8.GetString(File.ReadAllBytes(modelPath));

            CollectionAssert.AreEqual(new[] { "onnx/weights/shard.bin" }, sourcePaths.ToArray());
            StringAssert.Contains(rewritten, "shard.bin");
            Assert.IsFalse(rewritten.Contains("../weights/shard.bin", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void GetExternalDataSourcePaths_WhenLocationEscapesRepository_ThrowsInvalidDataException()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var modelPath = Path.Combine(directory, "model.onnx");
            File.WriteAllBytes(modelPath, CreateModel("../../escape.bin"));

            Assert.ThrowsExactly<InvalidDataException>(() =>
                OnnxExternalDataPathRewriter.GetExternalDataSourcePaths(modelPath, "model.onnx"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static byte[] CreateModel(string externalDataLocation)
    {
        var entry = EncodeFields(
            EncodeLengthDelimited(1, Encoding.UTF8.GetBytes("location")),
            EncodeLengthDelimited(2, Encoding.UTF8.GetBytes(externalDataLocation)));
        var tensor = EncodeLengthDelimited(13, entry);
        var graph = EncodeLengthDelimited(5, tensor);
        return EncodeLengthDelimited(7, graph);
    }

    private static byte[] EncodeFields(params byte[][] fields) => fields.SelectMany(static field => field).ToArray();

    private static byte[] EncodeLengthDelimited(int fieldNumber, byte[] payload)
    {
        using var stream = new MemoryStream();
        WriteVarint(stream, checked(((ulong)fieldNumber << 3) | 2));
        WriteVarint(stream, (ulong)payload.Length);
        stream.Write(payload);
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

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
