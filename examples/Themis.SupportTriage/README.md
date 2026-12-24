# Runnable support-triage example

This .NET 10 console app demonstrates a typed multi-question decision using
`Themis.Core` and `Themis.Inference.Remote.Jev`. It routes a support ticket to
an owning team (`Choice`) and scores its urgency (`Score`); application code
remains responsible for what happens next.

## Try it immediately (offline demo mode)

Run with `--demo` to exercise the full `ThemisDecisionRouter` + `IDecisionSchema`
pipeline locally with **no API key and no network access**:

```powershell
dotnet run --project .\examples\Themis.SupportTriage -- --demo
```

Or pass custom synthetic ticket text:

```powershell
dotnet run --project .\examples\Themis.SupportTriage -- --demo `
  "Checkout is unavailable for several customers in our west region."
```

> `--demo` uses `OfflineDemoDecisionInferenceProvider`, a deterministic
> rule-based provider for illustration only — it is not a real model.

## Try it against TypeSafe AI (live Jev provider)

Set a TypeSafe AI API key in your shell (`TYPESAFE_API_KEY`); do not put
credentials in the project or command line:

```powershell
$env:TYPESAFE_API_KEY = 'your-api-key'
dotnet run --project .\examples\Themis.SupportTriage
```

Pass another synthetic ticket after `--` to try a different case:

```powershell
dotnet run --project .\examples\Themis.SupportTriage -- `
  "Checkout is unavailable for several customers in our west region."
```

**Data handling:** live mode makes a request to `https://api.typesafe.ai/`.
Use only synthetic or otherwise approved input; the supplied default is
synthetic. The sample is not a production policy, and its output should not
trigger irreversible actions without application-owned validation.

## What the code shows

- [`SupportTriageSchema.cs`](https://github.com/ESQ0RPI0/Themis/blob/master/examples/Themis.SupportTriage/SupportTriageSchema.cs) defines a `Choice` route
  and a `Score` urgency question, then maps the provider response into an
  application-owned record.
- [`Program.cs`](https://github.com/ESQ0RPI0/Themis/blob/master/examples/Themis.SupportTriage/Program.cs) registers either the offline demo provider
  (`--demo`) or the Jev provider (`AddThemisJevDefaultDecisionInference`) with
  `AddThemisDecisionRouter` and invokes `PredictSchemaAsync`.
- [`OfflineDemoDecisionInferenceProvider.cs`](https://github.com/ESQ0RPI0/Themis/blob/master/examples/Themis.SupportTriage/OfflineDemoDecisionInferenceProvider.cs)
  shows how to implement `IDecisionInferenceProvider` for deterministic local
  testing or prototyping.

For a new application, install the provider package:

```powershell
dotnet add package Themis.Inference.Remote.Jev
```

For package installation and provider configuration, see the
[Themis.Inference.Remote.Jev guide](../../src/Themis.Inference.Remote.Jev/README.md),
[Themis.Core guide](../../src/Themis.Core/README.md), or the
[documentation site walkthrough](../../docs/support-triage.md).

For setup or provider failures, follow the
[support-report checklist](../../docs/support-reporting.md).
