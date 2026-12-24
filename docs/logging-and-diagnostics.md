# Logging and diagnostics

Themis emits structured events through `Microsoft.Extensions.Logging` categories
for routing, model loading, inference-provider setup, model acquisition, and
ModelTools commands. Events carry operational fields such as model ID,
provider, route reason, question count, token counts, latency, and exceptions.
Per-request details are logged at `Debug`; routine model and provider
lifecycle events use `Information`. Fallbacks and recoverable cache/stream
conditions use `Warning`, while failures include the exception at `Error`.
Request state, prompts, tool arguments, and answer content are not logged.

Themis libraries depend only on logging abstractions and do not select or
configure a logging provider. Configure sinks in the host; this keeps the same
events available to console, Serilog, OpenTelemetry, ELK, or other providers:

```csharp
builder.Logging.AddConsole();
builder.Services.AddThemis(options =>
{
    options.ModelBundleDirectory = @"C:\models\support-triage";
});
```

Install and configure the provider package appropriate for the host when
using a sink other than the host's defaults. Filter `Debug` events to control

Themis automatically traces routing, provider calls, batch operations, and
provider lifecycle operations through the `Themis.DecisionInference`
`ActivitySource`. Its `Meter` records provider-call outcomes using only the
low-cardinality `outcome` dimension. Instrumentation excludes request state,
question keys, answer contents, credentials, provider keys, and model IDs.
Hosts remain responsible for registering exporters and sinks. Filter `Debug`
events to control the volume of per-request diagnostics.

Use the [support-report checklist](support-reporting.md) to attach relevant
log entries and environment details without exposing credentials or private
request data.
