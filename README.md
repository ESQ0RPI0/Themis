# Rldc

Rldc is a .NET 10 typed-decision library modeled after the Laya/RLCD API.

## Projects

- `Rldc.Common` contains JSON-serializable records, question and answer contracts, enums, and deterministic utilities.
- `Rldc.Core` contains decision providers, agents, routing, model lifecycle management, language detection, email helpers, and workflow services.
- `Rldc` is the composition root with options and dependency-injection registration.
- `Rldc.TorchSharp` loads validated local TorchScript bundles and runs typed decisions with TorchSharp.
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

`DeterministicDecisionInferenceProvider` is an offline provider for tests only. Production registration uses `Rldc.TorchSharp` and fails fast when a model bundle is not configured.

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
    options.ModelBundlePath = @"C:\models\laya-local";
});
```

For deterministic tests or development without model files, opt in explicitly:

```csharp
services.AddRldc(options => options.UseDeterministicProvider = true);
```

## Local TorchSharp bundles

`Rldc.TorchSharp` uses TorchSharp 0.107.0 and Microsoft.ML.Tokenizers 2.0.0. The official
Laya artifacts use a custom architecture/tokenizer, so they must be converted into this
TorchScript bundle contract before use. Raw SafeTensors files are rejected rather than
treated as compatible.

Create a bundle directory containing `manifest.json`, the declared weights file, and the
declared tokenizer file. The manifest schema is version `1`:

```json
{
  "schemaVersion": 1,
  "modelId": "laya-local",
  "architecture": "custom-laya",
  "weightsFile": "model.pt",
  "tokenizerFile": "tokenizer.json",
  "tokenizerFormat": "huggingface-tokenizer-json",
  "scriptedModelFile": "model-scripted.pt",
  "scriptedModelContract": {
    "tokenIdsInput": "input_ids",
    "attentionMaskInput": "attention_mask",
    "sequenceLength": 128,
    "choiceLogitsOutput": "choice_logits",
    "scoreLogitsOutput": "score_logits",
    "noulLogitsOutput": "noul_logits"
  },
  "inputShape": [1, 128],
  "outputShapes": {
    "choice": [1, 4],
    "score": [1, 3],
    "noul": [1, 1]
  },
  "files": [
    { "path": "model.pt", "sha256": "...", "byteLength": 1234 },
    { "path": "tokenizer.json", "sha256": "...", "byteLength": 5678 }
  ]
}
```

```csharp
using Rldc.TorchSharp;

using var provider = new TorchSharpDecisionInferenceProvider(@"C:\models\laya-local");
```

Missing files, path traversal, invalid dimensions, checksum/length mismatches, malformed
tokenizer JSON, unsupported tokenizer model types, unsupported manifest versions, and
incompatible typed heads throw `InvalidDataException`. The provider uses
`Microsoft.ML.Tokenizers` 2.0.0 for the supported BPE `tokenizer.json` model shape and
TorchSharp 0.107.0 to load `scriptedModelFile`.

The converted TorchScript contract passes two `Int64` tensors to the module:
`[batch, sequenceLength]` token IDs and attention masks. The module must return a tuple
or tensor array in the declared choice/score/noul output order. Choice and score outputs
are softmaxed; noul output is sigmoid-mapped. Criteria labels must match the corresponding
logit width.

The original Laya checkpoints remain explicitly unsupported: their custom Python
architecture, tokenizer behavior, and heads are not inferred or fabricated here. Convert
them into the documented TorchScript bundle first; otherwise construction or inference
fails with a clear `InvalidDataException`/runtime compatibility error.
