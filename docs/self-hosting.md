# Self-Hosting and Model Adaptation

Themis separates your typed C# decision contract (`Choice`, `Score`, `Noul`) from how a model is hosted and executed. You can run local bundles in-process or connect to your own self-hosted inference servers without changing application schemas or router code.

## Choosing an extension seam

Pick the narrowest seam that matches your model runtime:

| Hosting path | When to use it | Extension seam |
|---|---|---|
| **Local ONNX bundle** | Exported encoder, RLCD, or causal-LM ONNX models running in-process on CPU/GPU/NPU | Register `IOnnxDecisionContractFactory` via `AddThemisOnnxDecisionContractFactory<TFactory>()` |
| **Local GGUF bundle** | Quantized GGUF backbones (with an embeddings server + local head, or a custom GGUF runtime) | Register `IRlcdGgufDecisionContractFactory` via `AddThemisRlcdGgufDecisionContractFactory<TFactory>()` |
| **Self-hosted HTTP server** | Decision models served over HTTP (SGLang, vLLM, OneJev, Ollama, or custom Python/C++ servers) | Use `AddThemisSystemOneDecisionInference(...)` with `AddRequestCustomizer` / `AddResponseCustomizer`, or implement `IRemoteDecisionHttpProtocol` with `AddThemisRemoteHttpDecisionInference(...)` |
| **Custom non-ONNX runtime** | Dedicated native SDK, RPC, or proprietary backend | Implement `IDecisionInferenceProvider` and register with `AddThemisDecisionRouter(...)` |

## Evaluating adaptability across Hugging Face decision-model archetypes

To verify that Themis's internal modularity adapts to real-world open models without modifying public contracts, we evaluated five diverse archetypes sampled from Hugging Face's `decision-model` catalog:

| Archetype | Representative Hugging Face models | Adaptation path in Themis | Notes & boundaries |
|---|---|---|---|
| **Shared-prefix HTTP decision server** | `baselabs/joey-1`, `nvidia/NVIDIA-Nemotron-3.5-Decision-8B-BF16` | `Themis.Inference.Remote.SystemOne` + `AddRequestCustomizer` | Works out of the box; request customizers cleanly pass server-specific options (such as accuracy vs. throughput attention layouts). |
| **Compact multi-head encoder classifier** | `fastino/GLiNER2.5-Decide` | `IOnnxDecisionContractFactory` + `IOnnxDecisionContractHandler` | Runs multiple label heads in a single ONNX forward pass through the shared `IOnnxInferenceSessionRunner` while keeping execution-provider policies intact. |
| **Causal-LM option log-prob scorer** | `sKT-Ai-Labs/Speed-2-Decider-Pro` | `IOnnxDecisionContractFactory` (rank-3 logits `[batch, seq_len, vocab]`) or custom `IRlcdGgufDecisionContractFactory` | Internal `OnnxTensorOutputReader` supports rank-2 and rank-3 `float32`/`float16`/`bfloat16` outputs; custom GGUF factories can declare non-embedding runtimes while preserving manifest SHA-256 and path integrity checks. |
| **Multimodal & extended-task decision models** | `sensenova/SenseNova-Decision-4B` (+ GGUF with `mmproj`), `vllm-sr/mobius-1` | `Themis.Inference.Remote.SystemOne` / `Remote.Http` for core `Choice`, `Score`, and `Noul` | Core typed decisions map directly; auxiliary signals can be attached to `DecisionAnswer.Extras`. Non-core tasks (`bbox`, `temporal_grounding`, `span`, `extract`) and raw video/image inputs stay outside the three-type core contract. |

## Reference examples in the test suite

See the model-independent reference implementations in `tests/Themis.Tests/Inference/Providers/`:

- `HuggingFaceModelArchetypeContractTests.cs` — multi-head encoder ONNX, rank-3 causal-LM option log-prob ONNX, customized System One HTTP, and custom GGUF runtime manifest validation.
- `Examples/VelaRender31OnnxDecisionContractHandlerExample.cs` and `Examples/VonOnnxDecisionContractHandlerExample.cs` — custom token-marker ONNX contracts.
