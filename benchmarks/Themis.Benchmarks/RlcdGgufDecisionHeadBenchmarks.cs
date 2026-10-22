using BenchmarkDotNet.Attributes;
using Themis.Inference.Gguf.Runtime;

namespace Themis.Benchmarks;

/// <summary>Measures allocation and latency for the local GGUF decision head.</summary>
[MemoryDiagnoser]
[ShortRunJob]
// BenchmarkDotNet requires benchmark classes to be inheritable for generated benchmark types.
public class RlcdGgufDecisionHeadBenchmarks
{
    private RlcdGgufDecisionHead? _head;
    private float[][] _tokenEmbeddings = [];
    private int[] _markerPositions = [];
    private string? _fixtureDirectory;

    /// <summary>Gets or sets the number of token vectors evaluated by the decision head.</summary>
    [Params(16, 64)]
    public int SequenceLength { get; set; }

    /// <summary>Creates a deterministic single-layer head fixture before measurement begins.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _fixtureDirectory = Path.Combine(
            Path.GetTempPath(),
            "Themis.Benchmarks",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_fixtureDirectory);
        var weightsPath = Path.Combine(_fixtureDirectory, "head.safetensors");
        SyntheticRlcdGgufHeadWeights.Write(weightsPath, hiddenSize: 1024);
        _head = new RlcdGgufDecisionHead(weightsPath, hiddenSize: 1024, layerCount: 1);
        _tokenEmbeddings = Enumerable.Range(0, SequenceLength)
            .Select(static token => Enumerable.Repeat((token + 1) * 0.001f, 1024).ToArray())
            .ToArray();
        _markerPositions = [SequenceLength / 4, SequenceLength * 3 / 4];
    }

    /// <summary>Releases the temporary synthetic weight bundle after measurement.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        if (_fixtureDirectory is not null && Directory.Exists(_fixtureDirectory))
            Directory.Delete(_fixtureDirectory, recursive: true);
    }

    /// <summary>Scores two option markers using the configured sequence length.</summary>
    /// <returns>The score logits produced by the decision head.</returns>
    [Benchmark]
    public float[] Score()
    {
        var head = _head;
        if (head is null)
            throw new InvalidOperationException("Benchmark setup did not create the decision head.");
        return head.Score(
            _tokenEmbeddings,
            _markerPositions,
            questionType: 0,
            CancellationToken.None);
    }
}
