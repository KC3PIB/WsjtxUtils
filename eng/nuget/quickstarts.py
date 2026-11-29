"""Compile and exercise the C# examples as shipped in the NuGet README files."""

import re
import socket
import struct
import subprocess
import time
from xml.etree import ElementTree
from zipfile import ZipFile


def read_examples(package_path):
    with ZipFile(package_path) as archive:
        manifest = next(name for name in archive.namelist() if "/" not in name and name.endswith(".nuspec"))
        metadata = ElementTree.fromstring(archive.read(manifest)).find("{*}metadata")
        readme = archive.read(metadata.findtext("{*}readme")).decode("utf-8-sig")
    return re.findall(r"^```csharp\r?\n(.*?)^```[ \t]*\r?$", readme, flags=re.MULTILINE | re.DOTALL)


def heartbeat():
    def field(value):
        return struct.pack("!I", len(value)) + value

    return (struct.pack("!III", 0xADBCCBDA, 2, 0) + field(b"readme-test")
            + struct.pack("!I", 3) + field(b"1.0") + field(b""))


def check_listener(command, expected_outputs, log_path, replay=None):
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
        probe.bind(("127.0.0.1", 0))
        port = probe.getsockname()[1]

    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as client, log_path.open("wb") as log:
        process = subprocess.Popen([*command, str(port)], stdout=log, stderr=subprocess.STDOUT)
        try:
            deadline = time.monotonic() + 15
            while process.poll() is None and time.monotonic() < deadline:
                if replay is None:
                    client.sendto(heartbeat(), ("127.0.0.1", port))
                else:
                    subprocess.run([*replay, "--port", str(port)], stdout=subprocess.DEVNULL, check=True, timeout=5)
                output = log_path.read_text(encoding="utf-8", errors="replace")
                if all(expected in output for expected in expected_outputs):
                    return
                time.sleep(0.1)
        finally:
            if process.poll() is None:
                process.kill()
            process.wait(timeout=5)

    raise RuntimeError(f"The listener did not print the expected output.\n{log_path.read_text(encoding='utf-8', errors='replace')}")


def test_quickstarts(feed, version, workspace, config, env, windows):
    expectations = {
        "WsjtxUtils.WsjtxMessages": ("example-client 1.0", "Callsign: EA9ACR, report: -15"),
        "WsjtxUtils.WsjtxUdpServer": ("readme-test 1.0 from ",),
    }
    for package, expected_outputs in expectations.items():
        examples = read_examples(feed / f"{package}.{version}.nupkg")
        for index, (source, expected) in enumerate(zip(examples, expected_outputs, strict=True), start=1):
            directory = workspace / f"{package}-{index}"
            directory.mkdir()
            (directory / "Program.cs").write_text(source, encoding="utf-8")
            project = directory / "Quickstart.csproj"
            project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFrameworks>net48;net11.0</TargetFrameworks>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="{package}" Version="[{version}]" />
  </ItemGroup>
</Project>
""", encoding="utf-8")
            subprocess.run(["dotnet", "restore", str(project), "--configfile", str(config), "-warnaserror"],
                           check=True, env=env)
            subprocess.run(["dotnet", "build", str(project), "-c", "Release", "--no-restore", "-warnaserror"],
                           check=True, env=env)

            binaries = directory / "bin" / "Release"
            commands = [["dotnet", str(binaries / "net11.0" / "Quickstart.dll")]]
            if windows:
                commands.append([str(binaries / "net48" / "Quickstart.exe")])
            for command in commands:
                if package.endswith("UdpServer"):
                    check_listener(command, (expected,), directory / "listener.log")
                else:
                    output = subprocess.check_output(command, text=True, timeout=15).strip()
                    if output != expected:
                        raise RuntimeError(f"Expected {expected!r} but received {output!r} from {command[-1]}.")
                print(f"Passed README example {index} for {package} on {command[-1]}.", flush=True)
