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
PREVIEW_VERSION_PATTERN = re.compile(
    r"^(?P<major>0|[1-9]\d*)\.(?P<minor>0|[1-9]\d*)\.(?P<patch>0|[1-9]\d*)"
    r"-preview$"
)
RELEASE_PATTERN = re.compile(r"\[RELEASE\]", re.IGNORECASE)
BUMP_PATTERN = re.compile(
    r"(?<![A-Za-z0-9_])#(patch|minor|major)(?![A-Za-z0-9_-])",
    re.IGNORECASE,
)
BUMP_RANKS = {"patch": 1, "minor": 2, "major": 3}
MAX_INT64 = 2**63 - 1
PACKAGES = (
    ("src/Themis.Common/Themis.Common.csproj", "Themis.Common"),
    ("src/Themis.Core/Themis.Core.csproj", "Themis.Core"),
    ("src/Themis.Inference.Shared/Themis.Inference.Shared.csproj", "Themis.Inference.Shared"),
    ("src/Themis.Inference/Themis.Inference.csproj", "Themis.Inference"),
    ("src/Themis.Inference.Ollama/Themis.Inference.Ollama.csproj", "Themis.Inference.Ollama"),
    ("src/Themis.Inference.Foundry/Themis.Inference.Foundry.csproj", "Themis.Inference.Foundry"),
    ("src/Themis.Inference.Remote.Http/Themis.Inference.Remote.Http.csproj", "Themis.Inference.Remote.Http"),
    ("src/Themis.Inference.Remote.Grpc/Themis.Inference.Remote.Grpc.csproj", "Themis.Inference.Remote.Grpc"),
    ("src/Themis.Inference.Remote.Jev/Themis.Inference.Remote.Jev.csproj", "Themis.Inference.Remote.Jev"),
    ("src/Themis.Inference.Remote.SystemOne/Themis.Inference.Remote.SystemOne.csproj", "Themis.Inference.Remote.SystemOne"),
    ("src/Themis.Inference.Remote.Rpc/Themis.Inference.Remote.Rpc.csproj", "Themis.Inference.Remote.Rpc"),
    ("src/Themis.Inference.Gguf/Themis.Inference.Gguf.csproj", "Themis.Inference.Gguf"),
    ("src/Themis.Evaluation/Themis.Evaluation.csproj", "Themis.Evaluation"),
    ("tools/Themis.Verdict.Tool/Themis.Verdict.Tool.csproj", "Themis.Verdict.Tool"),
    ("src/Themis/Themis.csproj", "Themis"),
    ("modules/Themis.Maf/Themis.Maf.csproj", "Themis.Maf"),
    ("src/Themis.Inference.WinML/Themis.Inference.WinML.csproj", "Themis.Inference.WinML"),
    ("src/Themis.Inference.CoreML/Themis.Inference.CoreML.csproj", "Themis.Inference.CoreML"),
    ("src/Themis.Inference.Cuda/Themis.Inference.Cuda.csproj", "Themis.Inference.Cuda"),
    ("src/Themis.Inference.MIGraphX/Themis.Inference.MIGraphX.csproj", "Themis.Inference.MIGraphX"),
    ("src/Themis.Inference.OpenVINO/Themis.Inference.OpenVINO.csproj", "Themis.Inference.OpenVINO"),
    ("src/Themis.Inference.QNN/Themis.Inference.QNN.csproj", "Themis.Inference.QNN"),
    ("src/Themis.Inference.TensorRT/Themis.Inference.TensorRT.csproj", "Themis.Inference.TensorRT"),
    ("src/Themis.Inference.WebGpu/Themis.Inference.WebGpu.csproj", "Themis.Inference.WebGpu"),
    ("supports/skills/Themis.Ai.Skills/Themis.Ai.Skills.csproj", "Themis.Ai.Skills"),
)
PREVIEW_PACKAGES: tuple[tuple[str, str], ...] = ()


@dataclass(frozen=True)
class ReleasePlan:
    has_release: bool
    bump: str | None
    version: str
    tag: str | None
    release_commit_count: int
    bump_commit_count: int
    base_version: str


@dataclass(frozen=True)
class Commit:
    hash: str
    subject: str
    message: str


