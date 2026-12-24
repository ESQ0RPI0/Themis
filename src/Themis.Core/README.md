# Themis.Core

`Themis.Core` is the routing and orchestration layer of Themis — without ONNX Runtime or any specific model backend attached. Reach for it when you're wiring up Ollama, a remote HTTP/gRPC service, Foundry, GGUF, or your own custom `IDecisionInferenceProvider`.

Targets .NET 10 and depends only on `Themis.Common`. Add `Themis.Inference` (or the main `Themis` package) when you want the built-in ONNX runtime.

## Typed decision schemas

When your questions are fixed ahead of time, define an `IDecisionSchema<TSelf, TInput>`. You pass a normal C# record, and Themis handles JSON serialization and maps the response back into a strongly typed result:

```csharp
public sealed record TicketState(string Message);

public sealed record TicketTriage(string Department)
    : IDecisionSchema<TicketTriage, TicketState>
{
    public static string CentralQuestion => "How should this ticket be routed?";

    public static IReadOnlyDictionary<string, QuestionDefinition> Questions { get; } =
        new Dictionary<string, QuestionDefinition>
        {
            ["department"] = new(QuestionType.Choice, "Choose the owning team.")
        };

    public static TicketTriage MapResponse(DecisionResponse response) =>
        new(response.GetRequiredAnswer<ChoiceAnswer>("department").Choice);
}

var result = await router.PredictSchemaAsync<TicketTriage, TicketState>(
    new(new TicketState("The invoice appears duplicated."), Model: "triage-model"));
```

A few details worth knowing:

- `DecisionSchemaContext<TInput>` also accepts `ProviderKey`, `Task`, `Language`, and `Extras`.
- `GetRequiredAnswer<TAnswer>` throws `ThemisMappingException` if an answer is missing or has the wrong kind; any exception you throw in `MapResponse` propagates unchanged.
- `PredictSchemaAsync` uses web JSON defaults by default. Pass `JsonSerializerDefaults.General`, `.Web`, or your own `IJsonWrapper` if you need custom serialization rules (the same options work on `QuestionDefinition.FromCriteria` and `DecisionEvaluationCase.Create<TState>`).
- For dynamic question sets built at runtime, you can still send `DecisionRequest` directly.

## Confidence escalation

Need a fast, cheap primary model with a fallback only when confidence drops? Register both providers under keys, then compose them with `AddThemisConfidenceEscalationProvider` and select that composed key in your request.

- Escalation runs only when the primary provider succeeds *and* a configured answer falls below its per-question threshold. There are no hidden default thresholds.
- Concurrency, timeout, and per-minute rate limits live in `ConfidenceEscalationOptions`.
- Provider errors, missing/invalid answers, and cancellations are never treated as low confidence; human review stays in your application's hands.

## Controlling local provider lifecycle

If your host needs explicit startup, warmup, or clean shutdown draining for a local provider, register it with `AddThemisDecisionProviderLifecycle` (or `AddThemisKeyedDecisionProviderLifecycle`):

```csharp
services.AddThemisDecisionProviderLifecycle(
    (sp, ct) => CreateLocalProviderAsync(sp, ct),
    DecisionProviderActivationMode.Startup);
services.AddThemisDecisionRouter();

var lifecycle = app.Services.GetRequiredService<IDecisionProviderLifecycle>();
await lifecycle.StartAsync(hostStoppingToken);
// Drain active work and release the provider during shutdown:
await lifecycle.RetireAsync(hostStoppingToken);
```

- **Activation modes**: `FirstUse` (default), `Startup` (requires `StartAsync`), or `Explicit` (requires `InitializeAsync`).
- **`WarmupAsync`** initializes and runs a host-provided warmup request.
- **`RetireAsync`** stops new calls, drains active inference, and disposes the owned provider. (Note: disposing a native runtime does not guarantee the OS immediately reclaims native model memory.)
- Your factory must return a fresh provider owned exclusively by the lifecycle — don't hand back a container-owned singleton.

## Telemetry

Calls through `ThemisDecisionAgent` emit OpenTelemetry-friendly signals automatically under the `Themis.DecisionInference` activity source and meter (routing, provider calls, batches, lifecycle). Payloads, question keys, answers, model IDs, provider keys, and credentials are never recorded in telemetry. Wire up your preferred exporter in the host.

## License

Licensed under MIT. The license text is included in the NuGet package.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).
