# Themis

An application often needs a decision it can act on—not another paragraph of
model-generated text. It may need to route a support ticket, choose an option,
or score a result, then pass that answer through ordinary .NET code.

Themis is a .NET 10 library for that boundary: your application sends context and
typed questions to an inference provider, and receives structured answers
instead of having to parse free-form text. Themis handles decision contracts,
routing, and model execution; your application keeps control of its data,
business rules, and next steps.

For decisions, Themis runs a prepared, compatible ONNX model by default. It also
supports an optional RLCD GGUF bundle through an external llama.cpp embeddings
server. A separate optional `Themis.Inference.Gguf` package also provides
llama.cpp chat-completions inference; its Qwen3 example and model/server pins
are documented in the [package guide](src/Themis.Inference.Gguf/README.md).
The optional `Themis.Inference.OpenVINO` package adds ONNX Runtime's
OpenVINO plugin for Intel accelerators. Conversational inference is a separate
path: Themis provides the `IInferenceProvider` contract and a llama.cpp chat
integration, while applications can choose their own Ollama library or another
provider. Themis does not train models or include model weights in its NuGet
packages; model files and their licenses remain separate.

**RLCD** (Reinforcement Learning for Calibrated Decisions) is a model-training
approach for calibrated decisions, separate from Themis. Themis provides
inference and does not implement RLCD training. See the
[RLCD paper](https://arxiv.org/abs/2609.29429) for the method.

## Choose a package

Most applications can start with `Themis`; its dependencies are resolved
transitively. Add another package only when you need that integration:

| Package | Add it when you need |
| --- | --- |
| `Themis` | The usual starting point: dependency-injection registration and default runtime configuration. |
| `Themis.Maf` | The Microsoft Agent Framework and `IChatClient` adapter for conversational inference. |
| `Themis.Inference.Ollama` | Typed decisions through Ollama's System One API, without ONNX Runtime or tokenizer dependencies. |
| `Themis.Inference.Gguf` | RLCD GGUF decision inference, GGUF packing, and llama.cpp chat-completions inference without ONNX Runtime. |
| `Themis.Inference.Foundry` | Typed decisions from a remote Foundry model that supports strict structured JSON output. |
| `Themis.Inference.WinML` | Optional Windows ML execution-provider discovery in a Windows-targeted app. |
| `Themis.Inference.QNN` | Preview Qualcomm QNN NPU selection through Windows ML in a Windows-targeted app. |
| `Themis.Inference.OpenVINO` | Preview OpenVINO execution-provider integration for Intel GPU/NPU inference. |
| `Themis.Inference.Cuda` | Preview NVIDIA CUDA execution-provider integration for ONNX inference on Linux x64. |
| `Themis.Inference.TensorRT` | Experimental preview NVIDIA TensorRT provider for ONNX inference on Linux x64. |
| `Themis.Inference.MIGraphX` | Preview AMD MIGraphX plugin integration for ONNX inference on Linux. |
| `Themis.Inference.WebGpu` | Preview native WebGPU plugin integration for ONNX inference on Linux x64. |
| `Themis.Inference.CoreML` | Preview Core ML execution-provider integration for Apple Silicon. |
| `Themis.Inference` | Direct access to inference providers, artifact handling, and model packers. |
| `Themis.Inference.Shared` | Shared implementation utilities, published as a transitive dependency of inference packages. |
| `Themis.Core` | Lower-level routing, provider abstractions, and model-packing contracts. |
| `Themis.Common` | Shared request, response, and typed-answer contracts. |
| `Themis.Ai.Skills` | Optional, content-only agent skills for Copilot CLI, Claude Code, and compatible tools; not a runtime dependency. |

The `Themis.Inference.*` prefix groups optional inference integrations; the
suffix names the integration boundary, not one uniform hardware or software
category. `OpenVINO`, `QNN`, and `Cuda` identify execution-provider or compute
platform integrations (`Cuda` is the NVIDIA software platform used for GPU
execution). `Ollama` identifies a System One server integration, while `Gguf`
identifies a model format and the related packing and inference providers in
that package.

## Package support

CoreML, CUDA, MIGraphX, OpenVINO, QNN, TensorRT, and WebGPU are published
with a `-preview` suffix alongside stable package releases, for example
`2.2.2-preview`. Their stable package versions remain excluded until promotion.
Consumers must explicitly request or enable a prerelease version; the suffix
communicates validation status and is not a hardware or model support claim.
NuGet versions are immutable, so another preview build requires a normal
package-version bump.

If a Themis NuGet package has a restore, build, or runtime problem, please open
an issue in the [Rldc issue tracker](https://github.com/ESQ0RPI0/Rldc/issues).
Include the package ID and version, target framework, operating system, and the
relevant error message. For accelerator issues, also include the execution
provider, ONNX Runtime package, GPU/NPU model, and driver version. The
maintainer's [GitHub profile](https://github.com/ESQ0RPI0) is linked from every
NuGet package's project metadata.

The runtime packages target .NET 10; `Themis.Inference.WinML` and
`Themis.Inference.QNN` target Windows. QNN dynamically uses Microsoft's Windows
ML execution-provider catalog and requires Windows 11 24H2+ plus a supported
Snapdragon X Elite/X Plus NPU and driver. Themis' QNN provider selection and
package have not been validated on Qualcomm hardware; see the
[QNN package guide](src/Themis.Inference.QNN/README.md) and
[GPU/accelerator support matrix](docs/gpu-accelerator-support.md) before
deployment.
`Themis.Inference.OpenVINO` targets `net10.0` and its upstream plugin package
provides Windows x64 and Linux x64 native assets. Intel GPU/NPU execution has
not been validated on every supported device/driver combination; check the
OpenVINO package guide and publish with the matching runtime identifier to
include native assets. Verify execution on target hardware.
`Themis.Inference.Cuda` is also an optional `net10.0` package, limited to
Linux x64 native assets. It selects ONNX Runtime's CUDA provider and requires
a compatible NVIDIA driver, CUDA, and cuDNN installation. Linux GPU execution
has not yet been validated on target hardware. See the package guide and GPU
support matrix before deployment.
`Themis.Inference.TensorRT` is an experimental `net10.0` Linux x64 prototype
that selects classic ONNX Runtime TensorRT first and CUDA for unsupported
graph partitions. The ONNX Runtime 1.31.0 Linux GPU package links CUDA 13,
cuDNN 9, and TensorRT 10 shared-library ABIs; the host must provide compatible
native runtimes and driver. Engine and timing caches are disabled by default.
The package is published as a NuGet prerelease. No TensorRT hardware, model,
native deployment, or performance combination has been validated. See
its [guide](src/Themis.Inference.TensorRT/README.md) and the GPU support
matrix; publication is not a support claim.
`Themis.Inference.MIGraphX` registers an externally supplied ONNX Runtime
plugin built for the managed runtime version used by Themis. It targets Linux;
ROCm/MIGraphX binaries and their dependencies are not bundled. The AMD
MIGraphX hardware path has not been validated in this repository. The
registered plugin remains loaded for the process lifetime. See the package
[guide](src/Themis.Inference.MIGraphX/README.md) and GPU support matrix before
deployment.
`Themis.Inference.WebGpu` is an optional Linux x64 prototype using
`Microsoft.ML.OnnxRuntime.EP.WebGpu` 0.4.0. The plugin package declares ONNX
Runtime 1.24.4 as its minimum compatible core version; Themis uses 1.31.0.
The target system must provide a Vulkan loader. The package is published as a
NuGet prerelease; hardware and licensing validation remain
outstanding. WebGPU hardware execution is not a support claim. See its
[guide](src/Themis.Inference.WebGpu/README.md) and the GPU support matrix.
`Themis.Inference.CoreML` is an optional `net10.0` prototype for macOS 12+
arm64 (Neural Engine selection requires macOS 13+). The host must provide a
matching ONNX Runtime native library built with Core ML support; this package
does not bundle native assets. The package is published as a NuGet prerelease,
but Apple-hosted, signing, package, and hardware validation remain outstanding.
See its [guide](src/Themis.Inference.CoreML/README.md) and the GPU support
matrix; preview publication is not a support claim.
`Themis.Inference.Shared` is published to satisfy provider-package dependencies
and contains shared implementation utilities; it is not intended as a
directly referenced application API.
See the [GPU and accelerator support matrix](docs/gpu-accelerator-support.md)
for current provider coverage, unvalidated candidates, and hardware evidence.
`Themis.Ai.Skills` contains portable instructions only and has no runtime
assemblies or dependencies. The repository also contains `Themis.Engine`
(application-input mapping and queued command handling) and `Themis.ModelTools`
(model packing and local diagnostics). Those projects are not published as
NuGet packages.

### Install agent skills

Install `Themis.Ai.Skills` from NuGet, then copy a complete skill folder from
the package's `contentFiles/any/any/skills` directory into a location recognized
by your agent. The package does not automatically change project files or
agent settings.

For Copilot CLI, use `copilot skill add <skill-directory>` or copy the folder
to `.github/skills`, `.claude/skills`, or `.agents/skills` in a project. For
Claude Code, copy it to `.claude/skills` in a project or `~/.claude/skills` for
user-level use. The package README includes the package-cache path and complete
installation steps.

## Package migration

Package IDs, .NET namespaces, public symbols, and model-path environment
variables differ between earlier releases and the current packages. Previously
published package IDs remain separate NuGet packages. See the
[major-version migration notes](docs/versioning-and-compatibility.md#major-version-migration)
for removed compatibility APIs and data formats. The serialized `extras.rldc` namespace,
`rldc.usage` chat-usage property, and existing local GGUF artifact directory
are intentionally retained to preserve data and wire compatibility.

## Get started

Install the main package:

```powershell
dotnet add package Themis
```

Then point the service registration at a prepared Themis-compatible ONNX bundle:

```csharp
services.AddThemis(options =>
{
    options.ModelBundleDirectory = @"C:\models\support-triage";
});
```

The bundle must already contain the model, tokenizer, and Themis manifest; Themis
does not download or prepare a model in this configuration. See
[Configure a model](#configure-a-model) for local paths and download options,
or the [ModelTools guide](examples/Themis.ModelTools/README.md) to prepare a
supported bundle. If you are using conversational inference, add `Themis.Maf`
only when you need the MAF adapter and register a conversational provider of
your choice (for example, a third-party library configured for a local Ollama
server).

## Logging and diagnostics

Themis emits structured events through `Microsoft.Extensions.Logging` categories
for routing, model loading, inference-provider setup, model acquisition, and
ModelTools commands. Events carry operational fields such as model ID,
provider, route reason, question count, token counts, latency, and exceptions.
Per-request details are logged at `Debug`; routine model and provider
lifecycle events use `Information`. Fallbacks and recoverable cache/stream
conditions use `Warning`, while failures include the exception at `Error`.
Request state, prompts, tool arguments, and answer content are not logged.

Themis libraries depend only on logging abstractions and do not select or
configure a logging provider. Configure sinks in the host; this keeps the same
events available to console, Serilog, OpenTelemetry, ELK, or other providers:

```csharp
builder.Logging.AddConsole();
builder.Services.AddThemis(options =>
{
    options.ModelBundleDirectory = @"C:\models\support-triage";
});
```

Install and configure the provider package appropriate for the host when
using a sink other than the host's defaults. Filter `Debug` events to control
the volume of per-request diagnostics.

## NuGet releases

CI builds and tests pull requests and pushes to `master`. On pushes to
`master`, the release workflow processes unhandled version directives and
updates the shared package version and root `changelog.md` as needed. Changelog
entries use the marked commits' subjects; version and changelog changes are
committed by the Actions bot.

Use one of `#patch`, `#minor`, or `#major` to update the shared package version
without publishing a release. The change is written to `Directory.Build.targets`
and the commit subject is added to `changelog.md`. For example:

```text
Add provider capability #minor
```

Add `[RELEASE]` to publish all packages at the version currently stored in
`Directory.Build.targets`, without changing that version:

```text
[RELEASE] Publish current package version
```

Combining `[RELEASE]` with one version marker both updates the version and
publishes at the updated version:

```text
[RELEASE] Add provider capability #minor
```

Patch increments the patch component, minor increments the minor component
and resets patch, and major increments major and resets minor and patch. A
major bump from `0.x` advances to `1.0.0`. When several unhandled commits are
processed together, the highest bump is applied once; a commit may contain at
most one recognized bump marker. Stable packages use the shared version;
designated preview packages use that version with a `-preview` suffix.
Successful `[RELEASE]` processing publishes both package groups and creates a
matching `v<package-version>` GitHub release/tag. Pull requests run validation
only and do not update the version or changelog.

Before enabling publishing, configure NuGet.org Trusted Publishing for owner
`ESQ0RPI0`, repository `Rldc`, workflow file `release.yml`, and GitHub
environment `release`. Add the NuGet.org profile username as the repository
secret `NUGET_USER`; no long-lived NuGet API key is stored in GitHub. Protect
the `master` branch and allow the GitHub Actions bot to push the workflow's
version/changelog updates. Restrict release permissions so only reviewed
commits can request publication. Scope the NuGet policy to the Themis package
IDs and allow publishing new packages and versions. Restrict the GitHub
`release` environment to `master`; configure environment approvals if releases
should require manual approval.

## Framework and dependency support

Themis currently targets `net10.0`; Windows-specific packages and tools target
`net10.0-windows10.0.18362.0`. The supported framework/SDK matrix and its
validation are maintained in
[the framework support policy](docs/versioning-and-compatibility.md) and
`.ci/support-policy.json`. Themis does not currently declare a `net11.0` target;
that line remains a candidate until its projects, dependencies, CI, package
assets, and consumer scenarios are assessed and validated.

Dependency upgrades must preserve supported framework lines unless a deliberate
support-policy decision approves a minimum-framework change. Review dependency
requirements, package assets, security advisories, behavior changes, and
consumer migration impact before upgrading. See the support policy for the
framework adoption gates and local validation commands.

## Run tests

From the repository root, run the model-independent test suite. This stores
generated build files under the ignored `artifacts` directory:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory!=ModelIntegration&TestCategory!=OllamaIntegration&TestCategory!=RlcdGgufIntegration&TestCategory!=LlamaCppChatIntegration&TestCategory!=OpenVINOIntegration&TestCategory!=MIGraphXIntegration"
```

Run model integrations separately when network access and the model storage
space are available. They download pinned full-precision and INT8 bundles on
first use:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=ModelIntegration"
```

The Engine end-to-end tests use the same pinned ONNX bundle and production
inference registration. They are also categorized as `EngineIntegration`; run
only those tests with:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=EngineIntegration"
```

Deterministic Engine behavior tests that do not require model inference remain
in the `EngineUnit` category and run with the model-independent suite.

The ONNX integrations cache under `THEMIS_MODEL_PATH` when it is set, or under
`%LOCALAPPDATA%\Rldc\test-models` otherwise. The full-precision default bundle
is large. The INT8 test uses a separate smaller bundle and is not described as
FP8 because no compatible public FP8 RLCD export was available when these
tests were added.

The real-model ONNX integration tests share one artifact bundle and ONNX
provider for the test process. The fixture initializes them on first setup,
serializes inference calls, and disposes the provider at assembly cleanup.
This limits peak test memory without changing individual inference results.
The randomized-choice benchmark reports shared-provider startup, warmup,
sampled managed/process memory, and latency distribution summaries; memory is
diagnostic output, not a fixed pass/fail threshold. To run one benchmark row:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "Name~100 iterations"
```

The Windows ML tests have a single Windows target framework. Select GPU tests
by category; no environment-variable switch is required. The WinML test
confirms model execution on an available GPU provider, and the DirectML test
specifically checks DirectML when it is registered. Tests are inconclusive
when their required provider is unavailable:

```powershell
dotnet test .\tests\Themis.Tests.WinML\Themis.Tests.WinML.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=WinMLIntegration"

dotnet test .\tests\Themis.Tests.WinML\Themis.Tests.WinML.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=DirectMLIntegration"

dotnet test .\tests\Themis.Tests.WinML\Themis.Tests.WinML.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=QNNIntegration"
```

The QNN integration test requires a registered QNN NPU, runs the pinned typed
decision model, and checks the ONNX Runtime profile for QNN-assigned nodes. It
is inconclusive when the Windows ML catalog or compatible NPU is unavailable;
it does not turn a missing provider into a passing inference test.

The CPU RLCD integration test and this Windows ML test use the same pinned
bundle and typed request. The GPU test confirms GPU execution and verifies
that `LayerNormalization` nodes ran on a GPU provider. This prevents CPU
fallback from masking DirectML failures. Compare their outputs without
machine-specific timing thresholds. GPU performance measurement is kept in
the benchmark tests solution. The RLCD ONNX packer corrects the pinned export's stale
dynamic reshape metadata using the bundle's sequence length and a batch size of
one; cached integration bundles receive the same correction. Windows ML
may install a provider during initialization; DirectML is preferred when
exposed by the system, which is the relevant GPU path for Radeon RX 6000-series
hardware.
DirectML inference calls are serialized and use synchronous ONNX Runtime runs
on background workers instead of `RunAsync`, which can hang with this provider.

The optional OpenVINO integration test registers the plugin, requires an
OpenVINO GPU or NPU, runs the pinned RLCD decision model, and checks the ONNX
profiling trace for OpenVINO-assigned nodes. It is inconclusive when the
OpenVINO GPU/NPU is unavailable; registration, inference, or device-execution
failures remain test failures when a device is present:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=OpenVINOIntegration"
```

The optional MIGraphX integration test requires Linux and an ONNX Runtime
compatible MIGraphX plugin library. Set `THEMIS_MIGRAPHX_EP_LIBRARY` to its
absolute path before running the test. The test requires a MIGraphX GPU,
checks typed answers, and verifies MIGraphX-assigned nodes in the ONNX Runtime
profile; it is inconclusive when the plugin or GPU is unavailable:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=MIGraphXIntegration"
```

The optional WebGPU integration test targets Linux x64 with a system Vulkan
loader. It requires a WebGPU GPU, checks typed answers, and verifies
WebGPU-assigned nodes in the ONNX Runtime profile; it is inconclusive when the
Vulkan loader or WebGPU GPU is unavailable:

```powershell
dotnet test .\tests\Themis.Tests.WebGpu\Themis.Tests.WebGpu.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=WebGpuIntegration"
```

Run the optional Ollama System One integration by itself with a local server
running. It uses `laya:latest` by default and verifies that the model returns a
typed decision; set `THEMIS_OLLAMA_SYSTEM_ONE_MODEL` to use another local
model. If Ollama or the selected model is unavailable, the test is
inconclusive. A model that is installed but not compatible with System One
fails the test. The integration category also verifies a 50-question,
single-request batch.

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=OllamaSystemOneIntegration"
```

Run the optional Ollama System One performance test separately. It performs
one warm-up and 50 sequential measured inferences, reporting latency
percentiles and throughput without imposing a hardware-dependent threshold:

```powershell
$env:THEMIS_OLLAMA_SYSTEM_ONE_MODEL = "laya:latest"
dotnet test .\benchmarks\Themis.BenchmarkTests\Themis.BenchmarkTests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=OllamaSystemOnePerformance" `
  --logger "console;verbosity=detailed"
```

The benchmark tests are grouped in `benchmarks\Themis.Benchmarks.slnx`.
The Windows GPU benchmark project is opt-in and requires compatible Windows ML
GPU hardware and the pinned model bundle:

```powershell
dotnet test .\benchmarks\Themis.BenchmarkTests.WinML\Themis.BenchmarkTests.WinML.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=GpuPerformance" `
  --logger "console;verbosity=detailed"
```

The optional RLCD GGUF integration uses a pre-packed bundle and a compatible
external llama.cpp embeddings server. Set `THEMIS_RLCD_GGUF_MODEL_PATH` to the
bundle directory and optionally override the endpoint with
`THEMIS_RLCD_GGUF_ENDPOINT`:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=RlcdGgufIntegration"
```

The optional llama.cpp chat integration uses an externally managed server and
does not download model weights. Set `THEMIS_LLAMACPP_CHAT_ENDPOINT` to its
OpenAI-compatible chat-completions URL and optionally set
`THEMIS_LLAMACPP_CHAT_MODEL` to the configured server alias:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=LlamaCppChatIntegration"
```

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

services.AddThemis(options =>
{
    options.Model = "laya-production";
    options.DefaultModel = "laya-onnx";
});
services.AddThemisEngine();

var mapper = serviceProvider.GetRequiredService<IThemisMapper<Ticket>>();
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
        return new ThemisMappingContract<Ticket>(request, "queue");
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
        return new ThemisMappingContract<Ticket>(request, "urgency");
    })
    .Complete();

using var engineScope = serviceProvider.CreateScope();
var result = await engineScope.ServiceProvider.GetRequiredService<IThemisHandler>()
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

### Inference batching

A `DecisionRequest` represents one state and can contain multiple named
questions. Ollama System One sends those questions in one request, BPE-based
ONNX contracts batch them in one model run, and RLCD GGUF sends their token
sequences together to the llama.cpp embeddings endpoint. RLCD ONNX batches
questions only when the bundle's `rlcdModelContract.supportsQuestionBatching`
capability is enabled; it defaults to false because dynamic input dimensions
alone do not prove that the graph supports batches. The DirectML batch-size-one
override applies only when that capability is disabled.

These are same-state question batches. To evaluate separate states, use the
router batch API: it routes every request independently with bounded
concurrency, preserves result order, and reports request-specific inference
failures on each result. This API does not imply that a provider makes one
vectorized model call across those states:

```csharp
var outcomes = await router.PredictBatchAsync(requests, maxConcurrency: 4);
foreach (var outcome in outcomes)
{
    if (outcome.Error is { } error)
    {
        logger.LogError(error, "Decision request {Index} failed", outcome.Index);
        continue;
    }

    var response = outcome.Response
        ?? throw new InvalidOperationException("A successful batch item has no response.");
    ProcessDecision(response);
}
```

`maxConcurrency` defaults to `1` and must be positive. Increasing it permits
overlapping provider calls that share the configured provider/session where
supported; provider-specific limits still apply. Batch argument/routing
validation, cancellation, and shared batch-initialization failures abort the
operation. Request-specific provider failures are reported on their item
instead.
This API does not promise that separate states are fused into one model
execution: providers without a native multi-state batch path receive separate
inference calls, bounded by `maxConcurrency`.

The `Themis.Engine.Extensions` namespace also exposes
`HandleIndependentBatchAsync`. Each input gets its own processing scope and
answer history, so mapping decisions for one input cannot consume another
input's previous answers. The method returns one ordered success/error
outcome per input. Use it only for independent inputs;
`HandleManyAsync` and `HandleDetailedAsync` retain their existing ordered
sequence semantics for workflows with shared history, hooks, repetitions, or
break directives.

## Microsoft Agent Framework

`AddThemisMaf` registers Themis and its MAF adapter. Configure both option sets and
register required provider abstractions through its service callback:

```csharp
services.AddThemisMaf(
    maf =>
    {
        maf.Model = "english";
        maf.Temperature = 0.2;
        maf.MaxOutputTokens = 512;
        maf.TopP = 0.9;
        maf.EnableToolCalls = true;
        maf.EnableStructuredOutput = true;
        maf.EnableStreaming = true;
    },
    configureThemis: themis => themis.Model = "laya-production",
    configureServices: registrations =>
        registrations.AddSingleton<IInferenceProvider, MyConversationalProvider>());
```

The MAF options are defaults; `ChatOptions.ModelId`, temperature, maximum
output tokens, and top-p explicitly supplied through
`Microsoft.Extensions.AI.ChatOptions` take precedence for each request. The
MAF integration requires an `IInferenceProvider` for conversational inference.
Applications can also replace `IThemisMafProvider` or `IChatClient` through the
service callback. Typed decision inference uses a separate, opt-in keyed
connector backed by `IDecisionInferenceProvider`:

```csharp
services.AddThemisDecisionMaf(
    "decision",
    configureServices: registrations =>
        registrations.AddSingleton<IDecisionInferenceProvider, MyDecisionProvider>());
```

That keyed `IChatClient` accepts one user text message whose body is a JSON
`DecisionRequest` (`state`, `centralQuestion`, and `questions`, with optional
`model`, `task`, `lang`, and `extras`), plus optional text-only System messages.
System message text is added, in order, to `extras.maf.systemMessages`; existing
extras are preserved, and an existing `maf.systemMessages` array is extended.
Its assistant text is JSON with the structurally preserved user request under
`request` and the typed result under `decision`.
`ChatOptions.ModelId` overrides the request model. This connector is not a
natural-language generator and explicitly rejects conversation history, MAF
tool options, generation options, and streaming.

To expose typed inference as a callable function for a separate generative MAF
agent, register a model-pinned agent and its keyed function:

```csharp
services.AddThemisDecisionAgent(
    "risk",
    model: "decision-model",
    configureServices: registrations =>
        registrations.AddSingleton<IDecisionInferenceProvider, MyDecisionProvider>());
services.RegisterThemisAsTool("risk", "evaluate_decision", "Evaluates a structured decision request.");
```

`RegisterThemisAsTool` accepts one `requestJson` string and returns the echoed
JSON request with the typed decision. It does not create a generative MAF agent
or its tool-selection loop.

The ONNX and RLCD GGUF decision providers, like Ollama System One when used for
Themis, return structured decision answers rather than generated chat
messages or tool-call requests. The GGUF decision path uses llama.cpp to obtain
token embeddings and applies a local decision head; it does not use a
text-generation endpoint. `Themis.Engine` orchestrates themis, so an
Engine-level tool loop cannot add tool calling to these decision providers.
Tool calling requires a conversational generation provider implementing
`IInferenceProvider`; the llama.cpp chat provider supports it.

Tool calls, JSON response formats, and true streaming are opt-in through
`ThemisMafOptions`; all are disabled by default to preserve the existing
text-only, buffered behavior. The llama.cpp provider supports tools and JSON
response formats but does not implement streaming. Capabilities of other
providers depend on the library and implementation selected by the application.
Requests for unsupported content, tool modes, response formats, or provider
capabilities fail with a descriptive `NotSupportedException` instead of being
silently dropped. `ChatOptions.ModelId`, temperature, maximum output tokens,
top-p, stop sequences, seed, and provider-neutral frequency/presence penalties
are forwarded per request when supplied; the selected provider determines which
options it supports.
Non-streaming responses expose token usage through `ChatResponse.Usage`.
Streaming token usage is attached to the final `ChatResponseUpdate` as the
`rldc.usage` additional property because the current update contract has no
standard usage member.

## Configure a model

For an already prepared local ONNX bundle, use its absolute directory. The
composition root validates the bundle and derives the default route from its
manifest model ID:

```csharp
services.AddThemis(options =>
{
    options.ModelBundleDirectory = @"E:\models\mattepiu-laya-onnx";
    options.Rlcd.PromptAndOptionsTokenBudget = 160;
    options.Rlcd.MaximumTokensPerOption = 40;
});
```

The default ONNX provider uses `ThemisOptions.Rlcd` to configure text
preprocessing. The defaults are a combined 192-token prompt/options budget and
at most 48 tokens per option. The budget must be at least 16, the per-option
limit must be between 4 and the combined budget, and the combined budget must
leave four positions within the bundle's declared sequence length.

Requests without an explicit model use that single bundle, regardless of
language or task routing. An optional `DefaultModel` or an explicit request
model must match the bundle's manifest `modelId`; it is not the bundle
directory name. For example, the RLCD ONNX packer derives
`modelId: "laya-onnx"` from `Mattepiu/laya-onnx`. This direct-bundle setup does
not require `THEMIS_MODEL_PATH`.

To resolve a local bundle by name or a prepared Hugging Face bundle by URL,
continue to use `ThemisOptions.Model`. Local names require `THEMIS_MODEL_PATH` to
be set to an absolute model-data directory; it is also the root for downloaded
bundle caches. Provider resolution fails explicitly when it is missing or
relative; there is no machine-local or application-base fallback. If
`ThemisOptions.ModelStorageDirectory` is set, it must match this environment
value. Runtime downloads remain opt-in. Direct `ModelBundleDirectory`
configuration does not need `THEMIS_MODEL_PATH`.

```powershell
$env:THEMIS_MODEL_PATH = 'C:\models'
```

The name resolves to `C:\models\laya-production`, which must contain an
Themis-compatible `manifest.json` and ONNX bundle. Missing or incompatible
bundles fail explicitly.

To download a prepared bundle from Hugging Face:

```csharp
using Themis.Inference.Artifacts;

services.AddThemisHuggingFaceModelDownloader();
services.AddThemis(options =>
{
    options.Model =
        "https://huggingface.co/my-org/laya-receptron/tree/<commit-sha>";
    options.HuggingFaceCacheDirectory = "cache";
    options.AllowModelDownloads = true;
});
```

Model downloads are disabled by default. Both downloader registration and
`AllowModelDownloads = true` are required to fetch remote artifacts; otherwise
provide a valid local bundle. The optional cache path must stay beneath
`THEMIS_MODEL_PATH`. Private Hugging
Face credentials are read only from `HF_TOKEN`; supply the secret through the
host environment or a secret manager, not source code.

`AllowModelDownloads` permits fetching missing remote artifacts; it does not
force a download or refresh. A valid cached bundle remains usable without
network access, and a direct `ModelBundleDirectory` is local-only. Model
packing uses its independent `ModelPackRequest.AllowDownload` opt-in.

The repository must contain `manifest.json`, the declared ONNX file, tokenizer,
and any external ONNX data files. The SDK downloads and validates those files
on a cache miss only when downloads are enabled and an `IModelDownloader` is
registered; it does not run a preparation script. If the downloader is
missing, acquisition fails with actionable registration/local-bundle guidance.

For a non-ONNX provider, register an implementation of
`IInferenceProvider` or `IDecisionInferenceProvider` explicitly. Themis does not
register a deterministic provider in production.

For typed decisions from a non-ONNX provider, applications can reference
`Themis.Core` and the selected provider package without registering the default
ONNX runtime or model-artifact services. Register the shared decision router
alongside the provider:

```csharp
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Inference.Ollama.Extensions;

services.AddThemisDecisionRouter(new DecisionRouterOptions("nimble")
{
    RouteUnspecifiedRequestsToDefaultModel = true
});
services.AddThemisOllamaSystemOneDecisionInference(
    options => options.Endpoint = new Uri("http://localhost:11434/"));
```

This uses the same `ThemisDecisionRouter` path as the default ONNX registration.
`AddThemis` remains the convenience entry point for applications that want the
default ONNX services. Conversational `IInferenceProvider` registration remains
separate and is only needed by chat/MAF integrations.

Windows-targeted applications can opt into Windows ML's execution-provider
catalog while continuing to use the same ONNX model bundles and inference
contracts:

```csharp
services.AddThemis(options => options.Model = "laya-production");
services.AddThemisWinML();
```

`AddThemisWinML` is available when targeting
`net10.0-windows10.0.18362.0` or later. Windows ML can download compatible,
certified GPU or NPU execution providers during the first inference; dynamic
hardware-specific providers require Windows 11 version 24H2 or later. The
regular `net10.0` target remains a cross-platform CPU ONNX Runtime path.
If execution-provider initialization fails, the inference call reports the
failure instead of silently falling back to CPU.

The optional `Themis.Inference.OpenVINO` package registers the Intel OpenVINO
plugin for the same ONNX bundles and contracts:

```csharp
services.AddThemis(options => options.Model = "laya-production");
services.AddThemisOpenVINO();
```

By default, `AddThemisOpenVINO()` requires a GPU or NPU and reports an error
instead of silently falling back to CPU. Pass
`new InferenceRuntimeConfiguration { ExecutionPreference = InferenceExecutionPreference.PreferAccelerator }`
to allow ONNX Runtime's default path when no accelerator is available. The
upstream plugin package supplies native assets for Windows x64 and Linux x64;
validate the exact model, device, driver, and runtime on each deployment
target. The integration has not been validated on Intel accelerator hardware
in this repository, so provider registration alone is not a support claim.

ModelTools provides an interactive quick-test flow with no arguments, or
accepts explicit `quick-test` options. The cross-platform tool exercises
typed ONNX decisions and the Engine mapping path on CPU; the neighboring
Windows-targeted tool adds WinML GPU execution and confirms that a GPU
provider actually ran model nodes:

```powershell
$env:THEMIS_MODEL_PATH = 'C:\models'
dotnet run --project .\examples\Themis.ModelTools -- quick-test `
  --bundle laya-production --scenario decision,engine --device cpu

dotnet run --project .\examples\Themis.ModelTools.WinML -- quick-test `
  --bundle laya-production --scenario decision,engine --device gpu
```

Use `--device both` to run the decision and Engine checks on CPU and GPU; a
missing GPU is reported as skipped, never as a CPU-backed GPU success.

Use the optional service callback to select custom implementations of
`IDecisionInferenceProvider`, `IModelArtifactSource`, `IInferenceProvider`,
`IModelRouter`, `IInferenceRuntimeInitializer`, or other Themis services.
Custom registrations made in this callback take precedence over Themis defaults:

```csharp
services.AddThemis(
    options => options.Model = "my-model",
    configureServices: registrations =>
    {
        registrations.AddSingleton<IDecisionInferenceProvider, MyDecisionProvider>();
        registrations.AddSingleton<IModelArtifactSource, MyArtifactSource>();
        registrations.AddSingleton<IInferenceProvider, MyConversationalProvider>();
    });
```

The callback uses standard `IServiceCollection` registration methods, so
applications can choose their own implementation types, factories, instances,
and lifetimes.

Model-packer registration is explicit and keyed. Register the built-in ONNX
packer with `AddThemisOnnxModelPackers()`, the RLCD GGUF packer from
`Themis.Inference.Gguf` with `AddThemisRlcdGgufModelPacker()`, or register a
custom `IModelPacker` under its format key; requesting an unregistered key
fails with a `KeyNotFoundException` rather than selecting an implicit default.

## Prepare an existing ONNX repository

The upstream `receptron/laya-onnx` and `Mattepiu/laya-onnx` repositories are
valid ONNX distributions but are not Themis bundles because they do not contain
`manifest.json`. Prepare one once with the C# tool:

```powershell
$env:THEMIS_MODEL_PATH = 'E:\HuggingFaceModels'
dotnet run --project .\examples\Themis.ModelTools -- pack `
  --source https://huggingface.co/Mattepiu/laya-onnx/tree/a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44 `
  --model-file laya.onnx `
  --tokenizer-file tokenizer.json `
  --output "$env:THEMIS_MODEL_PATH\mattepiu-laya-onnx" `
  --sequence-length 512 `
  --max-options 32 `
  --allow-download true `
  --format rlcd-onnx
```

Hugging Face downloads are opt-in for both model tools and runtime
acquisition. The `rlcd-gguf` packer prepares the pinned
`fr0stbit3/laya-gguf` Q8_0 backbone, safetensors decision head, tokenizer, and
config; see `examples/Themis.ModelTools/README.md` for offline packing and llama.cpp
setup. GGUF artifacts use `THEMIS_RLCD_GGUF_MODEL_PATH` or
`%LOCALAPPDATA%\Rldc\models\laya-gguf`, separate from `THEMIS_MODEL_PATH` and
Ollama storage.

The command copies the existing ONNX graph, external data, tokenizer, and
optional calibration configuration, discovers the graph's input/output names,
calculates hashes, and writes `manifest.json`. It does not convert the model.
Publish the resulting directory to a versioned Hugging Face repository or
place it below `ModelStorageDirectory`.

For a fused Laya export named `model.onnx`, pass `--model-file model.onnx
--config-file rl_agent_config.json`. The packer recognizes the named `logits`
and `act_logits` outputs and includes the matching `model.onnx.data` sidecar
when present. Batching is an artifact contract, not a Laya config setting:
`rlcdModelContract.supportsQuestionBatching` defaults to `false`; set it to
`true` in the packed manifest only after validating batches larger than one
against the graph and each claimed execution provider. If the capability is
disabled, the DirectML path keeps its batch-size-one compatibility override.
If an action-logits output is present, each answer includes its model-specific
signal under `extras.laya.actionProbability`; without that output, the Laya
namespace is omitted. Answer-level `extras` is an arbitrary JSON extension
point for provider-specific metadata.

Validate a prepared bundle and run choice, score, and noul fixtures:

```powershell
dotnet run --project .\examples\Themis.ModelTools -- validate `
  --bundle "$env:THEMIS_MODEL_PATH\mattepiu-laya-onnx"
```

The C# tool replaces the previous Python importer and validation scripts.
There is no Python dependency in the runtime or preparation workflow.

The integration-test fixture uses the same public Mattepiu repository at the
pinned revision above. It downloads the default and INT8 variants on demand,
then reuses the cached bundles from `THEMIS_MODEL_PATH` or
`%LOCALAPPDATA%\Rldc\test-models`.

## Bundle contract

Every bundle uses `manifest.json` schema version `1` and declares:

- `runtime: "onnx"`;
- `contractType`, such as `typed-heads` or `rlcd-v1`;
- the canonical `rlcdContractType: "rlcd-v1"` discriminator for RLCD bundles;
- ONNX model and tokenizer paths;
- contract-specific tensor names and dimensions;
- declared files with optional SHA-256 and byte-length checks.

The RLCD contract uses `input_ids`, `attention_mask`, `marker_pos`,
`marker_mask`, and `qtype`, with decision and action outputs. Bundles use
`rlcdModelContract`; the removed `layaModelContract` and
`contractType: "laya-v1"` forms must be migrated to `rlcd-v1`. Themis performs
RLCD inference and maps the marker logits into typed choice, score, and noul
answers. The optional `supportsQuestionBatching` capability defaults
to false; enable it only for a batch-validated graph. The optional action head
is exposed under `extras.laya.actionProbability` on each answer when the ONNX
graph provides that output. RLCD training is outside Themis.

Raw ONNX, SafeTensors, arbitrary custom Transformers checkpoints, missing
tokenizers, unsupported contracts, invalid paths, and missing manifests are
rejected rather than guessed.

## Licensing

Themis' original source code and documentation are licensed under MIT; see
[`LICENSE`](LICENSE). Each Themis NuGet package declares the `MIT` SPDX license
expression and includes that license text. MIT allows use, modification,
redistribution, and sale, provided the copyright and permission notice remain
with copies or substantial portions. It is provided without warranty or
liability.

That license covers Themis' own work; it does not change the terms for package
dependencies, model weights, tokenizers, or other external assets. The pinned
RLCD ONNX and GGUF sources declare Apache-2.0, and their model files are
acquired separately rather than shipped in Themis NuGet packages. The built-in
packers preserve root-level `LICENSE`, `LICENCE`, `NOTICE`, `COPYING`, and
`COPYRIGHT` files (including common extensions and suffixes) when those files
are present in the source repository. This is a convenience, not a license
check: before redistributing a bundle, verify the terms for every included
artifact and add any required notices that the source does not provide as
files. The optional `Themis.Inference.WinML` package depends on
`Microsoft.Windows.AI.MachineLearning`, which has separate Microsoft terms.

The MIT license is intentionally permissive and is not a promise that every
model or dependency can be redistributed under MIT. Themis does not train models
or grant rights to assets selected by an application author. MIT does not
contain an express patent grant or grant trademark rights. If explicit patent
terms are important, consider Apache-2.0 only after confirming the project has
the rights to relicense every contribution.
