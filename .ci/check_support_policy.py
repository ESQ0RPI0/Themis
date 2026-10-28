from __future__ import annotations

import json
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path
from typing import Any


POLICY_PATH = Path(".ci/support-policy.json")
BUILD_DIRECTORY_NAMES = {"bin", "obj", ".git", ".vs"}
SDK_PATTERN = re.compile(r"^\s*dotnet-version:\s*(.*?)\s*(?:#.*)?$")
SDK_VERSION_PATTERN = re.compile(r"\d+\.\d+\.x")


def _load_policy(root: Path) -> dict[str, Any]:
    path = root / POLICY_PATH
    with path.open(encoding="utf-8") as policy_file:
        policy = json.load(policy_file)
    if not isinstance(policy, dict):
        raise ValueError(f"{POLICY_PATH} must contain a JSON object.")
    return policy


def _read_project_frameworks(project_path: Path) -> set[str]:
    frameworks: set[str] = set()
    tree = ET.parse(project_path)
    for element in tree.iter():
        name = element.tag.rsplit("}", maxsplit=1)[-1]
        if name not in {"TargetFramework", "TargetFrameworks"}:
            continue
        if not element.text:
            continue
        frameworks.update(
            framework.strip()
            for framework in element.text.split(";")
            if framework.strip()
        )
    return frameworks


def _read_workflow_sdks(workflow_path: Path) -> set[str]:
    lines = workflow_path.read_text(encoding="utf-8").splitlines()
    configured_sdks: set[str] = set()
    for index, line in enumerate(lines):
        match = SDK_PATTERN.match(line)
        if match is None:
            continue

        value = match.group(1).strip().strip("'\"")
        sdk_values = SDK_VERSION_PATTERN.findall(value)
        if value in {"|", ">"}:
            property_indent = len(line) - len(line.lstrip())
            for block_line in lines[index + 1 :]:
                if block_line.strip() and len(block_line) - len(block_line.lstrip()) <= property_indent:
                    break
                sdk_values.extend(SDK_VERSION_PATTERN.findall(block_line))
        configured_sdks.update(sdk_values)
    return configured_sdks


def validate_repository(root: Path) -> list[str]:
    errors: list[str] = []
    try:
        policy = _load_policy(root)
    except (OSError, json.JSONDecodeError, ValueError) as error:
        return [f"Cannot load {POLICY_PATH}: {error}"]

    support_lines = policy.get("supportLines")
    if not isinstance(support_lines, list) or not support_lines:
        return [f"{POLICY_PATH} must define a non-empty supportLines array."]

    supported_frameworks: set[str] = set()
    required_sdks: set[str] = set()
    for line in support_lines:
        if not isinstance(line, dict):
            errors.append("Each supportLines entry must be an object.")
            continue
        framework = line.get("targetFramework")
        sdk = line.get("sdk")
        if not isinstance(framework, str) or not framework.strip():
            errors.append("Each supportLines entry must define targetFramework.")
            continue
        if not isinstance(sdk, str) or not SDK_VERSION_PATTERN.fullmatch(sdk):
            errors.append(f"Support line '{framework}' must define an SDK in 'X.Y.x' form.")
            continue
        if line.get("status") != "supported":
            errors.append(f"Support line '{framework}' must have status 'supported'.")
        if framework in supported_frameworks:
            errors.append(f"Duplicate supported target framework '{framework}'.")
        supported_frameworks.add(framework)
        required_sdks.add(sdk)

    observed_frameworks: set[str] = set()
    project_files = sorted(
        project
        for project in root.rglob("*.csproj")
        if not any(part in BUILD_DIRECTORY_NAMES for part in project.parts)
    )
    if not project_files:
        errors.append("No project files (*.csproj) were found.")
    for project_path in project_files:
        try:
            frameworks = _read_project_frameworks(project_path)
        except (OSError, ET.ParseError) as error:
            relative_path = project_path.relative_to(root)
            errors.append(f"Cannot read {relative_path}: {error}")
            continue
        if not frameworks:
            relative_path = project_path.relative_to(root)
            errors.append(f"{relative_path} does not declare a target framework.")
            continue
        observed_frameworks.update(frameworks)
        for framework in sorted(frameworks - supported_frameworks):
            errors.append(
                f"{project_path.relative_to(root)} targets unapproved framework '{framework}'."
            )

    for framework in sorted(supported_frameworks - observed_frameworks):
        errors.append(f"Policy lists unused supported framework '{framework}'.")

    workflows = policy.get("workflows")
    if not isinstance(workflows, list) or not workflows:
        errors.append(f"{POLICY_PATH} must define a non-empty workflows array.")
    else:
        for workflow in workflows:
            if not isinstance(workflow, str) or not workflow.strip():
                errors.append("Each workflows entry must be a non-empty path.")
                continue
            workflow_path = root / workflow
            try:
                configured_sdks = _read_workflow_sdks(workflow_path)
            except OSError as error:
                errors.append(f"Cannot read {workflow}: {error}")
                continue
            if configured_sdks != required_sdks:
                expected = ", ".join(sorted(required_sdks)) or "(none)"
                actual = ", ".join(sorted(configured_sdks)) or "(none)"
                errors.append(
                    f"{workflow} configures SDKs [{actual}], but policy requires [{expected}]."
                )
    return errors


def main() -> int:
    root = Path(__file__).resolve().parents[1]
    errors = validate_repository(root)
    if errors:
        print("Framework support policy check failed:", file=sys.stderr)
        for error in errors:
            print(f"- {error}", file=sys.stderr)
        return 1
    print("Framework support policy is consistent.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
