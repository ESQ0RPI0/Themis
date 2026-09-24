# Rldc

Rldc is a .NET 10 typed-decision library modeled after the Laya/RLCD API.
Production inference uses already prepared ONNX model bundles; the SDK does
not export checkpoints or load SafeTensors files.

## Projects

- `Rldc.Common` contains decision contracts and shared value types.
- `Rldc.Core` contains routing, orchestration, provider abstractions, and
  generic model-packing contracts/registry.
- `Rldc` is the dependency-injection composition root.
- `Rldc.Inference` acquires, validates, tokenizes, and executes ONNX bundles.
- `Rldc.ModelTools` provides the CLI presentation layer for model packing and
  bundle validation.
- `Rldc.Maf` adapts Rldc conversational inference to Microsoft Agent Framework
  and `IChatClient`.
- `Rldc.Tests` contains MSTest coverage.

## Annotated decision contracts

Classes, records, and structs can declare decision questions directly on their
members instead of introducing a separate answer DTO:

```csharp
[DecisionContract(Name = "customer", Question = "What type of customer is this?")]
public sealed record CustomerDecision(
    [property: Choice("Select a department.", "billing", "support")]
    string Department,
    [property: Score("Rate urgency.", "low", "medium", "high")]
    double Urgency);
```

Use `AnnotatedDecisionContractInspector` to create a `DecisionRequest` from
the contract state and materialize a matching `DecisionResponse`. Attributes
accept constructor arguments and named properties such as `Name` and
`CriteriaJson`; invalid contracts are rejected rather than guessed. The
central question describes what is evaluated from the state, while member
attributes describe answer dimensions and options.

The same metadata works with classes and structs, writable properties or
fields, and constructor-based records:

```csharp
[DecisionContract(Name = "ticket", Question = "How should this ticket be handled?")]
public sealed class TicketDecision
{
    [Choice("Select the queue.", "billing", "support", Name = "queue")]
    public string Queue { get; set; } = string.Empty;

    [Noul("Is the ticket urgent?", Name = "urgent")]
    public bool Urgent { get; set; }
}

var inspector = new AnnotatedDecisionContractInspector();
var contract = inspector.Inspect<TicketDecision>();
var request = contract.CreateRequest(new TicketDecision { Queue = "billing" });
var answer = contract.Materialize<TicketDecision>(response);
```

For a type-level answer contract, declare the central question separately.
You can put it on `DecisionContract.Question`:

```csharp
[DecisionContract(Name = "classification", Question = "What classification applies to this state?")]
[Choice("Select the classification.", Name = "classification",
    CriteriaJson = """["new","known"]""")]
public sealed class ClassificationState
{
    public string Text { get; set; } = string.Empty;
}
```

Or use the dedicated attribute instead:

```csharp
[DecisionContract(Name = "classification")]
[DecisionQuestion("What classification applies to this state?")]
[Choice("Select the classification.", Name = "classification",
    CriteriaJson = """["new","known"]""")]
public sealed class ClassificationState
{
    public string Text { get; set; } = string.Empty;
}
```

Use exactly one central-question form. The central question is included in the
generated `DecisionRequest`; member-level annotations define the typed answers
evaluated against it.

## Microsoft Agent Framework

Reference `Rldc.Maf`, register the regular Rldc services, and then register
the MAF adapter:

```csharp
services.AddRldc(options => options.Model = "english");
services.AddRldcMaf(options => options.Model = "english");
```

This registers `IChatClient` and `RldcMafAgentFactory`. The MAF layer uses an
Rldc-owned provider abstraction so applications can replace the default
adapter without coupling the library to a particular chat vendor.

## Configure a model

Real inference requires `RldcOptions.Model`:

```csharp
services.AddRldc(options =>
{
    options.Model = "laya-production";
    options.ModelStorageDirectory = @"C:\models";
});
```

The name resolves to `C:\models\laya-production`, which must contain an
Rldc-compatible `manifest.json` and ONNX bundle. Missing or incompatible
bundles fail explicitly.

To download a prepared bundle from Hugging Face:

```csharp
services.AddRldc(options =>
{
    options.Model =
        "https://huggingface.co/my-org/laya-receptron/tree/<commit-sha>";
    options.HuggingFaceCacheDirectory = @"C:\models\cache";
    options.HuggingFaceAccessToken = null; // or use HF_TOKEN
});
```

The repository must already contain `manifest.json`, the declared ONNX file,
tokenizer, and any external ONNX data files. The SDK downloads and validates
those files on a cache miss; it does not run a preparation script.

For a non-ONNX provider, register an implementation of
`IInferenceProvider` or `IDecisionInferenceProvider` explicitly. Rldc does not
register a deterministic provider in production.

## Prepare an existing ONNX repository

The upstream `receptron/laya-onnx` and `Mattepiu/laya-onnx` repositories are
valid ONNX distributions but are not Rldc bundles because they do not contain
`manifest.json`. Prepare one once with the C# tool:

```powershell
dotnet run --project .\Rldc.ModelTools -- pack `
  --source https://huggingface.co/sevenreasons/laya-onnx-fp16 `
  --model-file model.onnx `
  --tokenizer-file tokenizer/tokenizer.json `
  --config-file rl_agent_config.json `
  --output E:\HuggingFaceModels\sevenreasons-laya-onnx-fp16 `
  --sequence-length 512 `
  --max-options 32 `
  --format laya-onnx
```

The command copies the existing ONNX graph, external data, tokenizer, and
optional calibration configuration, discovers the graph's input/output names,
calculates hashes, and writes `manifest.json`. It does not convert the model.
Publish the resulting directory to a versioned Hugging Face repository or
place it below `ModelStorageDirectory`.

Validate a prepared bundle and run choice, score, and noul fixtures:

```powershell
dotnet run --project .\Rldc.ModelTools -- validate `
  --bundle E:\HuggingFaceModels\sevenreasons-laya-onnx-fp16
```

The C# tool replaces the previous Python importer and validation scripts.
There is no Python dependency in the runtime or preparation workflow.

The real-model integration test defaults to this bundle and source. Set
`RLDC_MODEL_PATH`, `RLDC_LAYA_ONNX_BUNDLE`, or `RLDC_LAYA_ONNX_SOURCE` to
override those defaults.

## Bundle contract

Every bundle uses `manifest.json` schema version `1` and declares:

- `runtime: "onnx"`;
- `contractType`, such as `laya-v1` or
  `transformers-sequence-classification-v1`;
- ONNX model and tokenizer paths;
- contract-specific tensor names and dimensions;
- declared files with optional SHA-256 and byte-length checks.

The Laya contract uses `input_ids`, `attention_mask`, `marker_pos`,
`marker_mask`, and `qtype`, with decision and action outputs. Rldc performs
Laya preprocessing and maps the marker logits into typed choice, score, and
noul answers.

Raw ONNX, SafeTensors, arbitrary custom Transformers checkpoints, missing
tokenizers, unsupported contracts, invalid paths, and missing manifests are
rejected rather than guessed.
