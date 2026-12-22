COPILOT DOCUMENT

# User experience improvement backlog

This is a discovery backlog, not a commitment to change product contracts.
Priorities are based on the current onboarding and package documentation; they
should be revisited with feedback from application developers.

| Priority | Opportunity | User impact and evidence | Effort / risk |
| --- | --- | --- | --- |
| High | Add a local-ONNX first-15-minutes path from install to a typed decision, including how to obtain or prepare a compatible model bundle and what success looks like. | The runnable support-triage example now covers a remote Jev provider; the README's local ONNX quick start still assumes a prepared bundle with a manifest. A paired local path would cover the default runtime without implying models ship with packages. | Medium. Documentation and sample maintenance; keep model acquisition opt-in and make licensing and storage prerequisites explicit. |
| High | Add an interactive package/provider selector or compact decision table keyed by deployment goal, target platform, prerequisites, and stable/preview status. | The package catalog covers many distinct adapters, transports, and accelerator options. Users can choose more confidently when package selection starts from a scenario rather than a package name. | Medium. Documentation first; a future interactive selector would add maintenance and deployment complexity. |
| Medium | Expand Verdict's bundle diagnostics with actionable environment and compatibility guidance, such as a clear next step for missing files, incompatible model IDs, or unavailable execution providers. | Verdict already has `diagnose bundle`; users still need to interpret local model and provider prerequisites across package guides. Better diagnostics could shorten the path from failure to correction. | Medium-high. Requires careful distinction between configuration errors, unsupported hardware, and provider-originated failures; preserve existing exception and exit-code contracts. |
| Medium | Add a dataset preflight/report mode that validates JSONL cases and summarizes question kinds, missing values, and class balance before loading a model. | Evaluation datasets are user-supplied and their metrics are only as useful as their confirmed labels. A preflight can catch formatting and sampling issues without implying that synthetic examples prove model quality. | Medium. CLI behavior and output format need design; keep validation offline and avoid exposing dataset contents in logs. |
| Medium | Add more small, runnable application samples for local and remote-provider paths, with explicit prerequisites and expected output. | The new support-triage sample demonstrates typed routing and scoring with a remote provider; additional samples can cover other common deployment paths without forcing every reader through accelerator-specific setup. | Medium. Sample upkeep across supported SDK/package versions; use stable packages and avoid model- or hardware-dependent CI unless marked optional. |
| Low | Make troubleshooting and support-report templates easy to find from each setup and provider guide. | The package catalog already requests package/version, TFM, OS, provider, hardware, and driver details for reports; repeating a concise checklist near setup errors can reduce support back-and-forth. | Low. Documentation maintenance only. |

## Discovery evidence

- The main README describes a prepared ONNX bundle as the default quick-start
  prerequisite and links to configuration and Verdict; the new runnable sample
  covers the remote-provider path.
- The package catalog distinguishes stable from preview accelerator packages
  and documents target/runtime prerequisites.
- Verdict supports offline bundle diagnosis and dataset evaluation with quality
  gates; its current scope is local ONNX.
- The evaluation docs explicitly caution that synthetic fixtures validate
  format and plumbing, not real-world model quality.

No customer data was used in this review. Validate these opportunities with
users before selecting any new product behavior.

## Documentation patterns sampled

The official Microsoft.Extensions.AI and Polly documentation emphasizes
task-oriented getting-started material, runnable code, integration choices,
concepts, and operational guidance alongside API reference. The site should
preserve that separation: the support-triage sample demonstrates a complete
path, while package, configuration, testing, compatibility, and diagnostics
guides answer follow-up questions. Future additions should be driven by issues
and user feedback rather than copying another library's feature set.

- [Microsoft.Extensions.AI documentation](https://learn.microsoft.com/en-us/dotnet/ai/microsoft-extensions-ai)
- [Polly documentation](https://www.pollydocs.org/)
