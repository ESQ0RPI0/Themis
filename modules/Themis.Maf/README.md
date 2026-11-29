# Themis.Maf

`Themis.Maf` adapts typed Themis decision inference to Microsoft.Extensions.AI
and Microsoft Agent Framework integrations. It does not implement general chat
generation; use a separate provider package for conversational tasks.

The package targets .NET 10. Its keyed decision client and function helpers
route `DecisionRequest` values to `IDecisionInferenceProvider`.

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

For a non-ONNX decision provider, use `AddThemisDecisionMafWithProvider`.
It registers the decision router and JSON services without registering the
default ONNX provider, model packers, or model artifact services. The provider
can be registered under a key and selected for this MAF client:

```csharp
services.AddThemisDecisionMafWithProvider(
    "ollama-decisions",
    new DecisionRouterOptions("nimble")
    {
        RouteUnspecifiedRequestsToDefaultModel = true
    },
    providerKey: "ollama",
    configureServices: registrations =>
        registrations.AddThemisOllamaSystemOneDecisionInference(
            "ollama",
            options => options.Endpoint = new Uri("http://localhost:11434/")));
```

Pass the model identifier in `ChatOptions.ModelId` or the decision request,
or configure a real provider default as above. `AddThemisDecisionMaf` remains
the default ONNX convenience composition. The `Themis.Maf` package still
references `Themis` for that existing API, so this composition avoids ONNX
service registration but does not remove transitive ONNX package dependencies.

## Constraining a host chat client

When an application already has a `Microsoft.Extensions.AI.IChatClient`, keep
that client registered under its own key and add an opt-in Maf proxy under a
different key:

```csharp
services.AddKeyedSingleton<IChatClient>("remote", (_, _) => remoteChatClient);
services.AddThemisDecisionMafProxySecure(
    "remote-decision",
    "remote",
    configureProxy: options =>
        options.TrustedSystemInstructions =
            ["Use the host-approved decision policy."]);

var decisionClient = serviceProvider
    .GetRequiredKeyedService<IChatClient>("remote-decision");
```

`AddThemisDecisionMafProxySecure` treats the complete decision request, including
`extras.maf.systemMessages`, as untrusted data and removes that reserved field
before sending the user message to the model. Caller-supplied System messages
are rejected; only instructions configured in
`ThemisDecisionMafProxyOptionsBuilder.TrustedSystemInstructions` are forwarded
as instructions. Use this secure registration for requests assembled from
callers, tools, or retrieved content.

`AddThemisDecisionMafProxy` remains available for compatibility and preserves
the legacy behavior that treats request-owned `extras.maf.systemMessages` as
instructions. Do not expose that registration to untrusted request authors.

The proxy invokes the registered client, but only accepts the same single-user
JSON `DecisionRequest` contract as the keyed decision client. It supplies a
question-specific JSON Schema response format, maps validated probability
output to typed Choice, Score, and Noul answers, and returns the original
request with a `DecisionResponse` in the `decision` field. The proxy rejects
invalid requests or output, unsupported generation options, and streaming. The
underlying chat client must support structured JSON responses;
output is validated even when the client does not enforce the supplied schema.
The proxy registers only its JSON and chat-client services; it does not add the
default Themis router or ONNX services.
The proxy does not replace the host's original client. The host remains
responsible for general chat generation and any agent tool-selection loop.

Application-input mapping and queued decision handling are outside this
package and are maintained separately.

## License

Themis' adapter code is licensed under MIT, and the NuGet package includes the
Themis license text. `Microsoft.Extensions.AI` retains its own terms; model
assets and providers are also separately licensed.
