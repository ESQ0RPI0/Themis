# Rldc.Inference

`Rldc.Inference` validates prepared ONNX bundles, runs typed inference, and
provides the built-in ONNX model packer.

Set `RLDC_MODEL_PATH` to an absolute model-data directory before using the
default Rldc composition root. Hugging Face credentials are read only from
`HF_TOKEN`; downloaded bundles are cached beneath `RLDC_MODEL_PATH`.

## Runtime memory

`OnnxDecisionInferenceProvider` owns its ONNX session and artifact bundle and
loads only the tokenizer required by the bundle contract. Dispose the provider
when it is no longer needed. ONNX Runtime allocates native memory, so the
managed heap alone does not describe inference memory use; compare process
private bytes and working set with managed heap measurements.
