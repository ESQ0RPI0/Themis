<div class="themis-hero">
  <img src="assets/images/themis-icon.png" alt="Themis logo" class="themis-hero-logo" />
  <h1>Themis</h1>
  <p class="themis-hero-tagline">
    <strong>Typed decisions for .NET 10 — without regex-parsing generated text.</strong><br />
    Pass your application state and typed questions to a local ONNX bundle or a pluggable inference backend, and get back strongly typed answers with calibrated confidence while your C# code stays in charge of business rules.
  </p>
  <div class="themis-badges">
    <span class="themis-badge themis-badge-accent">.NET 10</span>
    <span class="themis-badge">Local ONNX &amp; GGUF</span>
    <span class="themis-badge">Self-Hosted HTTP / gRPC / Ollama</span>
    <span class="themis-badge">MIT License</span>
  </div>
  <div class="themis-actions">
    <a class="themis-btn themis-btn-primary" href="docs/local-onnx-quickstart.md">Get Started</a>
    <a class="themis-btn themis-btn-secondary" href="docs/support-triage.md">Try Support Triage</a>
    <a class="themis-btn themis-btn-secondary" href="docs/packages.md">Package Catalog</a>
  </div>
</div>

## The three decision types

<div class="themis-grid">
  <div class="themis-card">
    <div class="themis-card-title"><code>Choice</code> <span class="themis-card-tag">Categorical</span></div>
    <p>Picks one option from a labeled set, returning the selected label, calibrated confidence, and full probability distribution.</p>
  </div>
  <div class="themis-card">
    <div class="themis-card-title"><code>Score</code> <span class="themis-card-tag">Ordinal</span></div>
    <p>Rates an ordered rubric scale, returning the selected level, probability-weighted expected score, and per-level distribution.</p>
  </div>
  <div class="themis-card">
    <div class="themis-card-title"><code>Noul</code> <span class="themis-card-tag">Binary</span></div>
    <p>Answers a yes/no statement with calibrated probability in <code>[0, 1]</code> and confidence for gating or escalation.</p>
  </div>
</div>

## Architecture at a glance

<div class="themis-diagram" role="img" aria-label="Themis architecture: C# application schemas flow into ThemisDecisionRouter in Themis.Core and dispatch to pluggable local or remote inference backends.">
  <svg viewBox="0 0 840 230" xmlns="http://www.w3.org/2000/svg">
    <defs>
      <marker id="arrow" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="6" markerHeight="6" orient="auto-start-reverse">
        <path d="M 0 1 L 10 5 L 0 9 z" fill="#6366f1" />
      </marker>
    </defs>
    <rect x="16" y="68" width="176" height="94" rx="12" fill="var(--themis-surface)" stroke="#6366f1" stroke-width="2" />
    <text x="104" y="102" text-anchor="middle" font-size="14" font-weight="700" fill="currentColor">Your .NET App</text>
    <text x="104" y="124" text-anchor="middle" font-size="11.5" fill="var(--themis-text-muted)">IDecisionSchema&lt;T, S&gt;</text>
    <text x="104" y="143" text-anchor="middle" font-size="11.5" fill="var(--themis-text-muted)">Business rules &amp; thresholds</text>
    <line x1="192" y1="115" x2="246" y2="115" stroke="#6366f1" stroke-width="2" marker-end="url(#arrow)" />
    <rect x="252" y="54" width="212" height="122" rx="12" fill="var(--themis-surface)" stroke="#d97706" stroke-width="2" />
    <text x="358" y="88" text-anchor="middle" font-size="14" font-weight="700" fill="currentColor">ThemisDecisionRouter</text>
    <text x="358" y="110" text-anchor="middle" font-size="11.5" fill="var(--themis-text-muted)">Themis.Core · Keyed Routing</text>
    <text x="358" y="130" text-anchor="middle" font-size="11.5" fill="var(--themis-text-muted)">Batching · Confidence Escalation</text>
    <text x="358" y="150" text-anchor="middle" font-size="11.5" fill="var(--themis-text-muted)">OpenTelemetry · Lifecycle</text>
    <line x1="464" y1="84" x2="532" y2="46" stroke="#6366f1" stroke-width="2" marker-end="url(#arrow)" />
    <line x1="464" y1="115" x2="532" y2="115" stroke="#6366f1" stroke-width="2" marker-end="url(#arrow)" />
    <line x1="464" y1="146" x2="532" y2="184" stroke="#6366f1" stroke-width="2" marker-end="url(#arrow)" />
    <rect x="538" y="18" width="286" height="54" rx="10" fill="var(--themis-surface)" stroke="var(--themis-border)" stroke-width="1.5" />
    <text x="681" y="42" text-anchor="middle" font-size="13" font-weight="700" fill="currentColor">Local ONNX &amp; Accelerators</text>
    <text x="681" y="60" text-anchor="middle" font-size="11" fill="var(--themis-text-muted)">CPU · WinML · CUDA · OpenVINO · TensorRT · CoreML</text>
    <rect x="538" y="88" width="286" height="54" rx="10" fill="var(--themis-surface)" stroke="var(--themis-border)" stroke-width="1.5" />
    <text x="681" y="112" text-anchor="middle" font-size="13" font-weight="700" fill="currentColor">Local GGUF &amp; Ollama</text>
    <text x="681" y="130" text-anchor="middle" font-size="11" fill="var(--themis-text-muted)">llama.cpp GGUF bundles · Ollama System One</text>
    <rect x="538" y="158" width="286" height="54" rx="10" fill="var(--themis-surface)" stroke="var(--themis-border)" stroke-width="1.5" />
    <text x="681" y="182" text-anchor="middle" font-size="13" font-weight="700" fill="currentColor">Self-Hosted &amp; Cloud Remote</text>
    <text x="681" y="200" text-anchor="middle" font-size="11" fill="var(--themis-text-muted)">System One · Jev · HTTP · gRPC · Foundry · MAF</text>
  </svg>
