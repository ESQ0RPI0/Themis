# Troubleshooting and support reports

Start with the package-specific guide and the
[testing guide](testing.md#testing). Check the package version, target
framework, runtime identifier, native prerequisites, and logs before opening
an issue. Do not include credentials, private model data, personal data, or
unrelated third-party information.

## Package report checklist

Copy this checklist into the
[bug-report form](https://github.com/ESQ0RPI0/Themis/issues/new?template=bug_report.yml):

- **What happened and what was expected:** concise observed-versus-expected
  behavior.
- **Package ID and exact version:** for example, `Themis`, `Themis.Verdict.Tool`,
  or an optional provider package and version. State whether NuGet prereleases
  were enabled.
- **Environment:** target framework, .NET SDK/runtime, operating system,
  architecture/RID, and application host details relevant to the failure.
- **Minimal reproduction and full error output:** the smallest code or command
  plus the complete exception, stack trace, restore/build output, or relevant
  log entry. Redact secrets and private state.
- **Model and provider:** exact model/bundle revision, provider registration,
  selected provider, and whether the issue occurs on CPU or accelerator.
- **Accelerator details, when applicable:** execution provider, ONNX Runtime
  package and version, GPU/NPU model, driver version, and vendor runtime
  versions.
- **Validation already performed:** whether the issue reproduces in a clean
  restore/build, model-independent test, package consumer, or relevant
  [integration test](testing.md).

For structured events and safe log categories, use the
[logging and diagnostics guide](logging-and-diagnostics.md). For hardware
evidence and provider-specific caveats, use the
[GPU and accelerator support matrix](gpu-accelerator-support.md).

## Security reports

Do not report a suspected vulnerability in a public issue or pull request.
Follow the private process in the [repository security policy](https://github.com/ESQ0RPI0/Themis/blob/master/SECURITY.md).
