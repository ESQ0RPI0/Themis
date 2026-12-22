# Contributing to Themis

Bug reports, documentation fixes, and focused pull requests are welcome. Open
an issue before making a change that affects public APIs, package dependencies,
target frameworks, or model/provider compatibility. Use the repository's pull
request template to record compatibility, dependency, validation, and consumer
impact.

## Build and test

Use the stable .NET 10 SDK and Python 3.13. The Windows-specific projects and
Windows ML tests require Windows. From the repository root, run:

```powershell
python .ci/check_support_policy.py
python -m unittest discover -s .ci -p 'test_*.py' -v
dotnet build .\Themis.slnx --configuration Release --artifacts-path .\artifacts
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --configuration Release `
  --artifacts-path .\artifacts `
  --filter "TestCategory!=ModelIntegration&TestCategory!=OllamaIntegration&TestCategory!=RlcdGgufIntegration&TestCategory!=OpenVINOIntegration&TestCategory!=MIGraphXIntegration"
```

CI also runs model-independent tests on Linux, hardware-independent WinML and
CUDA provider suites, and representative consumers built from packed NuGet
artifacts. Run `python .ci/release.py pack` followed by
`python .ci/validate_package_consumers.py .\artifacts\packages` before changes
that affect package contents, target assets, dependencies, registration, or
documented setup.

Provider and hardware integration coverage is also defined in
[CI](https://github.com/ESQ0RPI0/Themis/blob/master/.github/workflows/ci.yml). Tests that require a model, accelerator, or
platform-specific runtime may not be meaningful on every development machine;
report any exclusions and do not treat a successful build or provider
registration as hardware support evidence.

## Compatibility and release notes

The approved target frameworks and SDKs are listed in
[`.ci/support-policy.json`](https://github.com/ESQ0RPI0/Themis/blob/master/.ci/support-policy.json). Keep that policy, project
targets, CI, and consumer documentation aligned when an approved support line
changes. Do not raise a package's minimum target framework as an incidental
dependency upgrade.

The release workflow manages `changelog.md`; do not edit it manually. Release
versioning and package publication are driven by commit directives and the
workflow in [`.github/workflows/release.yml`](https://github.com/ESQ0RPI0/Themis/blob/master/.github/workflows/release.yml).
