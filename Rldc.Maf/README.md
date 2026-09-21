# Rldc.Maf

`Rldc.Maf` exposes the existing Rldc conversational provider through
Microsoft.Extensions.AI and Microsoft Agent Framework.

```csharp
services.AddRldc(options =>
{
    options.UseDeterministicProvider = true;
});
services.AddRldcMaf(options => options.Model = "english");
```

The package registers `IChatClient`, `IRldcMafProvider`, and
`RldcMafAgentFactory`. The provider abstraction keeps the adapter independent
from a specific remote chat vendor; applications can replace
`IRldcMafProvider` with a provider backed by another Rldc-compatible service.

```csharp
var agent = serviceProvider
    .GetRequiredService<RldcMafAgentFactory>()
    .Create("decision-agent", "Answer customer questions concisely.");
```

Annotated contracts are defined in `Rldc.Common`:

```csharp
[DecisionContract(Name = "customer")]
public sealed record CustomerDecision(
    [property: Choice("Select a department.", "billing", "support")]
    string Department,
    [property: Score("Rate urgency.", "low", "medium", "high")]
    double Urgency);
```

`AnnotatedDecisionContractInspector` converts the annotated members into the
existing `DecisionRequest` questions and materializes matching
`DecisionResponse` answers into classes, records, or structs. Invalid or
ambiguous contracts fail explicitly.
