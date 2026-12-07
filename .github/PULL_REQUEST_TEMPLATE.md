## Compatibility and support

- Affected target framework(s):
- Support status (`supported`, `candidate`, or `not supported`):
- Does this change raise a consumer's minimum framework? If yes, explain the approved decision:

## Dependency changes

- Packages and versions changed:
- Compatibility/security rationale and evidence:
- Effect on each supported framework line:

## Quality evidence

- [ ] `python .ci/check_support_policy.py`
- [ ] `python -m unittest discover -s .ci -p 'test_*.py' -v`
- [ ] Relevant .NET build and tests completed for affected targets
- [ ] Package assets or consumer restore/build checked when package compatibility changes
- Test exclusions, failures, or unverified targets:

## User impact

- [ ] README and migration guidance updated if consumer-visible behavior or support changed (`changelog.md` is managed by the release workflow)
- Breaking changes or upgrade steps:
