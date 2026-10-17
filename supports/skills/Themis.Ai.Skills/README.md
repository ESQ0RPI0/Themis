# Themis.Ai.Skills

This content-only NuGet package provides Themis' portable agent skills:

- `implement-model-packer`
- `implement-inference-provider`
- `onnx-cpu-gpu-inference`
- `solution-quality`

It contains `SKILL.md` files and their accompanying READMEs. It has no runtime
assemblies or package dependencies and is not required by the `Themis` runtime
package. Adding the package to a project makes its content available through
NuGet; it does not modify project or user agent configuration automatically.

## Install from NuGet

Add the package to a .NET project to download it into the global NuGet package
cache:

```powershell
dotnet add package Themis.Ai.Skills
```

The skills are under
`%USERPROFILE%\.nuget\packages\themis.ai.skills\<version>\contentFiles\any\any\skills`
on Windows, or
`$HOME/.nuget/packages/themis.ai.skills/<version>/contentFiles/any/any/skills`
on Linux and macOS. Select a folder containing `SKILL.md` and install or copy
that complete folder to the agent's discovery location.

For Copilot CLI, add a skill directly from its package-cache folder:

```powershell
$skills = Join-Path $env:USERPROFILE ".nuget\packages\themis.ai.skills\<version>\contentFiles\any\any\skills"
copilot skill add (Join-Path $skills "onnx-cpu-gpu-inference")
```

Replace `<version>` with the installed package version. Copilot CLI also
supports project skills in `.github/skills`, `.claude/skills`, and
`.agents/skills`, and user skills in `~/.copilot/skills` or `~/.agents/skills`.
After copying a skill into a directory in an active session, reload skills
using `/skills reload`.

For Claude Code, copy the selected skill folder to `~/.claude/skills` for
user-level use or `.claude/skills` in the project for project-level use. The
portable `SKILL.md` format is shared; each agent still needs the skill in a
directory it discovers.

Do not copy only `SKILL.md` when its sibling files are useful: keep the skill's
directory intact so its README and any future resources remain available.
