"""Release policy for the framework-dependent Windows distribution."""
import hashlib
import json
from pathlib import Path
import zipfile

DOCS = Path(__file__).resolve().parents[1] / "docs/preview"
LAUNCHER = "OBDetektiv-Start.cmd"
HOSTS = {"x64": "d62e00bbc67dcf36519f938fc36cda246da8db8c06ac9df98f31bac9b3206555",
         "x86": "317771b3fc77dced6de8373b6d44b4be97d3e5d035f53f0ccbf16583a7764ea2"}
HOST_NOTICES = {
    "LICENSE.TXT": "d7a68596ab69b06f51ca278a6545148e4269a9381c26d597c13df5d88e08cf5b",
    "THIRD-PARTY-NOTICES.TXT": "30223b42688d7bd349b4dcf0008ee14b4f2364a6a7fc504ee2e4276f873c7e20",
}
HOST_DIR = "licenses/Microsoft.NETCore.App.Host-10.0.16/"


def launcher():
    return (DOCS / LAUNCHER).read_text(encoding="ascii").replace("\n", "\r\n").encode("ascii")


def validate_framework(config):
    if (config.get("tfm") != "net10.0" or config.get("rollForward") != "LatestPatch"
            or config.get("framework") != {"name": "Microsoft.NETCore.App", "version": "10.0.0"}
            or {"frameworks", "includedFrameworks"} & config.keys()):
        raise ValueError("Expected external Microsoft.NETCore.App 10.0.x only")


def host_notices(folder):
    files = {}
    for arch, expected in HOSTS.items():
        path = folder / f"host-{arch}.nupkg"
        with path.open("rb") as stream:
            if hashlib.file_digest(stream, "sha256").hexdigest() != expected:
                raise ValueError(f"Unreviewed app host {arch}")
            with zipfile.ZipFile(stream) as package:
                for name, sha in HOST_NOTICES.items():
                    data = package.read(name)
                    if hashlib.sha256(data).hexdigest() != sha:
                        raise ValueError(f"App host notice changed {arch} {name}")
                    files[HOST_DIR + name] = data
    return files


def reviews():
    """Keep the original self-contained evidence intact. Exclude exactly the two runtime packs."""
    sources = json.loads((DOCS / "sources.json").read_bytes())
    native = json.loads((DOCS / "windows-native.json").read_bytes())
    for arch in HOSTS:
        key = f"Microsoft.NETCore.App.Runtime.win-{arch}/10.0.16"
        del sources["packages"][key]
        del native["libraries"][key]
    for key in ("windowsLicense", "runtimeCompression", "diaSymReader"):
        del native[key]
    for key in ("DiaSymReader-Native", "Runtime-Brotli", "Runtime-zlib-ng"):
        del native["noticeOrigins"][key]
    native["metadataSources"] = {k: v for k, v in native["metadataSources"].items()
                                 if not k.startswith(("rt-", "dotnet-"))}
    sources["appHostTemplates"] = {f"Microsoft.NETCore.App.Host.win-{arch}/10.0.16": {"sha256": sha}
                                   for arch, sha in HOSTS.items()}
    return sources, native
