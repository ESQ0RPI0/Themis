from __future__ import annotations

import sys
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path


PACKAGE_ID = "Themis.Ai.Skills"
CONTENT_PREFIX = "contentFiles/any/any/skills/"


def _local_name(tag: str) -> str:
    return tag.rsplit("}", 1)[-1]


def validate_package(package_directory: Path, repository_root: Path) -> list[str]:
    errors: list[str] = []
    packages = list(package_directory.glob(f"{PACKAGE_ID}.*.nupkg"))
    if len(packages) != 1:
        return [
            f"Expected exactly one {PACKAGE_ID} package in '{package_directory}', "
            f"found {len(packages)}."
        ]

    source_root = repository_root / "supports" / "skills" / "prompts"
    source_files = {
        path.relative_to(source_root).as_posix(): path
        for path in source_root.rglob("*")
        if path.is_file()
    }
    if not source_files:
        return [f"No skill source files found under '{source_root}'."]

    with zipfile.ZipFile(packages[0]) as package:
        names = set(package.namelist())
        for relative_path, source_path in source_files.items():
            package_path = f"{CONTENT_PREFIX}{relative_path}"
            if package_path not in names:
                errors.append(f"Package is missing '{package_path}'.")
                continue
            if package.read(package_path) != source_path.read_bytes():
                errors.append(f"Packaged skill file differs from source: '{package_path}'.")

        for required_file in ("README.md", "LICENSE"):
            if required_file not in names:
                errors.append(f"Package is missing '{required_file}'.")

        nuspecs = [name for name in names if name.endswith(".nuspec")]
        if len(nuspecs) != 1:
            errors.append(f"Expected one nuspec, found {len(nuspecs)}.")
        else:
            nuspec = ET.fromstring(package.read(nuspecs[0]))
            package_id = next(
                (node.text for node in nuspec.iter() if _local_name(node.tag) == "id"),
                None,
            )
            if package_id != PACKAGE_ID:
                errors.append(
                    f"Expected package ID '{PACKAGE_ID}', found '{package_id}'."
                )
            dependencies = [
                node
                for node in nuspec.iter()
                if _local_name(node.tag) == "dependency"
            ]
            if dependencies:
                errors.append("Skills package must not declare NuGet dependencies.")

        runtime_assets = [
            name
            for name in names
            if name.startswith(("lib/", "ref/", "runtimes/"))
        ]
        if runtime_assets:
            errors.append(
                "Skills package must not contain runtime assets: "
                + ", ".join(sorted(runtime_assets))
            )

    return errors


def main() -> int:
    if len(sys.argv) != 2:
        print("Usage: python .ci/check_agent_skills_package.py <package-directory>")
        return 2

    repository_root = Path(__file__).resolve().parent.parent
    package_directory = Path(sys.argv[1])
    if not package_directory.is_absolute():
        package_directory = repository_root / package_directory

    errors = validate_package(package_directory, repository_root)
    if errors:
        print("\n".join(errors), file=sys.stderr)
        return 1

    print(f"{PACKAGE_ID} package contains all source skills and no runtime assets.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
