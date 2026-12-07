# Project images and NuGet package icons

This directory holds the three canonical image assets used across Themis packages and READMEs:

| File | Used by |
| --- | --- |
| `themis-icon.png` | Default NuGet icon for all Themis library packages and the root repository README |
| `themis-verdict-icon.png` | NuGet icon and README header for `Themis.Verdict.Tool` (Verdict CLI) |
| `themis-skills-icon.png` | NuGet icon and README header for `Themis.Ai.Skills` (portable agent skills) |

## How wiring works

`Directory.Build.targets` sets `<ThemisPackageIconFile>` to `assets\images\themis-icon.png` by default.
`Themis.Verdict.Tool.csproj` overrides it to `themis-verdict-icon.png`, and `Themis.Ai.Skills.csproj`
overrides it to `themis-skills-icon.png`.

Both `<PackageIcon>` and the packed `<None>` item are guarded with `Condition="Exists('$(ThemisPackageIconFile)')"`,
so `dotnet pack` and `.ci/release.py pack` automatically embed the matching icon in every `.nupkg`.

## NuGet icon requirements

- Format: PNG (preferred) or JPEG
- Recommended size: `128x128` to `256x256` pixels (square)
- Maximum file size: `1 MB` (all three icons in this folder are sized to `256x256` PNG, ~130 KB each)

## Adding headers to READMEs

Once the three PNG files are committed to `master`, add the matching line at the top of each README
(NuGet.org requires absolute `https://` URLs for images in package READMEs):

- Root & core packages:
  ```markdown
  <img src="https://raw.githubusercontent.com/ESQ0RPI0/Themis/master/assets/images/themis-icon.png" alt="Themis" width="96" />
  ```
- Verdict (`tools/Themis.Verdict.Tool/README.md`):
  ```markdown
  <img src="https://raw.githubusercontent.com/ESQ0RPI0/Themis/master/assets/images/themis-verdict-icon.png" alt="Themis Verdict" width="96" />
  ```
- Agent skills (`supports/skills/Themis.Ai.Skills/README.md`):
  ```markdown
  <img src="https://raw.githubusercontent.com/ESQ0RPI0/Themis/master/assets/images/themis-skills-icon.png" alt="Themis AI Skills" width="96" />
  ```
