# Agent skills

## Install agent skills

Install `Themis.Ai.Skills` from NuGet, then copy a complete skill folder from
the package's `contentFiles/any/any/skills` directory into a location recognized
by your agent. The package does not automatically change project files or
agent settings.

For Copilot CLI, use `copilot skill add <skill-directory>` or copy the folder
to `.github/skills`, `.claude/skills`, or `.agents/skills` in a project. For
Claude Code, copy it to `.claude/skills` in a project or `~/.claude/skills` for
user-level use. The package README includes the package-cache path and complete
installation steps.
