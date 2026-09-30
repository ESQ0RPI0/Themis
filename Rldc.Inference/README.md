# Rldc.Inference

`Rldc.Inference` validates prepared ONNX bundles, runs typed inference, and
provides the built-in ONNX model packer.

Set `RLDC_MODEL_PATH` to an absolute model-data directory before using the
default Rldc composition root. Hugging Face credentials are read only from
`HF_TOKEN`; downloaded bundles are cached beneath `RLDC_MODEL_PATH`.
