# NuGet releases

## Release workflow

CI builds and tests pull requests and pushes to `master`. On pushes to
`master`, the release workflow processes unhandled version directives and
updates the shared package version and root `changelog.md` as needed. Changelog
entries use the marked commits' subjects; version and changelog changes are
committed by the Actions bot.

The release workflow recognizes three package-version bump types:
`#patch`, `#minor`, and `#major`. Use one to update the shared package version
without publishing a release. Conventional Commit prefixes such as `feat:`,
`fix:`, or `docs:` are not release bump types. The change is written to
`Directory.Build.targets` and the commit subject is added to `changelog.md`.
For example:

```text
Add provider capability #minor
```

`[RELEASE]` is a separate publication directive, not a fourth bump type. Add
it to publish all packages at the version currently stored in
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

## Release metadata pull request

The release workflow does not push generated version and changelog changes
directly to `master`. If processing a push changes `Directory.Build.targets`
or `changelog.md`, the workflow opens or updates a pull request from
`automation/release-metadata`. CI validates that pull request; merge it through
the normal branch rules. The resulting push to `master` runs the release
workflow again. Processed commit hashes prevent another version bump, while
the original `[RELEASE]` directive remains effective until the release is
tagged. Publishing therefore happens only after the metadata pull request is
merged.

Release validation packs every stable and preview package, then builds
representative `net10.0` and `net10.0-windows10.0.18362.0` consumers against
the generated packages. This catches package metadata, transitive dependency,
target asset, and setup problems that a solution project build cannot expose.
Hardware inference remains a separate, explicitly reported integration.

Before enabling publishing, configure NuGet.org Trusted Publishing for owner
`ESQ0RPI0`, repository `Themis`, workflow file `release.yml`, and GitHub
environment `release`. Add the NuGet.org profile username as the repository
secret `NUGET_USER`; no long-lived NuGet API key is stored in GitHub. Protect
the `master` branch and allow the GitHub Actions bot to push the workflow's
version/changelog updates. Restrict release permissions so only reviewed
commits can request publication. Scope the NuGet policy to the Themis package
IDs and allow publishing new packages and versions. Restrict the GitHub
`release` environment to `master`; configure environment approvals if releases
should require manual approval. Third-party workflow actions are pinned to
reviewed commit SHAs. Review and advance those SHAs deliberately rather than
replacing them with mutable major tags.
