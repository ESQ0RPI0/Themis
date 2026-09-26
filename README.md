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
- `Rldc.Engine` maps application inputs into decision requests and processes
  queued commands through the RLDC decision router.
- `Rldc.ModelTools` provides the CLI presentation layer for model packing and
  bundle validation.
- `Rldc.Maf` adapts Rldc conversational inference to Microsoft Agent Framework
  and `IChatClient`.
- `Rldc.Tests` contains MSTest coverage.

## Engine attributes and runtime mappings

Engine attributes control mapping eligibility and execution; they do not
contain fixed questions or answer options. `[Ignore]` blocks mapping on a
type or member. `[Mapping]` is a directly usable permissive attribute, and
custom attributes can derive from the parameterless `PermissiveAttribute`
base. Mapping callbacks supply the current state and question criteria;
runtime options and application data are resolved from scoped services.

`[IncludePreviousResults]` on an input type adds all earlier answers from the
current handler call to each later request. `[RepeatAndAverage(n)]` on a
member repeats its request and averages numeric `ScoreAnswer` values; repeated
answers must have matching legends and probability keys. A post-handling
callback can continue or break the current input sequence without discarding
later queued commands.

```csharp
[Mapping]
[IncludePreviousResults]
public sealed record Ticket(string Id, string Description)
{
    [Mapping]
    [RepeatAndAverage(3)]
    public double Urgency { get; init; }
}

var ticket = new Ticket("T-42", "Customer cannot access the account.");
services.AddScoped(_ => new TicketTriageOptions(new Dictionary<string, IReadOnlyList<string>>
{
    ["queues"] = ["billing", "support"],
    ["urgency"] = ["low", "medium", "high"]
}));

services.AddRldc(options => options.Model = "laya-production");
services.AddRldcEngine();

var mapper = serviceProvider.GetRequiredService<IRldcMapper<Ticket>>();
mapper.CreateMap("ticket-triage")
    .ForMember(ticket => ticket.Description)
    .Map((ticket, description, _, services) =>
    {
        var criteria = services.GetRequiredService<TicketTriageOptions>().CriteriaByQuestion;
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { ticket.Id, description }),
            "Which queue should handle this ticket?",
            new Dictionary<string, QuestionDefinition>
            {
                ["queue"] = new(
                    QuestionType.Choice,
                    "Select the best queue.",
                    JsonSerializer.SerializeToElement(criteria["queues"]))
            });
        return new RldcMappingContract<Ticket>(request, "queue");
    })
    .Complete()
    .ForMember(ticket => ticket.Urgency)
    .Map((ticket, urgency, _, services) =>
    {
        var criteria = services.GetRequiredService<TicketTriageOptions>().CriteriaByQuestion;
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { ticket.Id, ticket.Description, urgency }),
            "How urgent is this ticket?",
            new Dictionary<string, QuestionDefinition>
            {
                ["urgency"] = new(
                    QuestionType.Score,
                    "Rate the urgency.",
                    JsonSerializer.SerializeToElement(criteria["urgency"]))
            });
        return new RldcMappingContract<Ticket>(request, "urgency");
    })
    .Complete();

using var engineScope = serviceProvider.CreateScope();
var result = await engineScope.ServiceProvider.GetRequiredService<IRldcHandler>()
    .HandleOneDetailedAsync(ticket, "ticket-triage");
```

`TicketTriageOptions` is an application-owned scoped service that supplies
runtime criteria to the mapping callbacks.

Each mapper instance is typed to one input model, and each scenario is started
with a required key. Complete each property's `.Map(...)` and optional
`.PreHandling(...)` / `.PostHandling(...)` configuration with `.Complete()`;
the returned builder can then add another property to the same scenario. A
supplied call key selects that scenario; behavior rules
such as history accumulation and score averaging remain enforced. If no call
key is supplied, the Engine infers a mapping only when exactly one scenario
is registered for that input type; otherwise, pass the desired key. Mapping
callbacks can also take an `IServiceProvider` from the active handler scope to
resolve scoped application data.
Detailed handler results expose typed input mapping results, each
`DecisionAnswer`, and its original response.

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
