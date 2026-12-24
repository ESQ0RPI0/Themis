# Themis.Maf

`Themis.Maf` exposes Themis' typed decision inference through **Microsoft.Extensions.AI** (`IChatClient`, `AIFunction`) and the native **Microsoft Agent Framework (MAF)** `AIAgent` contract on .NET 10. 
Remember: It is a RLCD does not provide general chat generation — use a separate chat provider for conversational text.

The native integration uses `Microsoft.Agents.AI.Abstractions` 1.29.0 and `Microsoft.Extensions.AI.Abstractions` 11.1.0. The .NET target remains `net10.0`; the Microsoft.Extensions.AI dependency is upgraded from 10.11.0 to 11.1.0 to satisfy the Agent Framework contract. 
Microsoft.Extensions.AI 11 defines its own `DecisionRequest` and `DecisionResponse` types, so use an alias or fully qualified Themis request/response names in code that imports both namespaces.

## Exposing a decision provider as an `IChatClient`

When an agent sends a JSON-serialized `DecisionRequest` (`state`, `centralQuestion`, `questions`, plus optional `model`, `task`, `lang`, `extras`) as a single user message, register a keyed decision client:

```csharp
services.AddThemisDecisionMaf(
    "decision",
    configureServices: registrations =>
        registrations.AddSingleton<IDecisionInferenceProvider, MyDecisionProvider>());

var client = serviceProvider.GetRequiredKeyedService<IChatClient>("decision");
```

- Optional text-only `System` messages are appended to `extras.maf.systemMessages`.
- `ChatOptions.ModelId` overrides the request's model when set.
- Responses return JSON with `{ "request": ..., "decision": ... }`.
- Streaming, multi-turn history, and tool execution are intentionally unsupported and fail explicitly.

For a non-ONNX provider (such as Ollama), use `AddThemisDecisionMafWithProvider` to skip registering default ONNX runtime services:

```csharp
services.AddThemisDecisionMafWithProvider(
    "ollama-decisions",
    new DecisionRouterOptions("nimble") { RouteUnspecifiedRequestsToDefaultModel = true },
    providerKey: "ollama",
    configureServices: registrations =>
        registrations.AddThemisOllamaSystemOneDecisionInference(
            "ollama",
            options => options.Endpoint = new Uri("http://localhost:11434/")));
```

## Exposing typed decisions as a native `AIAgent`

Use the native MAF contract when the host expects an `AIAgent` rather than an `IChatClient`. The agent reuses Themis' existing typed decision registration and accepts the same single-message JSON `DecisionRequest`:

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

The response text uses the same `{ "request": ..., "decision": ... }` JSON shape as the keyed `IChatClient`. This adapter does not generate conversational text, accept system messages or conversation history, select tools, or support `AgentRunOptions`. Streaming performs the decision once and emits one complete result; it does not stream partial inference output.

This registration is additive and uses a keyed `AIAgent`; it does not replace the `IChatClient`, `AIFunction`, or proxy registrations. Use `RegisterThemisAsTool` when a separate generative agent should call typed decision inference as a function. Foundry hosting remains a host responsibility; use `Themis.Inference.Foundry` as the typed provider when decisions should run in Foundry.

### Future decision-client interoperability

As of 2026-12-13, Microsoft.Extensions.AI 11.1.0 includes Microsoft's provider-neutral `IDecisionClient` and typed Decisions APIs, introduced by [dotnet/extensions#7795](https://github.com/dotnet/extensions/pull/7795) and [dotnet/extensions#7796](https://github.com/dotnet/extensions/pull/7796). These APIs are experimental (`MEAI001`) so support will depends on whether Microsoft stabilizes it.

`Themis.Maf` currently exposes its Themis-owned typed decision path through `AIAgent`, `IChatClient`, and `AIFunction`; it does not implement Microsoft's `IDecisionClient`.

## Exposing Themis as an `AIFunction` tool

Want a generative MAF agent to call Themis as a structured tool?

```csharp
services.AddThemisDecisionAgent(
    "risk",
    model: "decision-model",
    configureServices: registrations =>
        registrations.AddSingleton<IDecisionInferenceProvider, MyDecisionProvider>());
services.RegisterThemisAsTool("risk", "evaluate_decision", "Evaluates a structured decision request.");

var decisionTool = serviceProvider.GetRequiredKeyedService<AIFunction>("risk");
```

The tool accepts a `requestJson` string matching `DecisionRequest` and returns the echoed request alongside the typed `DecisionResponse`.

## Constraining an existing `IChatClient`

If you already have a host-registered `IChatClient`, you sure that it works with 'decisions' and want to constrain it to validated Themis-supported decision outputs, wrap it under a new key with `AddThemisDecisionMafProxySecure`:

```csharp
services.AddKeyedSingleton<IChatClient>("remote", (_, _) => remoteChatClient);
services.AddThemisDecisionMafProxySecure(
    "remote-decision",
    "remote",
    configureProxy: options =>
        options.TrustedSystemInstructions = ["Use the host-approved decision policy."]);

var decisionClient = serviceProvider.GetRequiredKeyedService<IChatClient>("remote-decision");
```

- **`AddThemisDecisionMafProxySecure` (recommended)**: strips `extras.maf.systemMessages`, rejects caller-supplied system messages, and forwards only `TrustedSystemInstructions`. Use this whenever inputs come from users, tools, or retrieved data.
- **`AddThemisDecisionMafProxy` (if you are edgy)**: keeps request-owned `extras.maf.systemMessages` as instructions; do not expose to untrusted callers.
- The underlying `IChatClient` must support structured JSON output; Themis still validates every returned probability and answer regardless.

## License

Themis adapter code is licensed under MIT (included in the NuGet package). `Microsoft.Extensions.AI` and external providers keep their own license terms.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).
