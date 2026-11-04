# Decision inference integrations

## Microsoft Agent Framework

`Themis.Maf` exposes typed decisions to Microsoft.Extensions.AI and Microsoft
Agent Framework consumers. It does not implement general chat generation; use
the chat library of your choice for that operation.

Register a keyed decision client when a caller already has a typed
`DecisionRequest` serialized as one user message:

```csharp
services.AddThemisDecisionMaf(
    "decision",
    configureServices: registrations =>
        registrations.AddSingleton<IDecisionInferenceProvider, MyDecisionProvider>());

var decisionClient = serviceProvider.GetRequiredKeyedService<IChatClient>("decision");
```

The keyed client accepts a `DecisionRequest` containing `state`,
`centralQuestion`, and `questions`, with optional `model`, `task`, `lang`, and
`extras`; optional text-only System messages are preserved in
`extras.maf.systemMessages`. Its JSON result contains the original request under
`request` and the typed answer under `decision`. This connector does not
generate natural language, process conversation history, execute MAF tools, or
stream. `ChatOptions.ModelId` can override the request model.

To use an existing chat client to produce an RLCD decision, wrap it with
`AddThemisDecisionMafProxy`. The proxy supplies a question-specific JSON schema
and validates the returned probabilities before mapping them to typed answers:

```csharp
services.AddKeyedSingleton<IChatClient>("remote", (_, _) => remoteChatClient);
services.AddThemisDecisionMafProxy("remote-decision", "remote");
```

The host remains responsible for providing the general chat model and any
tool-selection loop.

To expose typed inference as a callable function for a separate generative
agent, register a model-pinned decision agent and its keyed function:

```csharp
services.AddThemisDecisionAgent(
    "risk",
    model: "decision-model",
    configureServices: registrations =>
        registrations.AddSingleton<IDecisionInferenceProvider, MyDecisionProvider>());
services.RegisterThemisAsTool("risk", "evaluate_decision", "Evaluates a structured decision request.");
```

`RegisterThemisAsTool` accepts one `requestJson` string and returns the echoed
JSON request with the typed decision. It does not create a generative MAF agent
or its tool-selection loop.

ONNX, Ollama System One, Foundry, and RLCD GGUF providers return typed decision
answers. They do not generate chat messages or tool calls. A host generative
agent can call the registered decision function when an application needs both
operations.

## Inference batching

A `DecisionRequest` represents one state and can contain multiple named
questions. Ollama System One sends those questions in one request, BPE-based
ONNX contracts batch them in one model run, and RLCD GGUF sends their token
sequences together to the llama.cpp embeddings endpoint. RLCD ONNX batches
questions only when the bundle's `rlcdModelContract.supportsQuestionBatching`
capability is enabled; it defaults to false because dynamic input dimensions
alone do not prove that the graph supports batches. The DirectML batch-size-one
override applies only when that capability is disabled.

These are same-state question batches. To evaluate separate states, use the
router batch API: it routes every request independently with bounded
concurrency, preserves result order, and reports request-specific inference
failures on each result. This API does not imply that a provider makes one
vectorized model call across those states:

```csharp
var outcomes = await router.PredictBatchAsync(requests, maxConcurrency: 4);
foreach (var outcome in outcomes)
{
    if (outcome.Error is { } error)
    {
        logger.LogError(error, "Decision request {Index} failed", outcome.Index);
        continue;
    }

    var response = outcome.Response
        ?? throw new InvalidOperationException("A successful batch item has no response.");
    ProcessDecision(response);
}
```

`maxConcurrency` defaults to `1` and must be positive. Increasing it permits
overlapping provider calls that share the configured provider/session where
supported; provider-specific limits still apply. Batch argument/routing
validation, cancellation, and shared batch-initialization failures abort the
operation. Request-specific provider failures are reported on their item
instead.
This API does not promise that separate states are fused into one model
execution: providers without a native multi-state batch path receive separate
inference calls, bounded by `maxConcurrency`.
