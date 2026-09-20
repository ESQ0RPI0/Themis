# Rldc

Rldc is a local-first foundation for laya-style typed decisions. Common
contains JSON contracts and deterministic utilities; Core contains routing,
orchestration, caching, and provider abstractions; Rldc is the dependency-
injection composition root; Rldc.TorchSharp provides real TorchScript and ONNX
inference. Configure a validated local model bundle through
`RldcOptions.ModelBundlePath`, or configure
`RldcOptions.HuggingFaceRepositoryId` and `HuggingFaceRevision` to download a
converted bundle lazily into the local cache.
