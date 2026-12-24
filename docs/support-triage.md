# Runnable support-triage example

This .NET 10 console app demonstrates a typed multi-question decision using
`Themis.Core` and `Themis.Inference.Remote.Jev`. It routes a support ticket to
an owning team (`Choice`) and scores its urgency (`Score`), while your C# code
remains responsible for what happens next.

## Try it immediately (offline demo mode)

Run with `--demo` to try the full `ThemisDecisionRouter` + `IDecisionSchema`
pipeline locally with **no API key and no network calls**:

```powershell
dotnet run --project .\examples\Themis.SupportTriage -- --demo
```

Pass custom synthetic ticket text after `--demo`:

```powershell
dotnet run --project .\examples\Themis.SupportTriage -- --demo `
  "Checkout is unavailable for several customers in our west region."
```

> [!NOTE]
> `--demo` uses a deterministic, rule-based `IDecisionInferenceProvider` for
> illustration only. It validates plumbing and typed schema mapping, not real
> model quality.

## Try it against TypeSafe AI (live Jev provider)

Set your TypeSafe AI API key in the shell (`TYPESAFE_API_KEY`) and omit `--demo`:

```powershell
$env:TYPESAFE_API_KEY = 'your-api-key'
dotnet run --project .\examples\Themis.SupportTriage
```

Or pass a custom synthetic ticket:

```powershell
dotnet run --project .\examples\Themis.SupportTriage -- `
  "Checkout is unavailable for several customers in our west region."
```

> [!CAUTION]
> Live mode sends the ticket text and context to `https://api.typesafe.ai/`.
> Use only synthetic or otherwise approved input. Do not commit credentials or
> trigger irreversible actions from model output without application validation.

## Install in your own app

```powershell
dotnet add package Themis.Inference.Remote.Jev
```

`Themis.Inference.Remote.Jev` brings `Themis.Core` and `Themis.Common` transitively.

## Define typed questions and map answers

[!code-csharp[](../examples/Themis.SupportTriage/SupportTriageSchema.cs)]

## Register a provider and make a decision

[!code-csharp[](../examples/Themis.SupportTriage/Program.cs)]

## Next steps

- [Themis.Inference.Remote.Jev package guide](../src/Themis.Inference.Remote.Jev/README.md)
- [Themis.Core guide](../src/Themis.Core/README.md)
- [Model configuration and providers](configuration.md)
- [Troubleshooting and support reports](support-reporting.md)
