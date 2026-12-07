# Themis.Maf

`Themis.Maf` bridges Themis' typed decision inference into **Microsoft.Extensions.AI** (`IChatClient`, `AIFunction`) and **Microsoft Agent Framework (MAF)** workflows on .NET 10. It does not provide general chat generation — use a separate chat provider for conversational text.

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

If you already have a host-registered `IChatClient` and want to constrain it to validated Themis decision outputs, wrap it under a new key with `AddThemisDecisionMafProxySecure`:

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
- **`AddThemisDecisionMafProxy` (legacy)**: keeps request-owned `extras.maf.systemMessages` as instructions; do not expose to untrusted callers.
- The underlying `IChatClient` must support structured JSON output; Themis still validates every returned probability and answer regardless.

## License

Themis adapter code is licensed under MIT (included in the NuGet package). `Microsoft.Extensions.AI` and external providers keep their own license terms.
