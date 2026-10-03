# AI support assets

This folder contains reusable prompts and agent skills that help maintainers
and end users perform specialized work in Rldc. Read the matching
`SKILL.md` before acting on a task it covers; the skill defines the workflow,
contract checks, implementation rules, and expected validation.

Portable skills live below `skills\prompts`. Copy an individual skill folder
to a Copilot user-level `.copilot\skills` directory or a repository-level
`.github\skills` directory to make it available in that scope. Preserve the
folder name and `SKILL.md`; the bundled `README.md` explains the skill's
purpose and transfer steps.
