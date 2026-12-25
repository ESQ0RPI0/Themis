from __future__ import annotations

import argparse
import os
import subprocess
import tempfile
from pathlib import Path

from release import PACKAGES, PREVIEW_PACKAGES, _read_package_version


def _run(command: list[str], cwd: Path) -> None:
    subprocess.run(command, cwd=cwd, check=True)


def _write_project(path: Path, target_framework: str, packages: list[tuple[str, str]]) -> None:
    references = "\n".join(
        f'    <PackageReference Include="{package_id}" Version="{version}" />'
        for package_id, version in packages
    )
    path.mkdir(parents=True, exist_ok=True)
    (path / "Consumer.csproj").write_text(
        f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>{target_framework}</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <OutputType>Exe</OutputType>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <ItemGroup>
{references}
  </ItemGroup>
</Project>
""",
        encoding="utf-8",
        newline="\n",
    )
    (path / "Program.cs").write_text(
        'Console.WriteLine("Themis package consumer restored and compiled.");\n',
        encoding="utf-8",
        newline="\n",
    )


def _validate_packages(package_directory: Path, version: str) -> None:
    expected = [
        package_directory / f"{package_id}.{version}.nupkg"
        for _, package_id in PACKAGES
    ]
    expected.extend(
        package_directory / f"{package_id}.{version}-preview.nupkg"
        for _, package_id in PREVIEW_PACKAGES
    )
    missing = [str(package) for package in expected if not package.is_file()]
    if missing:
        raise FileNotFoundError(f"Expected package is missing: {missing[0]}")


def validate(package_directory: Path, version: str) -> None:
    package_directory = package_directory.resolve()
    _validate_packages(package_directory, version)

    with tempfile.TemporaryDirectory(prefix="themis-consumer-") as temp:
        root = Path(temp)
        escaped_package_directory = (
            os.fspath(package_directory).replace("&", "&amp;").replace("<", "&lt;")
        )
        (root / "NuGet.Config").write_text(
            f"""<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="themis-local" value="{escaped_package_directory}" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
""",
            encoding="utf-8",
            newline="\n",
        )

        stable = root / "stable"
        _write_project(
            stable,
            "net10.0",
            [
                ("Themis", version),
                ("Themis.Inference.Remote.Http", version),
                ("Themis.Inference.Gguf", version),
                ("Themis.Evaluation", version),
            ],
        )
        accelerators = root / "accelerators"
        _write_project(
            accelerators,
            "net10.0",
            [
                ("Themis", version),
                ("Themis.Inference.CoreML", version),
                ("Themis.Inference.Cuda", version),
                ("Themis.Inference.MIGraphX", version),
                ("Themis.Inference.OpenVINO", version),
                ("Themis.Inference.TensorRT", version),
                ("Themis.Inference.WebGpu", version),
            ],
        )
        windows = root / "windows"
        _write_project(
            windows,
            "net10.0-windows10.0.18362.0",
            [
                ("Themis.Inference.WinML", version),
                ("Themis.Inference.QNN", version),
            ],
        )

        for consumer in (stable, accelerators, windows):
            _run(
                ["dotnet", "build", "--configuration", "Release", "--no-incremental"],
                consumer,
            )


def main() -> None:
    parser = argparse.ArgumentParser(
        description="Validate packed Themis assets through representative consumers."
    )
    parser.add_argument("package_directory", type=Path)
    parser.add_argument("version", nargs="?")
    args = parser.parse_args()
    version = args.version or _read_package_version(Path.cwd().resolve())
    validate(args.package_directory, version)


if __name__ == "__main__":
    main()
