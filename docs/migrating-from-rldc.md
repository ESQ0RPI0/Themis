# Migrating from Rldc

Themis is a breaking rebrand of the library's NuGet IDs, public .NET
namespaces and symbols, project paths, and model-path environment variables.
The supported frameworks, SDK line, runtime requirements, dependency versions,
and inference behavior are unchanged.

## NuGet packages

NuGet package IDs cannot be renamed in place. The previously published IDs
remain separate packages; install the new IDs and remove the old package
references:

| Existing package | New package |
| --- | --- |
| `Rldc` | `Themis` |
| `Rldc.Common` | `Themis.Common` |
| `Rldc.Core` | `Themis.Core` |
| `Rldc.Inference` | `Themis.Inference` |
| `Rldc.Inference.Ollama` | `Themis.Inference.Ollama` |
| `Rldc.Inference.WinML` | `Themis.Inference.WinML` |
| `Rldc.Maf` | `Themis.Maf` |

`Engine`, `ModelTools`, and the test projects are repository projects, not
published packages.

## Source and configuration

Replace the `Rldc.*` namespaces and `Rldc`-prefixed public types, interfaces,
and registration methods with their `Themis.*` / `Themis` names. For example,
use `Themis.Common.Requests`, `ThemisOptions`, and `AddThemis` in place of
their old names.
The breaking rename does not provide old-namespace aliases.

Update model-path environment variables:

| Existing variable | New variable |
| --- | --- |
| `RLDC_MODEL_PATH` | `THEMIS_MODEL_PATH` |
| `RLDC_LAYA_GGUF_MODEL_PATH` | `THEMIS_LAYA_GGUF_MODEL_PATH` |
| `RLDC_LAYA_GGUF_ENDPOINT` | `THEMIS_LAYA_GGUF_ENDPOINT` |

The new variables are required; the library does not fall back to the old
names. Update host, deployment, and local-development configuration together.

## Preserved data and wire contracts

The JSON `extras.rldc` namespace (including `currentResults`) and the
`rldc.usage` Microsoft Agent Framework usage property remain unchanged. They
are serialized/external contract keys, not .NET type or package names.

The default local Laya GGUF artifact directory also remains
`%LOCALAPPDATA%\Rldc\models\laya-gguf` so existing bundles remain discoverable.
Only the environment-variable override has a new name.

## Support and releases

The support matrix remains `net10.0` and
`net10.0-windows10.0.18362.0`, using the .NET 10 SDK. No framework,
dependency, or runtime requirement changes with this rebrand. The shared
package version remains governed by `Directory.Build.targets`; use a `#major`
release directive for the consumer-breaking package/API transition. Existing
`#patch`, `#minor`, `#major`, and `[RELEASE]` processing is unchanged.

Repository links now target `ESQ0RPI0/Themis`. The GitHub repository
rename is a separate hosting action; complete it so the links and remote match.
