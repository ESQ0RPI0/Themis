from __future__ import annotations

import argparse
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from dataclasses import dataclass
from pathlib import Path


VERSION_PATTERN = re.compile(
    r"^(?P<major>0|[1-9]\d*)\.(?P<minor>0|[1-9]\d*)\.(?P<patch>0|[1-9]\d*)"
    r"(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?"
    r"(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$"
)
RELEASE_PATTERN = re.compile(r"\[RELEASE\]", re.IGNORECASE)
BUMP_PATTERN = re.compile(
    r"(?<![A-Za-z0-9_])#(patch|minor|major)(?![A-Za-z0-9_-])",
    re.IGNORECASE,
)
RELEASE_TAG_PATTERN = re.compile(
    r"^v(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)$",
    re.IGNORECASE,
)
BUMP_RANKS = {"patch": 1, "minor": 2, "major": 3}
MAX_INT64 = 2**63 - 1
PACKAGES = (
    ("src/Rldc.Common/Rldc.Common.csproj", "Rldc.Common"),
    ("src/Rldc.Core/Rldc.Core.csproj", "Rldc.Core"),
    ("src/Rldc.Inference/Rldc.Inference.csproj", "Rldc.Inference"),
    ("src/Rldc.Inference.Ollama/Rldc.Inference.Ollama.csproj", "Rldc.Inference.Ollama"),
    ("src/Rldc/Rldc.csproj", "Rldc"),
    ("modules/Rldc.Maf/Rldc.Maf.csproj", "Rldc.Maf"),
    ("src/Rldc.Inference.WinML/Rldc.Inference.WinML.csproj", "Rldc.Inference.WinML"),
)


@dataclass(frozen=True)
class ReleasePlan:
    has_release: bool
    bump: str | None
    version: str | None
    tag: str | None
    release_commit_count: int
    base_version: str


def get_release_plan(base_version: str, commit_messages: list[str]) -> ReleasePlan:
    version_match = VERSION_PATTERN.fullmatch(base_version)
    if version_match is None:
        raise ValueError(
            f"Invalid base package version '{base_version}'. Expected a SemVer version."
        )

    highest_bump: str | None = None
    release_commit_count = 0

    for message in commit_messages:
        release_markers = list(RELEASE_PATTERN.finditer(message))
        bump_markers = list(BUMP_PATTERN.finditer(message))
        if not release_markers and not bump_markers:
            continue
        if len(release_markers) != 1 or len(bump_markers) != 1:
            raise ValueError(
                "Invalid release directive in commit message. Include exactly one "
                "[RELEASE] and exactly one #patch, #minor, or #major marker. "
                f"Message: {message}"
            )

        release_commit_count += 1
        bump = bump_markers[0].group(1).lower()
        if highest_bump is None or BUMP_RANKS[bump] > BUMP_RANKS[highest_bump]:
            highest_bump = bump

    if release_commit_count == 0:
        return ReleasePlan(False, None, None, None, 0, base_version)

    components = [
        int(version_match.group(name))
        for name in ("major", "minor", "patch")
    ]
    if any(component > MAX_INT64 for component in components):
        raise OverflowError("Base package version component exceeds Int64.MaxValue.")

    major, minor, patch = components
    if highest_bump == "major":
        major, minor, patch = _increment(major), 0, 0
    elif highest_bump == "minor":
        minor, patch = _increment(minor), 0
    else:
        patch = _increment(patch)

    version = f"{major}.{minor}.{patch}"
    return ReleasePlan(
        True,
        highest_bump,
        version,
        f"v{version}",
        release_commit_count,
        base_version,
    )


def _increment(value: int) -> int:
    if value == MAX_INT64:
        raise OverflowError("Release version component exceeds Int64.MaxValue.")
    return value + 1


def _run(
    command: list[str],
    cwd: Path | None = None,
    capture_output: bool = False,
) -> str:
    try:
        completed = subprocess.run(
            command,
            cwd=cwd,
            check=True,
            capture_output=capture_output,
            encoding="utf-8" if capture_output else None,
        )
    except subprocess.CalledProcessError as error:
        if capture_output and error.stderr:
            print(error.stderr, file=sys.stderr, end="")
        raise
    return completed.stdout or ""


def _repository_root() -> Path:
    return Path(
        _run(["git", "rev-parse", "--show-toplevel"], capture_output=True).strip()
    ).resolve()


