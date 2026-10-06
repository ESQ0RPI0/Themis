# Rldc.Maf

`Rldc.Maf` exposes the existing Rldc conversational provider through
Microsoft.Extensions.AI and Microsoft Agent Framework.

When resolving a typed decision bundle by local name, set `RLDC_MODEL_PATH`
to an absolute model-data directory. A prepared local ONNX bundle can instead
be configured directly with `RldcOptions.ModelBundleDirectory`, which does
not require that variable. Private Hugging Face credentials are read only
from `HF_TOKEN`.

```csharp
services.AddRldcMaf(
    maf =>
    {
        maf.Model = "english";
        maf.Temperature = 0.2;
        maf.MaxOutputTokens = 512;
        maf.TopP = 0.9;
    },
    configureRldc: rldc => rldc.Model = "laya-production",
    configureServices: registrations =>
        registrations.AddSingleton<IInferenceProvider, MyConversationalProvider>());
```

The package registers `IChatClient`, `IRldcMafProvider`, and
`RldcMafAgentFactory`. The provider abstraction keeps the adapter independent
from a specific remote chat vendor; applications can replace
`IRldcMafProvider` or `IChatClient` through `configureServices`. The MAF
options supply default generation settings; per-request `ChatOptions` take
precedence. `IInferenceProvider` must be registered for conversational
inference, while Rldc options and other service implementations can be
configured through the same registration call.
This adapter targets conversational inference through `IInferenceProvider`;
typed decision inference is a separate `IDecisionInferenceProvider` contract
and is not automatically adapted into an MAF chat client.

Use the factory's callback to configure the chat-backed agent:

```csharp
var agent = serviceProvider
    .GetRequiredService<RldcMafAgentFactory>()
    .Create(static _ => { });
```

Typed application-input mapping is provided by the separate `Rldc.Engine`
project; see the root README for its attributes, runtime criteria, and keyed
mapping examples.
