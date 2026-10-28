# Themis.Inference.CoreML

`Themis.Inference.CoreML` is an optional prototype that selects ONNX Runtime's
Core ML execution provider for local typed-decision inference. It targets
`net10.0`; the initial deployment assumption is a macOS 12+ Apple Silicon
consumer published for `osx-arm64`. Neural Engine device selection requires
macOS 13+; ONNX Runtime may expose only the GPU on earlier systems. No Apple
framework is referenced by this managed package, and no Core ML native runtime
is bundled.

Register it alongside `AddThemis`:

```csharp
services.AddThemis(options => options.Model = "apple-model");
services.AddThemisCoreML();
```

The default configuration requires `CoreMLExecutionProvider` and an
accelerator. When ONNX Runtime exposes a Neural Engine device, the selection
policy prefers it; otherwise it selects the GPU. Session options match
`MLComputeUnits` to the selected device (`CPUAndNeuralEngine` or `CPUAndGPU`).
This does not guarantee that any particular model node runs on the accelerator;
ONNX Runtime may partition unsupported nodes to CPU.

The host must load an ONNX Runtime native library built with Core ML support
(`--use_coreml`) and compatible with the managed ONNX Runtime version resolved
by Themis. The stock .NET package's Core ML availability is not assumed, and
the prototype does not replace or redistribute the host's native runtime.
When Core ML is explicitly required, initialization rejects non-macOS or
non-arm64 hosts and reports when the loaded runtime does not expose the Core ML
provider. A caller-provided `InferenceRuntimeConfiguration` is preserved.

Package restore, build, and package creation are validated in CI. The package
is published with a `-preview` NuGet version as a prototype. There is no
Apple-hosted consumer, signing/notarization, native-runtime asset, model-shape,
or hardware-profile validation yet, and preview publication does not establish
Apple platform or model support.

References:

- [ONNX Runtime Core ML execution provider](https://onnxruntime.ai/docs/execution-providers/CoreML-ExecutionProvider.html)
- [ONNX Runtime macOS build guidance](https://onnxruntime.ai/docs/build/inferencing.html#macos)
