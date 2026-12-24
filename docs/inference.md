# Decision inference integrations

## Microsoft Agent Framework

`Themis.Maf` exposes typed decisions to Microsoft.Extensions.AI and Microsoft
Agent Framework consumers. It does not implement general chat generation; use
the chat library of your choice for that operation.

Register a native `AIAgent` when the MAF host expects an agent object rather
than an `IChatClient`:

```csharp
using Microsoft.Agents.AI;
using Themis.Maf.Extensions;

services.AddThemisDecisionAIAgent(
    "decision-agent",
    model: "decision-model",
    configureServices: registrations =>
        registrations.AddSingleton<IDecisionInferenceProvider, MyDecisionProvider>());

var agent = serviceProvider.GetRequiredKeyedService<AIAgent>("decision-agent");
var response = await agent.RunAsync(requestJson);
```

The agent accepts one user message containing a JSON `DecisionRequest` and
returns the same `{ "request": ..., "decision": ... }` JSON result as the
keyed decision client. It uses the existing typed Themis agent/provider path;
it does not add a provider, generate conversational text, accept system
messages or history, execute tools, or support `AgentRunOptions`. Streaming
executes one decision and emits the complete result in a single update. This
registration is keyed separately by service type, so the `AIAgent`,
`IChatClient`, and `AIFunction` integrations can coexist under the same key.

Microsoft.Extensions.AI 11.1.0 also introduced an experimental
(`MEAI001`) `IDecisionClient` and typed Decisions APIs
([dotnet/extensions#7795](https://github.com/dotnet/extensions/pull/7795),
[dotnet/extensions#7796](https://github.com/dotnet/extensions/pull/7796)).
This is a distinct MEAI contract, not the MAF `AIAgent` interface. `Themis.Maf`
does not currently implement it. Re-check the official API status and provider
support before proposing an opt-in adapter; preserve the existing registration
choices and explicitly map differences in request, extras, answer, and
validation semantics.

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
services.AddThemisDecisionMafProxySecure(
    "remote-decision",
    "remote",
    configureProxy: options =>
        options.TrustedSystemInstructions =
            ["Use the host-approved decision policy."]);
```

The secure proxy removes `extras.maf.systemMessages` from the model-bound user
request, rejects caller-provided System messages, and accepts instructions only
from trusted registration configuration. The
legacy `AddThemisDecisionMafProxy` registration remains available for
compatibility; do not expose it to untrusted decision-request authors. The host
remains responsible for providing the general chat model and any tool-selection
loop.

`DecisionRequest.Validate()` and `QuestionDefinition.Validate()` are additive
entry points for validating `init` replacements, `with` expressions, and
deserialized values explicitly. `DecisionRequest.ValidateEnvelope()` validates
provider-neutral values without imposing a particular model's criteria shape.
Built-in provider and transport boundaries use the envelope check, while shared
typed provider pipelines invoke complete canonical validation. Custom providers
can select either level without changing the router's extensibility contract.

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

## Hand-written typed schemas

For a fixed application-owned question set, implement
`IDecisionSchema<TSelf, TInput>` and call
`PredictSchemaAsync<TSchema, TInput>`. The input type is serialized inside
Themis, while the schema declares question definitions and maps the existing
`DecisionResponse`. This is a typed facade over the current router contract;
it adds no source generator or wire format. Pass
`DecisionSchemaContext<TInput>` to set model, provider key, task, language, and
optional extras. Runtime-defined question sets can continue to use
`DecisionRequest` directly. See the [Themis.Core guide](../src/Themis.Core/README.md).

Routing currently supports automatic model selection plus explicit model and
keyed-provider selection through `DecisionRequest` and `RouteRequest`.
`ThemisDecisionRouter.Route` and `RouteRouted` expose the selected routing
metadata for inspection. Custom route-selector implementations are not yet a
public extension point; the internal resolver remains free to evolve until a
concrete custom-policy contract is needed.

## Confidence-based escalation

Register the underlying providers with keys and compose them using
`AddThemisConfidenceEscalationProvider`; route selected requests to the new key.
Its implementation is internal, while the options and registration API are
the supported configuration surface. Hosts supply measured thresholds per
question, the escalation model, maximum provider hops, and concurrency bounds.
Only successful answers below a configured threshold are escalated; provider
failures, missing answers, and cancellation propagate without being treated as
uncertainty. An optional timeout and rolling per-minute rate bound are
available. The response and request wire contracts are unchanged, and a
human-review decision remains the host's responsibility.

## Provider lifecycle

Register lifecycle-controlled providers with
`AddThemisDecisionProviderLifecycle` or
`AddThemisKeyedDecisionProviderLifecycle`, then use the public
`IDecisionProviderLifecycle` host-control interface. First-use, startup, and
explicit initialization are supported. Retirement blocks new calls, waits for
current calls to finish, then disposes the owned provider and releases its
reference. Hosts must stop accepting work before retirement and dispose the
lifecycle during shutdown. This does not guarantee immediate release of native
model memory; that depends on the runtime and should be measured on the target
provider.

For provider lifecycle, routing, or inference failures, include the
package/provider and the relevant logs described in the
[support-report checklist](support-reporting.md).
