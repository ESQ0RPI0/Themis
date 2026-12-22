<p align="center">
  <img src="assets/images/themis-icon.png" alt="Themis" width="160" />
</p>

# Themis

**Typed decisions for .NET 10 — without regex-parsing generated text.**

Pass your application state and typed questions to a local ONNX bundle or a pluggable inference backend, and get back strongly typed answers with calibrated confidence while your C# code stays in charge of business rules.

## The three decision types

- **`Choice`** — picks one option from a labeled set, returning the selected label, confidence, and full probability distribution.
- **`Score`** — rates an ordered scale, returning the selected level, probability-weighted expected score, and distribution.
- **`Noul`** — answers a yes/no question with probability and confidence.

## Install

Install the default local ONNX entry point:

```powershell
dotnet add package Themis
```

Or pick a lightweight remote/server provider without ONNX Runtime:

```powershell
dotnet add package Themis.Inference.Remote.Jev
# or: dotnet add package Themis.Inference.Ollama
# or: dotnet add package Themis.Inference.Remote.SystemOne
```

## What it looks like in C#

```csharp
public sealed record TicketState(string Message);

public sealed record TicketTriage(string Department, double Confidence)
    : IDecisionSchema<TicketTriage, TicketState>
{
    public static string CentralQuestion => "Which team should own this ticket?";

    public static IReadOnlyDictionary<string, QuestionDefinition> Questions { get; } =
        new Dictionary<string, QuestionDefinition>
        {
            ["department"] = QuestionDefinition.FromCriteria(
                QuestionType.Choice,
                "Choose the owning team.",
                new Dictionary<string, string>
                {
                    ["billing"] = "invoices, charges, and refunds",
                    ["account"] = "sign-in and workspace access",
                    ["technical"] = "product defects and outages"
                })
        };

    public static TicketTriage MapResponse(DecisionResponse response)
    {
        var answer = response.GetRequiredAnswer<ChoiceAnswer>("department");
        return new(answer.Choice, answer.Confidence);
    }
}

var triage = await router.PredictSchemaAsync<TicketTriage, TicketState>(
    new(new TicketState("Charged twice for one annual renewal."), Model: "support-triage"));
```

## Explore the documentation

- **[Try the runnable support-triage sample](docs/support-triage.md)** — run immediately offline with `--demo`, or against a live TypeSafe AI endpoint.
- **[Package catalog](docs/packages.md)** — compare all stable and preview NuGet packages.
- **[Configuration and providers](docs/configuration.md)** — local ONNX bundles, Ollama, System One, Jev, HTTP, gRPC, Foundry, and GGUF.
- **[Decision inference integrations](docs/inference.md)** — typed schemas, batching, confidence escalation, lifecycle, and MAF.
- **[Offline evaluation](src/Themis.Evaluation/README.md) & [Verdict CLI](tools/Themis.Verdict.Tool/README.md)** — replay confirmed JSONL cases and enforce CI quality gates.
- **[GPU and accelerator support](docs/gpu-accelerator-support.md)** — Windows ML, OpenVINO, CUDA, TensorRT, MIGraphX, WebGPU, QNN, and Core ML.

> **Scope**: Themis runs inference; it does not train models or ship model weights in NuGet packages. *Reinforcement Learning for Calibrated Decisions* (RLCD, [arXiv:2609.29429](https://arxiv.org/abs/2609.29429)) is a separate training method.
