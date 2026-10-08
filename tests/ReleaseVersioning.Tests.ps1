$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot '..\.github\scripts\ReleaseVersion.psm1') -Force

function Assert-Equal {
	param([object]$Expected, [object]$Actual, [string]$Name)
	if ($Expected -cne $Actual) {
		throw "$Name failed. Expected '$Expected', got '$Actual'."
	}
}

function Assert-Throws {
	param([scriptblock]$Action, [string]$Name)
	try {
		& $Action
	}
	catch {
		return
	}
	throw "$Name failed. Expected an exception."
}

$patch = Get-RldcReleasePlan '0.1.0-preview.1' @('[RELEASE] fix #patch')
Assert-Equal '0.1.1' $patch.Version 'patch bump from preview baseline'
Assert-Equal 'patch' $patch.Bump 'patch marker'

$minor = Get-RldcReleasePlan '0.1.0' @('[RELEASE] feature #minor')
Assert-Equal '0.2.0' $minor.Version 'minor bump'

$major = Get-RldcReleasePlan '0.8.4' @('[RELEASE] breaking #major')
Assert-Equal '1.0.0' $major.Version 'major bump from 0.x'

$highest = Get-RldcReleasePlan '1.2.3' @(
	'ordinary change'
	'[RELEASE] fix #patch'
	'[release] feature #MINOR'
	'[RELEASE] breaking #major'
)
Assert-Equal 'major' $highest.Bump 'highest bump selection'
Assert-Equal '2.0.0' $highest.Version 'highest bump version'
Assert-Equal 3 $highest.ReleaseCommitCount 'release commit count'

$noRelease = Get-RldcReleasePlan '0.1.0-preview.1' @('ordinary change', 'docs only')
Assert-Equal $false $noRelease.HasRelease 'unmarked commits do not release'
Assert-Equal $null $noRelease.Version 'unmarked version remains empty'

Assert-Throws { Get-RldcReleasePlan '0.1.0' @('[RELEASE] missing bump') } 'release marker without bump'
Assert-Throws { Get-RldcReleasePlan '0.1.0' @('bump without release #patch') } 'bump without release marker'
Assert-Throws { Get-RldcReleasePlan '0.1.0' @('[RELEASE] ambiguous #patch #minor') } 'multiple bump markers'
Assert-Throws { Get-RldcReleasePlan 'not-a-version' @('[RELEASE] fix #patch') } 'invalid baseline version'

Write-Output 'Release version tests passed.'
