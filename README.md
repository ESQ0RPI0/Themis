# Rldc

Rldc is a .NET 10 typed-decision library modeled after the Laya/RLCD API.

## Projects

- `Rldc.Common` contains JSON-serializable records, question and answer contracts, enums, and deterministic utilities.
- `Rldc.Core` contains decision providers, agents, routing, model lifecycle management, language detection, email helpers, and workflow services.
- `Rldc` is the composition root with options and dependency-injection registration.
- `Rldc.Tests` contains focused MSTest coverage.

## Typed decisions

The primary API supports three question types:

- `Choice` selects one named criterion and returns probabilities and confidence.
- `Score` returns an expected ordinal score, legend, probabilities, and confidence.
- `Noul` returns a calibrated-style probability that a statement is true.

```csharp
using System.Text.Json;
using Rldc.Common;
using Rldc.Core;

var router = new DecisionRouter(new DeterministicDecisionInferenceProvider());
var request = new DecisionRequest(
    JsonSerializer.SerializeToElement(new { message = "The invoice was charged twice." }),
    new Dictionary<string, QuestionDefinition>
    {
        ["category"] = new(
            QuestionType.Choice,
            "Which team should handle this message?",
            JsonSerializer.SerializeToElement(new Dictionary<string, string>
            {
                ["billing"] = "payments and refunds",
                ["technical"] = "bugs and outages"
            }),
        ["urgent"] = new(QuestionType.Noul, "Is the message urgent?")
    });

var result = await router.PredictAsync(request);
```

`DeterministicDecisionInferenceProvider` is an offline provider for tests and integration wiring. A production model backend should implement `IDecisionInferenceProvider`; model loading and ML framework dependencies remain behind that boundary.

`DecisionRequest.State` and `QuestionDefinition.Criteria` use `System.Text.Json.JsonElement`.
Create them with `JsonSerializer.SerializeToElement` for explicit JSON-compatible values.

## Routing

`DecisionRouter` applies this precedence:

1. Explicit `model`.
2. Explicit `task`.
3. Exact typed-workflow detection when `AutoTaskDetection` is enabled.
4. Explicit language.
5. Script/language detection.
6. Configured default model.

It also supports model aliases and lazy model lifecycle operations: `Load`, `Preload`, `Attach`, `Unload`, and `Loaded`.

## Dependency injection

```csharp
services.AddRldc(options =>
{
    options.DefaultModel = "english";
    options.AutoTaskDetection = true;
    options.ModelCacheCapacity = 2;
});
```

The package uses `System.Text.Json` and exposes backend-neutral contracts so a native ONNX Runtime, TorchSharp, or external-service provider can be added without changing the public decision model.
