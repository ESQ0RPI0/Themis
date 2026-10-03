# Rldc.Inference

`Rldc.Inference` validates prepared ONNX bundles, runs typed inference,
provides the built-in ONNX model packer, and includes the Ollama conversational
provider.

The package targets `net10.0` and provides the default ONNX Runtime path.
Windows applications can add the optional `Rldc.Inference.WinML` package and
call `AddRldcWinML()` from `Rldc.Inference.Extensions` to enable Windows ML
execution-provider discovery.

The Rldc composition root's `AddRldcOllama()` method registers an
`IInferenceProvider` for a running local Ollama server and an
`IOllamaModelCatalog` for discovering its available models. Configure its
endpoint and optional default model through `OllamaOptions`; this does not
replace ONNX decision inference.

## Inference contracts

`OnnxDecisionInferenceProvider` dispatches by the contract declared in the
bundle manifest. Transformers sequence classification is an ONNX contract, not
a separate runtime: it shares the provider's session, BPE input preparation,
and answer mapping, while using the contract's single logits output. Keeping
that route in a private method separates contract-specific work without
duplicating service registration or native-session ownership.

Set `RLDC_MODEL_PATH` to an absolute model-data directory before using the
default Rldc composition root. Hugging Face credentials are read only from
`HF_TOKEN`; downloaded bundles are cached beneath `RLDC_MODEL_PATH`.

## Runtime memory

`OnnxDecisionInferenceProvider` owns its ONNX session and artifact bundle and
loads only the tokenizer required by the bundle contract. Dispose the provider
when it is no longer needed. ONNX Runtime allocates native memory, so the
managed heap alone does not describe inference memory use; compare process
private bytes and working set with managed heap measurements.
