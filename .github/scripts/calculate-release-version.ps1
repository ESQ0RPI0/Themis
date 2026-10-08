[CmdletBinding()]
param(
	[string]$OutputPath = $env:GITHUB_OUTPUT
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (git rev-parse --show-toplevel).Trim()
if ($LASTEXITCODE -ne 0) {
	throw 'Unable to locate the Git repository root.'
}

$buildTargetsPath = Join-Path $repositoryRoot 'Directory.Build.targets'
[xml]$buildTargets = Get-Content -LiteralPath $buildTargetsPath -Raw
$packageGroup = $buildTargets.Project.PropertyGroup |
	Where-Object { $_.Condition -eq "'`$(RldcNuGetPackage)' == 'true'" } |
	Select-Object -First 1
$packageVersionNode = $packageGroup.SelectSingleNode('Version')
$baseVersion = [string]$packageVersionNode.InnerText
if ([string]::IsNullOrWhiteSpace($baseVersion)) {
	throw "Could not read the package baseline version from '$buildTargetsPath'."
}

$releaseTagPattern = '^v(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)$'
$releaseTags = @(git tag --merged HEAD --list 'v*' --sort=-version:refname)
if ($LASTEXITCODE -ne 0) {
	throw 'Unable to list release tags.'
}
$lastReleaseTag = $releaseTags |
	Where-Object { $_ -match $releaseTagPattern } |
	Select-Object -First 1

if ($lastReleaseTag) {
	$baseVersion = $lastReleaseTag.Substring(1)
	$commitRange = "$lastReleaseTag..HEAD"
}
else {
	$commitRange = 'HEAD'
}

$commitHashes = @(git log --format=%H $commitRange)
if ($LASTEXITCODE -ne 0) {
	throw "Unable to read commits in range '$commitRange'."
}
$commitMessages = foreach ($commitHash in $commitHashes) {
	$message = git show -s --format=%B $commitHash | Out-String
	if ($LASTEXITCODE -ne 0) {
		throw "Unable to read commit message for '$commitHash'."
	}
	$message
}

Import-Module (Join-Path $PSScriptRoot 'ReleaseVersion.psm1') -Force
$plan = Get-RldcReleasePlan -BaseVersion $baseVersion -CommitMessages @($commitMessages)

if ($OutputPath) {
	@(
		"release=$($plan.HasRelease.ToString().ToLowerInvariant())"
		"bump=$($plan.Bump)"
		"version=$($plan.Version)"
		"tag=$($plan.Tag)"
		"base-version=$($plan.BaseVersion)"
		"release-commits=$($plan.ReleaseCommitCount)"
	) | Add-Content -LiteralPath $OutputPath -Encoding utf8
}

if ($plan.HasRelease) {
	Write-Host "Release requested: $($plan.Bump) $($plan.BaseVersion) -> $($plan.Version) from $($plan.ReleaseCommitCount) commit(s)."
}
else {
	Write-Host "No release directives found since '$lastReleaseTag' (baseline $baseVersion)."
}
