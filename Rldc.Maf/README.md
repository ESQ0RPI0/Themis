# Rldc.Maf

`Rldc.Maf` exposes the existing Rldc conversational provider through
Microsoft.Extensions.AI and Microsoft Agent Framework.

```csharp
services.AddRldc(options =>
{
    options.Model = "laya-production";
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

Typed application-input mapping is provided by the separate `Rldc.Engine`
project; see the root README for its attributes, runtime criteria, and keyed
mapping examples.
