# Themis.Maf

Use `Themis.Maf` when an application already uses Microsoft Agent Framework or
`Microsoft.Extensions.AI` and wants to connect that flow to Themis. It adapts
conversational inference through `IInferenceProvider`, and separately exposes
typed decision inference through an opt-in keyed `IChatClient` and keyed MAF
function.

The package targets .NET 10. `AddThemisMaf` registers Themis services and the
adapter; provide a conversational inference provider and its model separately.
The separate `Themis.Inference.Ollama` package implements chat without its own
ONNX Runtime or tokenizer dependency. The legacy `Themis.Maf` registration still
depends on `Themis` to preserve existing `AddThemisMaf` behavior.

```csharp
services.AddThemisMaf(
    configure: maf =>
    {
        maf.Model = "chat-model";
        maf.Temperature = 0.2;
        maf.MaxOutputTokens = 512;
        maf.TopP = 0.9;
        maf.EnableToolCalls = true;
        maf.EnableStructuredOutput = true;
        maf.EnableStreaming = true;
    },
    configureServices: registrations =>
        registrations.AddSingleton<IInferenceProvider, MyConversationalProvider>());
```

The package registers `IChatClient`, `IThemisMafProvider`, and
`ThemisMafAgentFactory`. The provider abstraction keeps the adapter independent
from a specific remote chat vendor; applications can replace
`IThemisMafProvider` or `IChatClient` through `configureServices`. The MAF
options supply default generation settings; per-request `ChatOptions.ModelId`,
temperature, maximum output tokens, top-p, stop sequences, and seed take
precedence. `IInferenceProvider` must be registered for conversational
inference, while Themis options and other service implementations can be
configured through the same registration call.
Tool calls, JSON response formats, and true provider streaming are disabled by
default. Enable them explicitly with the corresponding `ThemisMafOptions`
properties; the Ollama provider supports these capabilities. Unsupported
content or provider capabilities fail with an informative
`NotSupportedException` rather than being ignored. The adapter also forwards
frequency and presence penalties to providers that support them; Ollama reports
them as unsupported because its chat API does not provide equivalent controls.
Non-streaming token usage maps to `ChatResponse.Usage`; streamed usage is
available on the final update through the `rldc.usage` additional property.
This adapter targets conversational inference through `IInferenceProvider`;
typed decision inference uses the separate `IDecisionInferenceProvider`
contract. It is available through the explicit decision registrations below and
does not replace the conversational client.

## Decision inference

Register a keyed decision-backed `IChatClient` when the caller already has a
`DecisionRequest` serialized as the text of one MAF user message:

```csharp
services.AddThemisDecisionMaf(
    "decision",
    configureServices: registrations =>
        registrations.AddSingleton<IDecisionInferenceProvider, MyDecisionProvider>());

var client = serviceProvider.GetRequiredKeyedService<IChatClient>("decision");
```

The JSON object must contain `state`, `centralQuestion`, and `questions`; it may
also contain `model`, `task`, `lang`, and `extras`. Optional text-only System
message text is added, in order, to `extras.maf.systemMessages`; existing extras
are preserved, and an existing `maf.systemMessages` array is extended. The
response message is JSON with the original user request value in `request` and
the typed `DecisionResponse` in `decision`.
`ChatOptions.ModelId` overrides the request's model when set; otherwise Themis
routing uses the request fields.

This connector accepts exactly one user text message and optional text-only
System messages per call. It does not generate natural language, interpret
conversation history, execute MAF tools, or stream. Unsupported message shapes,
tool/generation options, and streaming fail explicitly. Use the keyed
decision-agent helper to expose typed inference as an executable function to a
separate generative MAF agent:

```csharp
services.AddThemisDecisionAgent(
    "risk",
    model: "decision-model",
    configureServices: registrations =>
        registrations.AddSingleton<IDecisionInferenceProvider, MyDecisionProvider>());
services.RegisterThemisAsTool("risk", "evaluate_decision", "Evaluates a structured decision request.");

var decisionTool = serviceProvider.GetRequiredKeyedService<AIFunction>("risk");
```

`RegisterThemisAsTool` takes a JSON string argument named `requestJson`, which
must use the same decision-request shape. The resulting function returns the
echoed request and typed decision response. This tool does not itself provide
a generative agent or perform the outer agent's tool-selection loop.

## Constraining a host chat client

When an application already has a `Microsoft.Extensions.AI.IChatClient`, keep
that client registered under its own key and add an opt-in Maf proxy under a
different key:

```csharp
services.AddKeyedSingleton<IChatClient>("remote", (_, _) => remoteChatClient);
services.AddThemisDecisionMafProxy("remote-decision", "remote");

var decisionClient = serviceProvider
    .GetRequiredKeyedService<IChatClient>("remote-decision");
```

The proxy invokes the registered client, but only accepts the same single-user
JSON `DecisionRequest` contract as the keyed decision client. It supplies a
question-specific JSON Schema response format, maps validated probability
output to typed Choice, Score, and Noul answers, and returns the original
request with a `DecisionResponse` in the `decision` field. The proxy rejects
invalid requests or output, unsupported generation options, and streaming.
The underlying chat client must support structured JSON responses; output is
validated even when a client does not enforce the supplied schema. The proxy
does not replace the host's original client or the `IInferenceProvider`-based
conversational adapter.

Use the factory's callback to configure the chat-backed agent:

```csharp
var agent = serviceProvider
    .GetRequiredService<ThemisMafAgentFactory>()
    .Create(static _ => { });
```

Typed application-input mapping is provided by the separate `Themis.Engine`
project; see the root README for its attributes, runtime criteria, and keyed
mapping examples.

## License

Themis' adapter code is licensed under MIT, and the NuGet package includes the
Themis license text. Its Microsoft Agent Framework and `Microsoft.Extensions.AI`
dependencies retain their own terms; model assets and providers are also
separately licensed.
