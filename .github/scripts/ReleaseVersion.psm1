Set-StrictMode -Version Latest

function Get-RldcReleasePlan {
	[CmdletBinding()]
	param(
		[Parameter(Mandatory)]
		[string]$BaseVersion,
		[Parameter(Mandatory)]
		[AllowEmptyCollection()]
		[string[]]$CommitMessages
	)

	$versionPattern = '^(?<major>0|[1-9]\d*)\.(?<minor>0|[1-9]\d*)\.(?<patch>0|[1-9]\d*)(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$'
	$versionMatch = [regex]::Match($BaseVersion, $versionPattern)
	if (-not $versionMatch.Success) {
		throw "Invalid base package version '$BaseVersion'. Expected a SemVer version."
	}

	$highestBump = $null
	$releaseCommitCount = 0
	$bumpRanks = @{ patch = 1; minor = 2; major = 3 }
	$releasePattern = '\[RELEASE\]'
	$bumpPattern = '(?<![A-Za-z0-9_])#(patch|minor|major)(?![A-Za-z0-9_-])'

	foreach ($message in $CommitMessages) {
		$releaseMarkers = [regex]::Matches($message, $releasePattern, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
		$bumpMarkers = [regex]::Matches($message, $bumpPattern, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)

		if ($releaseMarkers.Count -eq 0 -and $bumpMarkers.Count -eq 0) {
			continue
		}

		if ($releaseMarkers.Count -ne 1 -or $bumpMarkers.Count -ne 1) {
			throw "Invalid release directive in commit message. Include exactly one [RELEASE] and exactly one #patch, #minor, or #major marker. Message: $message"
		}

		$releaseCommitCount++
		$bump = $bumpMarkers[0].Groups[1].Value.ToLowerInvariant()
		if ($null -eq $highestBump -or $bumpRanks[$bump] -gt $bumpRanks[$highestBump]) {
			$highestBump = $bump
		}
	}

	if ($releaseCommitCount -eq 0) {
		return [pscustomobject]@{
			HasRelease = $false
			Bump = $null
			Version = $null
			Tag = $null
			ReleaseCommitCount = 0
			BaseVersion = $BaseVersion
		}
	}

	$major = [long]::Parse($versionMatch.Groups['major'].Value, [Globalization.CultureInfo]::InvariantCulture)
	$minor = [long]::Parse($versionMatch.Groups['minor'].Value, [Globalization.CultureInfo]::InvariantCulture)
	$patch = [long]::Parse($versionMatch.Groups['patch'].Value, [Globalization.CultureInfo]::InvariantCulture)

	switch ($highestBump) {
		'major' {
			$major++
			$minor = 0
			$patch = 0
		}
		'minor' {
			$minor++
			$patch = 0
		}
		'patch' {
			$patch++
		}
	}

	$version = "$major.$minor.$patch"
	return [pscustomobject]@{
		HasRelease = $true
		Bump = $highestBump
		Version = $version
		Tag = "v$version"
		ReleaseCommitCount = $releaseCommitCount
		BaseVersion = $BaseVersion
	}
}

Export-ModuleMember -Function Get-RldcReleasePlan
