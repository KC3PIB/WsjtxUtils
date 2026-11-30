"""Build and validate a NuGet candidate without publishing it."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
from xml.etree import ElementTree
from zipfile import ZipFile

from quickstarts import check_listener, test_quickstarts


ROOT = Path(__file__).resolve().parents[2]
MESSAGES = "WsjtxUtils.WsjtxMessages"
SERVER = "WsjtxUtils.WsjtxUdpServer"
FRAMEWORKS = {"net48", "net6.0", "net8.0", "net9.0", "net10.0", "net11.0"}
BASE_VERSION = r"(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)"


def run(*command, env=None):
    subprocess.run(command, cwd=ROOT, env=env, check=True)


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, text=True).strip()


def candidate_version(channel, event, ref, base_ref, run_id, prefix):
    if not re.fullmatch(BASE_VERSION, prefix):
        raise ValueError("eng/nuget/version.txt must contain a three-part SemVer version.")

    if channel == "development":
        if not re.fullmatch(r"[1-9][0-9]*", run_id):
            raise ValueError("The development candidate requires a GitHub run ID.")
        if event == "push" and ref == "refs/heads/development":
            return f"{prefix}-dev.{run_id}"
        if event == "pull_request" and base_ref == "development":
            return f"{prefix}-ci.{run_id}"
        raise ValueError("Development candidates require a push to development or a PR targeting it.")

    tag = re.fullmatch(rf"refs/tags/v({BASE_VERSION}(?:-rc\.[1-9][0-9]*)?)", ref)
    if event not in {"push", "workflow_dispatch"} or not tag:
        raise ValueError("Release candidates require a stable or rc version tag.")
    version = tag.group(1)
    if version.split("-", 1)[0] != prefix:
        raise ValueError(f"The tag version must match the planned release version {prefix}.")
    return version


def package_metadata(path):
    with ZipFile(path) as archive:
        names = archive.namelist()
        specs = [name for name in names if "/" not in name and name.endswith(".nuspec")]
        if len(specs) != 1:
            raise ValueError(f"{path.name} does not contain exactly one NuGet manifest.")
        return ElementTree.fromstring(archive.read(specs[0])).find("{*}metadata"), set(names)


def verify_package(path, package_id, version, commit):
    metadata, names = package_metadata(path)
    expected = {f"lib/{framework}/{package_id}.dll" for framework in FRAMEWORKS}
    assemblies = {name for name in names if name.startswith("lib/") and name.endswith(".dll")}
    if assemblies != expected:
        raise ValueError(f"{path.name} has an unexpected set of framework assemblies.")
    if metadata.findtext("{*}id") != package_id or metadata.findtext("{*}version") != version:
        raise ValueError(f"{path.name} has an unexpected ID or version.")
    if metadata.findtext("{*}license") != "MIT" or metadata.findtext("{*}readme") not in names:
        raise ValueError(f"{path.name} is missing license or README metadata.")
    repository = metadata.find("{*}repository")
    if repository is None or repository.get("commit") != commit:
        raise ValueError(f"{path.name} does not identify the validated source commit.")

    groups = {}
    for group in metadata.findall("{*}dependencies/{*}group"):
        framework = group.attrib["targetFramework"]
        if framework == ".NETFramework4.8":
            framework = "net48"
        groups[framework] = {d.attrib["id"]: d.attrib["version"] for d in group}
    if set(groups) != FRAMEWORKS:
        raise ValueError(f"{path.name} has an unexpected set of dependency groups.")
    if package_id == SERVER and any(group.get(MESSAGES) != version for group in groups.values()):
        raise ValueError("The UDP server package must depend on the matching Messages version.")


def smoke_test(feed, version, windows):
    project = "tests/PackageSmoke/PackageSmoke.csproj"
    with tempfile.TemporaryDirectory(prefix="consumer-", dir=feed.parent) as directory:
        workspace = Path(directory)
        config = workspace / "NuGet.Config"
        configuration = ElementTree.Element("configuration")
        sources = ElementTree.SubElement(configuration, "packageSources")
        ElementTree.SubElement(sources, "clear")
        ElementTree.SubElement(sources, "add", key="candidate", value=str(feed))
        ElementTree.SubElement(sources, "add", key="nuget.org", value="https://api.nuget.org/v3/index.json")
        mappings = ElementTree.SubElement(configuration, "packageSourceMapping")
        local = ElementTree.SubElement(mappings, "packageSource", key="candidate")
        public = ElementTree.SubElement(mappings, "packageSource", key="nuget.org")
        ElementTree.SubElement(local, "package", pattern="WsjtxUtils.*")
        ElementTree.SubElement(public, "package", pattern="*")
        ElementTree.ElementTree(configuration).write(config, encoding="utf-8", xml_declaration=True)

        env = dict(os.environ, NUGET_PACKAGES=str(workspace / "cache"))
        version_property = f"-p:SmokePackageVersion={version}"
        run("dotnet", "restore", project, version_property, "--configfile", str(config), "-warnaserror", env=env)
        run("dotnet", "build", project, "-c", "Release", "--no-restore", version_property, "-warnaserror", env=env)
        if windows:
            run(str(ROOT / "tests/PackageSmoke/bin/Release/net48/PackageSmoke.exe"))
        run("dotnet", "tests/PackageSmoke/bin/Release/net11.0/PackageSmoke.dll")
        test_quickstarts(feed, version, workspace, config, env, windows)
        replay_project = "examples/WsjtxUdpReplay/WsjtxUdpReplay.csproj"
        run("dotnet", "build", replay_project, "-c", "Release", "-warnaserror")
        example = "WsjtxUtils.WsjtxUdpServer.Example.WriteJsonToConsole"
        binary = ROOT / "examples" / example / "bin/Release/net11.0" / f"{example}.dll"
        check_listener(["dotnet", str(binary), "127.0.0.1"],
                       ('"Version": "2.4.0"', '"Mode": "FT8"', '"Message": "W3US EA9ACR -15"'),
                       workspace / "json-console.log",
                       replay=["dotnet", "run", "--project", str(ROOT / replay_project), "-c", "Release", "--no-build", "--"])


def main():
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument("--channel", choices=("development", "release"), required=True)
    args.add_argument("--output", type=Path, required=True)
    options = args.parse_args()

    ref = os.environ["GITHUB_REF"]
    prefix = (Path(__file__).parent / "version.txt").read_text(encoding="utf-8").strip()
    version = candidate_version(options.channel, os.environ["GITHUB_EVENT_NAME"], ref,
                                os.environ.get("GITHUB_BASE_REF"), os.environ["GITHUB_RUN_ID"], prefix)
    commit = git("rev-parse", "HEAD")
    if git("rev-parse", f"{os.environ['GITHUB_SHA']}^{{commit}}") != commit:
        raise ValueError("The candidate checkout does not match the triggering GitHub commit.")
    if options.channel == "release":
        run("git", "merge-base", "--is-ancestor", commit, "refs/remotes/origin/main")

    output = options.output.resolve()
    feed = output / "packages"
    feed.mkdir(parents=True)
    properties = (
        f"-p:Version={version}",
        f"-p:PackageVersion={version}",
        "-p:ValidateNuGetCandidate=true",
        "-p:ContinuousIntegrationBuild=true",
    )
    print(f"Validating {options.channel} candidate {version} from {ref} at {commit}.", flush=True)
    run("dotnet", "restore", "WsjtxUtils.sln", *properties, "-p:NuGetAuditMode=all", "-warnaserror")
    run("dotnet", "build", "WsjtxUtils.sln", "-c", "Release", "--no-restore", *properties, "-warnaserror")
    run("dotnet", "test", "WsjtxUtils.sln", "-c", "Release", "--no-build", "--no-restore",
        "-m:1", "-p:TestTfmsInParallel=false", "--logger", "trx;LogFilePrefix=candidate",
        "--results-directory", str(output / "results"), "--blame-hang-timeout", "60s",
        "--blame-hang-dump-type", "none", *properties)

    for package_id in (MESSAGES, SERVER):
        project = f"src/{package_id}/{package_id}.csproj"
        run("dotnet", "pack", project, "-c", "Release", "--no-build", "--no-restore", *properties,
            "-warnaserror", "-o", str(feed))
        verify_package(feed / f"{package_id}.{version}.nupkg", package_id, version, commit)
        with ZipFile(feed / f"{package_id}.{version}.snupkg") as symbols:
            for framework in FRAMEWORKS:
                name = f"lib/{framework}/{package_id}.pdb"
                if name not in symbols.namelist():
                    raise ValueError(f"Symbol package does not contain {name}.")

    smoke_test(feed, version, windows=os.name == "nt")
    gps_smoke = "tests/GpsExampleSmoke/GpsExampleSmoke.csproj"
    run("dotnet", "build", gps_smoke, "-c", "Release", *properties, "-warnaserror")
    run("dotnet", "tests/GpsExampleSmoke/bin/Release/net11.0/GpsExampleSmoke.dll")
    manifest = {
        "channel": options.channel,
        "ref": ref,
        "commit": commit,
        "version": version,
        "files": [
            {"name": file.name, "sha256": hashlib.sha256(file.read_bytes()).hexdigest()}
            for file in sorted(feed.iterdir())
        ],
    }
    (output / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
