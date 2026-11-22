using Microsoft.ML.OnnxRuntime;

namespace Themis.Inference.Providers;

/// <summary>Executes ONNX runs using the session's selected execution-provider policy.</summary>
public interface IOnnxInferenceSessionRunner
{
    /// <summary>Runs a session and collects its named outputs.</summary>
    /// <param name="session">ONNX session to execute.</param>
    /// <param name="inputs">Named ONNX input values.</param>
    /// <param name="cancellationToken">Token used to cancel the run.</param>
    /// <returns>The named ONNX outputs; the caller owns and must dispose them.</returns>
    Task<IDisposableReadOnlyCollection<DisposableNamedOnnxValue>> RunAndCollectAsync(
        InferenceSession session,
        IReadOnlyCollection<NamedOnnxValue> inputs,
        CancellationToken cancellationToken);

    /// <summary>Runs a session into caller-owned ONNX input and output values.</summary>
    /// <param name="session">ONNX session to execute.</param>
    /// <param name="inputNames">Names of the input values.</param>
    /// <param name="inputValues">Input values consumed by the session.</param>
    /// <param name="outputNames">Names of the requested outputs.</param>
    /// <param name="outputValues">Preallocated output values populated by the session.</param>
    /// <param name="cancellationToken">Token used to cancel the run.</param>
    /// <returns>A task that completes when all output values have been populated.</returns>
    Task RunIntoOutputValuesAsync(
        InferenceSession session,
        IReadOnlyCollection<string> inputNames,
        IReadOnlyCollection<OrtValue> inputValues,
        IReadOnlyCollection<string> outputNames,
        IReadOnlyCollection<OrtValue> outputValues,
        CancellationToken cancellationToken);
}