def calculate_release_plan() -> tuple[ReleasePlan, str | None]:
    repository_root = _repository_root()
    build_targets_path = repository_root / "Directory.Build.targets"
    build_targets = ET.parse(build_targets_path).getroot()
    package_group = next(
        (
            group
            for group in build_targets.findall("PropertyGroup")
            if group.get("Condition") == "'$(RldcNuGetPackage)' == 'true'"
        ),
        None,
    )
    package_version_node = (
        package_group.find("Version") if package_group is not None else None
    )
    base_version = (
        package_version_node.text.strip()
        if package_version_node is not None and package_version_node.text
        else ""
    )
    if not base_version:
        raise ValueError(
            f"Could not read the package baseline version from '{build_targets_path}'."
        )

    release_tags = _run(
        ["git", "tag", "--merged", "HEAD", "--list", "v*", "--sort=-version:refname"],
        cwd=repository_root,
        capture_output=True,
    ).splitlines()
    last_release_tag = next(
        (tag for tag in release_tags if RELEASE_TAG_PATTERN.fullmatch(tag)),
        None,
    )
    commit_range = f"{last_release_tag}..HEAD" if last_release_tag else "HEAD"
    commit_hashes = _run(
        ["git", "log", "--format=%H", commit_range],
        cwd=repository_root,
        capture_output=True,
    ).splitlines()
    commit_messages = [
        _run(
            ["git", "show", "-s", "--format=%B", commit_hash],
            cwd=repository_root,
            capture_output=True,
        )
        for commit_hash in commit_hashes
    ]

    if last_release_tag:
        base_version = last_release_tag[1:]
    return get_release_plan(base_version, commit_messages), last_release_tag


def _write_github_output(plan: ReleasePlan, output_path: str) -> None:
    lines = (
        f"release={str(plan.has_release).lower()}",
        f"bump={plan.bump or ''}",
        f"version={plan.version or ''}",
        f"tag={plan.tag or ''}",
        f"base-version={plan.base_version}",
        f"release-commits={plan.release_commit_count}",
    )
    with Path(output_path).open("a", encoding="utf-8", newline="\n") as output:
        output.write("\n".join(lines) + "\n")


def plan_command() -> None:
    plan, last_release_tag = calculate_release_plan()
    output_path = os.environ.get("GITHUB_OUTPUT")
    if output_path:
        _write_github_output(plan, output_path)

    if plan.has_release:
        print(
            f"Release requested: {plan.bump} {plan.base_version} -> "
            f"{plan.version} from {plan.release_commit_count} commit(s)."
        )
    else:
        print(
            f"No release directives found since '{last_release_tag}' "
            f"(baseline {plan.base_version})."
        )


def pack_command() -> None:
    version = os.environ.get("PACKAGE_VERSION")
    if not version:
        raise ValueError("PACKAGE_VERSION must be set to the planned release version.")

    repository_root = _repository_root()
    package_directory = repository_root / "artifacts" / "packages"
    package_directory.mkdir(parents=True, exist_ok=True)
    for project, _ in PACKAGES:
        _run(
            [
                "dotnet",
                "pack",
                str(repository_root / project),
                "--configuration",
                "Release",
                "--artifacts-path",
                str(repository_root / "artifacts"),
                "--output",
                str(package_directory),
                f"-p:Version={version}",
            ],
            cwd=repository_root,
        )


def publish_command() -> None:
    version = os.environ.get("PACKAGE_VERSION")
    api_key = os.environ.get("NUGET_API_KEY")
    if not version:
        raise ValueError("PACKAGE_VERSION must be set to the planned release version.")
    if not api_key:
        raise ValueError("NUGET_API_KEY must be set by NuGet Trusted Publishing.")

    repository_root = _repository_root()
    for _, package_id in PACKAGES:
        package = (
            repository_root
            / "artifacts"
            / "packages"
            / f"{package_id}.{version}.nupkg"
        )
        if not package.is_file():
            raise FileNotFoundError(f"Package not found: {package}")
        _run(
            [
                "dotnet",
                "nuget",
                "push",
                str(package),
                "--api-key",
                api_key,
                "--source",
                "https://api.nuget.org/v3/index.json",
                "--skip-duplicate",
            ],
            cwd=repository_root,
        )


def create_release_command() -> None:
    tag = os.environ.get("RELEASE_TAG")
    target = os.environ.get("GITHUB_SHA")
    if not tag:
        raise ValueError("RELEASE_TAG must be set to the planned release tag.")
    if not target:
        raise ValueError("GITHUB_SHA must be set to the triggering commit.")
    _run(
        [
            "gh",
            "release",
            "create",
            tag,
            "--target",
            target,
            "--title",
            tag,
            "--generate-notes",
        ],
        cwd=_repository_root(),
    )


def main() -> None:
    parser = argparse.ArgumentParser(description="Rldc CI and release helpers.")
    subparsers = parser.add_subparsers(dest="command", required=True)
    subparsers.add_parser("plan", help="Calculate the release version and outputs.")
    subparsers.add_parser("pack", help="Pack all NuGet projects at PACKAGE_VERSION.")
    subparsers.add_parser("publish", help="Publish all packages using NUGET_API_KEY.")
    subparsers.add_parser("create-release", help="Create the planned GitHub release.")
    args = parser.parse_args()

    commands = {
        "plan": plan_command,
        "pack": pack_command,
        "publish": publish_command,
        "create-release": create_release_command,
    }
    commands[args.command]()


if __name__ == "__main__":
    main()