</div>

## Install

<div class="themis-grid-2">
  <div class="themis-card">
    <div class="themis-card-title">Default local ONNX entry point</div>
    <p>Includes <code>Themis.Core</code>, ONNX Runtime inference, bundle validation, and packers.</p>

```powershell
dotnet add package Themis
```

  </div>
  <div class="themis-card">
    <div class="themis-card-title">Lightweight remote or server backend</div>
    <p>No ONNX Runtime dependency — pair with <code>Themis.Core</code> and any self-hosted or cloud endpoint.</p>

```powershell
dotnet add package Themis.Inference.Remote.SystemOne
# or: Themis.Inference.Remote.Jev | Themis.Inference.Ollama
```

  </div>
</div>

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

<div class="themis-grid">
  <div class="themis-card">
    <div class="themis-card-title">Support-Triage Sample</div>
    <p>Run immediately offline with <code>--demo</code>, or point at a live endpoint.</p>
    <a class="themis-card-link" href="docs/support-triage.md">Try the sample →</a>
  </div>
  <div class="themis-card">
    <div class="themis-card-title">Self-Hosting &amp; Adaptation</div>
    <p>Adapt custom ONNX, GGUF, or HTTP decision models without changing public contracts.</p>
    <a class="themis-card-link" href="docs/self-hosting.md">Read the guide →</a>
  </div>
  <div class="themis-card">
    <div class="themis-card-title">Providers &amp; Configuration</div>
    <p>Configure ONNX bundles, Ollama, System One, Jev, HTTP, gRPC, Foundry, and GGUF.</p>
    <a class="themis-card-link" href="docs/configuration.md">Configure providers →</a>
  </div>
  <div class="themis-card">
    <div class="themis-card-title">Schemas, Batching &amp; MAF</div>
    <p>Typed schemas, multi-item batching, confidence escalation, and Microsoft Agent Framework.</p>
    <a class="themis-card-link" href="docs/inference.md">Explore inference →</a>
  </div>
  <div class="themis-card">
    <div class="themis-card-title">Evaluation &amp; Verdict CLI</div>
    <p>Replay confirmed JSONL cases offline and enforce calibration gates in CI.</p>
    <a class="themis-card-link" href="tools/Themis.Verdict.Tool/README.md">Run Verdict CLI →</a>
  </div>
  <div class="themis-card">
    <div class="themis-card-title">GPU &amp; Accelerators</div>
    <p>Windows ML, OpenVINO, CUDA, TensorRT, MIGraphX, WebGPU, QNN, and Core ML.</p>
    <a class="themis-card-link" href="docs/gpu-accelerator-support.md">View support matrix →</a>
  </div>
</div>

> **Scope**: Themis runs inference; it does not train models or ship model weights in NuGet packages. *Reinforcement Learning for Calibrated Decisions* (RLCD, [arXiv:2609.29429](https://arxiv.org/abs/2609.29429)) is a separate training method.
