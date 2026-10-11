# Rldc.Inference.Ollama

Use `Rldc.Inference.Ollama` when an application needs Rldc conversational
inference through a local Ollama server without the ONNX Runtime and tokenizer
dependencies used by `Rldc.Inference`.

The package registers only the conversational `IInferenceProvider` and
`IOllamaModelCatalog`. It does not register Rldc decision routing or require an
ONNX model:

```csharp
using Rldc.Inference.Ollama.Extensions;

services.AddRldcOllamaChat(options =>
{
    options.Endpoint = new Uri("http://localhost:11434/");
    options.DefaultModel = "qwen2.5:latest";
});
```

The Ollama server and selected model must be available separately. The model
may also be supplied on each `InferenceRequest`.

`Rldc.Inference` continues to expose the existing `AddRldcOllama` registration
for compatibility. New chat-only applications can reference this package
directly and use `AddRldcOllamaChat`.
