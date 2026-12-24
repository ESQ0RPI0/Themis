<p align="center">
  <img src="https://raw.githubusercontent.com/ESQ0RPI0/Themis/master/assets/images/themis-skills-icon.png" alt="Themis AI Skills" width="96" />
</p>

# Themis.Ai.Skills

`Themis.Ai.Skills` is an optional, content-only NuGet package containing Themis' portable coding-agent skills for **Copilot CLI**, **Claude Code**, and other `SKILL.md`-compatible tools.

It has **no runtime assemblies and no dependencies** — you don't need it to run Themis, and adding it won't touch your project or agent configuration automatically.

## Included skills

| Skill | What it helps your agent do |
| --- | --- |
| `integrate-themis` | Wire Themis into a .NET 10 app (`AddThemis`, `IDecisionSchema`, providers, escalation, lifecycle, evaluation). |
| `implement-inference-provider` | Build a custom `IDecisionInferenceProvider` or ONNX execution-provider integration. |
| `implement-model-packer` | Implement a custom `IModelPacker` for a new model format or source. |
| `onnx-cpu-gpu-inference` | Diagnose, implement, and validate .NET ONNX CPU/GPU inference. |
| `solution-quality` | Keep C# file layout clean and write readable, business-focused tests. |

## Install and activate

Download the package into your global NuGet cache:

```powershell
dotnet add package Themis.Ai.Skills
```

The skill folders live at:

- **Windows**: `%USERPROFILE%\.nuget\packages\themis.ai.skills\<version>\contentFiles\any\any\skills`
- **Linux / macOS**: `$HOME/.nuget/packages/themis.ai.skills/<version>/contentFiles/any/any/skills`

### Copilot CLI

Add a skill directly from the NuGet cache (replace `<version>` with the installed version):

```powershell
$skills = Join-Path $env:USERPROFILE ".nuget\packages\themis.ai.skills\<version>\contentFiles\any\any\skills"
copilot skill add (Join-Path $skills "integrate-themis")
```

You can also copy any skill folder into `.github/skills`, `.claude/skills`, or `.agents/skills` (project-level), or `~/.copilot/skills` / `~/.agents/skills` (user-level). In an active session, run `/skills reload`.

### Claude Code

Copy the complete skill folder into `.claude/skills` (project-level) or `~/.claude/skills` (user-level).

> Keep each skill folder intact (both `SKILL.md` and its sibling files) so nothing gets left behind. You can also copy the folders directly from `supports/skills/prompts/` in the [Themis repository](https://github.com/ESQ0RPI0/Themis/tree/master/supports/skills/prompts).

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).