def get_release_plan(base_version: str, commit_messages: list[str]) -> ReleasePlan:
    version_match = VERSION_PATTERN.fullmatch(base_version)
    if version_match is None:
        raise ValueError(
            f"Invalid base package version '{base_version}'. Expected a SemVer version."
        )

    highest_bump: str | None = None
    release_commit_count = 0
    bump_commit_count = 0

    for message in commit_messages:
        release_markers = list(RELEASE_PATTERN.finditer(message))
        bump_markers = list(BUMP_PATTERN.finditer(message))
        if len(release_markers) > 1 or len(bump_markers) > 1:
            raise ValueError(
                "Invalid release directive in commit message. Include at most one "
                "[RELEASE] and at most one #patch, #minor, or #major marker. "
                f"Message: {message}"
            )

        if release_markers:
            release_commit_count += 1
        if not bump_markers:
            continue

        bump_commit_count += 1
        bump = bump_markers[0].group(1).lower()
        if highest_bump is None or BUMP_RANKS[bump] > BUMP_RANKS[highest_bump]:
            highest_bump = bump

    version = base_version
    if highest_bump is not None:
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

    has_release = release_commit_count > 0
    return ReleasePlan(
        has_release,
        highest_bump,
        version,
        f"v{version}" if has_release else None,
        release_commit_count,
        bump_commit_count,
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


def _read_package_version(repository_root: Path) -> str:
    build_targets_path = repository_root / "Directory.Build.targets"
    build_targets = ET.parse(build_targets_path).getroot()
    package_group = next(
        (
            group
            for group in build_targets.findall("PropertyGroup")
            if group.get("Condition") == "'$(ThemisNuGetPackage)' == 'true'"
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
    return base_version


def _validate_preview_version(version: str, stable_version: str) -> None:
    preview_match = PREVIEW_VERSION_PATTERN.fullmatch(version)
    if preview_match is None:
        raise ValueError(
            "Preview package versions must use the form "
            "MAJOR.MINOR.PATCH-preview, for example 2.2.2-preview."
        )

    stable_match = VERSION_PATTERN.fullmatch(stable_version)
    if stable_match is None or "-" in stable_version or "+" in stable_version:
        raise ValueError(
            f"Invalid stable package version '{stable_version}'. Expected MAJOR.MINOR.PATCH."
        )

    stable_components = tuple(
        int(stable_match.group(name)) for name in ("major", "minor", "patch")
    )
    preview_components = tuple(
        int(preview_match.group(name)) for name in ("major", "minor", "patch")
    )
    if preview_components != stable_components:
        raise ValueError(
            f"Preview version '{version}' must use the stable release version "
            f"'{stable_version}' with the -preview suffix."
        )
    if any(component > MAX_INT64 for component in stable_components):
        raise OverflowError("Preview version component exceeds Int64.MaxValue.")


def _get_commit_range(repository_root: Path) -> str:
    release_tags = _run(
        ["git", "tag", "--merged", "HEAD", "--list", "v*", "--sort=-version:refname"],
        cwd=repository_root,
        capture_output=True,
    ).splitlines()
    latest_release_tag = next(
        (
            tag
            for tag in release_tags
            if tag.startswith("v") and VERSION_PATTERN.fullmatch(tag[1:])
        ),
        None,
    )
    return f"{latest_release_tag}..HEAD" if latest_release_tag else "HEAD"


def _read_commits(repository_root: Path, commit_range: str) -> list[Commit]:
    commit_hashes = _run(
        ["git", "log", "--format=%H", "--reverse", commit_range],
        cwd=repository_root,
        capture_output=True,
    ).splitlines()
    commits = []
    for commit_hash in commit_hashes:
        subject = _run(
            ["git", "show", "-s", "--format=%s", commit_hash],
            cwd=repository_root,
            capture_output=True,
        ).strip()
        message = _run(
            ["git", "show", "-s", "--format=%B", commit_hash],
            cwd=repository_root,
            capture_output=True,
        )
        commits.append(Commit(commit_hash, subject, message))
    return commits


def _processed_commit_hashes(changelog_path: Path) -> set[str]:
    if not changelog_path.exists():
        return set()
    return set(
        re.findall(
            r"<!-- commit:([0-9a-f]{40}) -->",
            changelog_path.read_text(encoding="utf-8"),
        )
    )


def _plan_unprocessed_commits(
    base_version: str,
    commits: list[Commit],
    processed_hashes: set[str],
) -> tuple[ReleasePlan, list[Commit]]:
    messages = []
    changelog_commits = []
    for commit in commits:
        if commit.hash in processed_hashes:
            if RELEASE_PATTERN.search(commit.message):
                messages.append("[RELEASE]")
            continue

        messages.append(commit.message)
        if BUMP_PATTERN.search(commit.message):
            changelog_commits.append(commit)

    return get_release_plan(base_version, messages), changelog_commits


def _update_package_version(repository_root: Path, version: str) -> None:
    build_targets_path = repository_root / "Directory.Build.targets"
    original_text = build_targets_path.read_text(encoding="utf-8")
    root = ET.fromstring(original_text)
    package_group = next(
        (
            group
            for group in root.findall("PropertyGroup")
            if group.get("Condition") == "'$(ThemisNuGetPackage)' == 'true'"
        ),
        None,
    )
    version_node = package_group.find("Version") if package_group is not None else None
    if version_node is None or not version_node.text:
        raise ValueError(
            f"Could not find the package version in '{build_targets_path}'."
        )

    current_version = version_node.text.strip()
    old_element = f"<Version>{current_version}</Version>"
    if original_text.count(old_element) != 1:
        raise ValueError(
            f"Expected one package version element in '{build_targets_path}'."
        )
    build_targets_path.write_text(
        original_text.replace(old_element, f"<Version>{version}</Version>", 1),
        encoding="utf-8",
        newline="\n",
    )


def _update_changelog(changelog_path: Path, commits: list[Commit]) -> None:
    if not commits:
        return

    content = changelog_path.read_text(encoding="utf-8")
    section = "## Unreleased"
    if section not in content:
        content = f"# Changelog\n\n{section}\n\n"
    lines = [
        f"- {commit.subject} <!-- commit:{commit.hash} -->"
        for commit in reversed(commits)
    ]
    before, after = content.split(section, maxsplit=1)
    existing_entries = after.lstrip("\r\n")
    updated_entries = "\n".join(lines)
    separator = "\n\n" if existing_entries else "\n"
    changelog_path.write_text(
        f"{before}{section}\n\n{updated_entries}{separator}{existing_entries}".rstrip()
        + "\n",
        encoding="utf-8",
        newline="\n",
    )


def calculate_release_plan() -> tuple[ReleasePlan, Path, list[Commit], list[Commit]]:
    repository_root = _repository_root()
    base_version = _read_package_version(repository_root)
    changelog_path = repository_root / "changelog.md"
    commits = _read_commits(repository_root, _get_commit_range(repository_root))
    processed_hashes = _processed_commit_hashes(changelog_path)
    plan, changelog_commits = _plan_unprocessed_commits(
        base_version,
        commits,
        processed_hashes,
    )
    return plan, repository_root, commits, changelog_commits


def _write_github_output(plan: ReleasePlan, output_path: str) -> None:
    lines = (
        f"release={str(plan.has_release).lower()}",
        f"bump={plan.bump or ''}",
        f"version={plan.version or ''}",
        f"tag={plan.tag or ''}",
        f"base-version={plan.base_version}",
        f"release-commits={plan.release_commit_count}",
        f"bump-commits={plan.bump_commit_count}",
    )
    with Path(output_path).open("a", encoding="utf-8", newline="\n") as output:
        output.write("\n".join(lines) + "\n")


def plan_command() -> None:
    plan, _, _, _ = calculate_release_plan()
    output_path = os.environ.get("GITHUB_OUTPUT")
    if output_path:
        _write_github_output(plan, output_path)

    if plan.has_release:
        if plan.bump:
            print(f"Release requested: {plan.bump} {plan.base_version} -> {plan.version}.")
        else:
            print(f"Release requested at the current package version {plan.version}.")
    else:
        if plan.bump:
            print(
                f"Version update requested: {plan.bump} "
                f"{plan.base_version} -> {plan.version}."
            )
        else:
            print(f"No release or version directives found (version {plan.version}).")


def process_command() -> None:
    plan, repository_root, _, changelog_commits = calculate_release_plan()
    if plan.bump:
        _update_package_version(repository_root, plan.version)
    _update_changelog(repository_root / "changelog.md", changelog_commits)

    output_path = os.environ.get("GITHUB_OUTPUT")
    if output_path:
        _write_github_output(plan, output_path)

    if changelog_commits:
        print(
            f"Recorded {len(changelog_commits)} commit(s) in changelog.md."
        )
    if plan.bump:
        print(f"Updated shared package version to {plan.version}.")
    if plan.has_release:
        print(f"Release requested at package version {plan.version}.")
    elif not plan.bump:
        print(f"No release or version directives found (version {plan.version}).")


def _pack_packages(
    repository_root: Path,
    package_directory: Path,
    packages: tuple[tuple[str, str], ...],
    version_property: str,
    version: str,
) -> None:
    for project, _ in packages:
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
                f"-p:{version_property}={version}",
            ],
            cwd=repository_root,
        )


def pack_command() -> None:
    repository_root = _repository_root()
    version = _read_package_version(repository_root)
    requested_version = os.environ.get("PACKAGE_VERSION")
    if requested_version and requested_version != version:
        raise ValueError(
            f"PACKAGE_VERSION '{requested_version}' does not match the project "
            f"version '{version}'."
        )

    package_directory = repository_root / "artifacts" / "packages"
    package_directory.mkdir(parents=True, exist_ok=True)
    for pattern in ("*.nupkg", "*.snupkg"):
        for package in package_directory.glob(pattern):
            package.unlink()
    _pack_packages(repository_root, package_directory, PACKAGES, "Version", version)
    if PREVIEW_PACKAGES:
        _validate_preview_version(f"{version}-preview", version)
        _pack_packages(
            repository_root,
            package_directory,
            PREVIEW_PACKAGES,
            "ThemisPreviewVersion",
            f"{version}-preview",
        )


def publish_command() -> None:
    version = os.environ.get("PACKAGE_VERSION")
    api_key = os.environ.get("NUGET_API_KEY")
    if not version:
        raise ValueError("PACKAGE_VERSION must be set to the planned release version.")
    if not api_key:
        raise ValueError("NUGET_API_KEY must be set by NuGet Trusted Publishing.")

    repository_root = _repository_root()
    project_version = _read_package_version(repository_root)
    if version != project_version:
        raise ValueError(
            f"PACKAGE_VERSION '{version}' does not match the project "
            f"version '{project_version}'."
        )

    packages = [
        repository_root / "artifacts" / "packages" / f"{package_id}.{version}.nupkg"
        for _, package_id in PACKAGES
    ]
    if PREVIEW_PACKAGES:
        preview_version = f"{version}-preview"
        _validate_preview_version(preview_version, version)
        packages.extend(
            repository_root
            / "artifacts"
            / "packages"
            / f"{package_id}.{preview_version}.nupkg"
            for _, package_id in PREVIEW_PACKAGES
        )
    missing = [package for package in packages if not package.is_file()]
    if missing:
        raise FileNotFoundError(f"Package not found: {missing[0]}")

    for package in packages:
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
    target = os.environ.get("RELEASE_TARGET")
    if not tag:
        raise ValueError("RELEASE_TAG must be set to the planned release tag.")
    if not target:
        raise ValueError("RELEASE_TARGET must be set to the versioned commit.")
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
    parser = argparse.ArgumentParser(description="Themis CI and release helpers.")
    subparsers = parser.add_subparsers(dest="command", required=True)
    subparsers.add_parser("plan", help="Calculate the release version and outputs.")
    subparsers.add_parser(
        "process",
        help="Update the shared version and changelog, then write workflow outputs.",
    )
    subparsers.add_parser(
        "pack",
        help="Pack stable and preview NuGet packages at PACKAGE_VERSION.",
    )
    subparsers.add_parser("publish", help="Publish all packages using NUGET_API_KEY.")
    subparsers.add_parser("create-release", help="Create the planned GitHub release.")
    args = parser.parse_args()

    commands = {
        "plan": plan_command,
        "process": process_command,
        "pack": pack_command,
        "publish": publish_command,
        "create-release": create_release_command,
    }
    commands[args.command]()


if __name__ == "__main__":
    main()
