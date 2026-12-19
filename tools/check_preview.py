"""Recheck a locally built preview and exercise its offline workers on Windows."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import tempfile
import zipfile

from preview_framework import LAUNCHER, launcher, validate_framework


def require(ok, message):
    if not ok:
        raise ValueError(message)


def verify(archive, expected):
    with archive.open("rb") as stream:
        checksum = hashlib.file_digest(stream, "sha256").hexdigest()
    require(checksum == expected.lower(), "Unexpected ZIP digest")
    sidecar = archive.with_suffix(".zip.sha256").read_text(encoding="ascii").strip()
    require(sidecar == f"{checksum}  {archive.name}", "Wrong sidecar")
    draft = (archive.parent / "release-draft.md").read_text(encoding="utf-8")
    require(checksum in draft and archive.name in draft and not re.search(r"@[A-Z]+@", draft),
            "Draft and candidate differ")
    with zipfile.ZipFile(archive) as z:
        names = z.namelist()
        require(len(names) == len(set(n.casefold() for n in names)), "ZIP collision")
        bom = json.loads(z.read("OBDetektiv.cdx.json"))
        version = bom["metadata"]["component"]["version"]
        require(archive.name == f"OBDetektiv-{version}-win-x64.zip", "Wrong archive version")
        components = bom["components"]
        refs = {c["bom-ref"] for c in components}
        require(len(refs) == len(components), "Duplicate SBOM component")
        for dep in bom["dependencies"]:
            require(dep["ref"] in refs | {"preview"} and set(dep["dependsOn"]) <= refs,
                    "Unresolved dependency")
        assets = {c["name"]: c["hashes"][0]["content"] for c in components if c["type"] == "file"}
        docs = {"OBDetektiv.cdx.json", "LICENSE", "START-HIER.txt", "THIRD-PARTY-NOTICES.txt",
                "licenses/Apache-2.0.txt"}
        require(set(assets) | docs <= set(names), "Missing ZIP entries")
        if not re.fullmatch(r"0\.9\.27-preview\.[1-4]", version):
            require(LAUNCHER in assets and z.read(LAUNCHER) == launcher(), "Unexpected launcher")
            apps = ["OBDetektiv.Desktop", "artifacts/probe-x64/OBDetektiv.Cli", "artifacts/probe-x86/OBDetektiv.Cli"]
            require({p for p in names if p.endswith(".runtimeconfig.json")} ==
                    {app + ".runtimeconfig.json" for app in apps}, "Unexpected runtime configuration set")
            for app in apps:
                validate_framework(json.loads(z.read(app + ".runtimeconfig.json"))["runtimeOptions"])
                deps = json.loads(z.read(app + ".deps.json"))
                require(not any(k.startswith("runtimepack.") for k in deps["libraries"]), "Runtime pack in ZIP")
            require(not any(Path(p).name.lower() in {"msquic.dll", "coreclr.dll", "hostfxr.dll",
                        "hostpolicy.dll", "system.private.corelib.dll"} for p in names), "Bundled runtime")
        for path in names:
            require(re.fullmatch(r"[a-zA-Z0-9._/-]+", path) and not path.startswith("/")
                    and ".." not in path, f"Unexpected path {path}")
            data = z.read(path)
            if path in assets:
                require(hashlib.sha256(data).hexdigest() == assets[path], f"SBOM mismatch {path}")
                require((path == LAUNCHER or path.endswith((".dll", ".exe", ".deps.json", ".runtimeconfig.json")))
                        and "godiag" not in path.lower(), f"Review asset {path}")
            else:
                require(path in docs or path.startswith("licenses/"), f"Unexpected file {path}")
            local = archive.parent / "unpacked" / path
            require(data == local.read_bytes(), f"Changed file {path}")
        print(f"ZIP, draft, sidecar, {len(names)} files and {len(assets)} SBOM hashes OK")
    return version


def smoke(archive, version):
    with tempfile.TemporaryDirectory(prefix="OBDetektiv offline ") as temp:
        root = Path(temp)
        with zipfile.ZipFile(archive) as z:
            z.extractall(root)
        if (root / LAUNCHER).exists():
            subprocess.run(["cmd.exe", "/d", "/c", LAUNCHER, "--check"], cwd=root, check=True, timeout=60)
        for arch in ("x86", "x64"):
            cli = root / f"artifacts/probe-{arch}/OBDetektiv.Cli.exe"

            def run(*args):
                return json.loads(subprocess.check_output([cli, *args], cwd=root, timeout=120))

            if (root / LAUNCHER).exists():
                info = run("runtime-check", arch)
                require(info["architecture"] == arch and info["runtime"].startswith("10.0.")
                        and info["compatible"] is True, "Wrong runtime")
                wrong = "x64" if arch == "x86" else "x86"
                mismatch = subprocess.run([cli, "runtime-check", wrong], cwd=root, capture_output=True, timeout=60)
                require(mismatch.returncode == 2 and json.loads(mismatch.stdout)["compatible"] is False,
                        "Wrong architecture accepted")
            status = run("status")
            require(status["version"] == version.split("-")[0] and status["architecture"].lower() == arch
                    and status["mode"] == "read-only-development", "Unexpected worker")
            demo = run("gra-cycle", "demo", "set")
            require(demo["source"] == "simulation" and demo["changed"] == 1 and demo["same"] == 11,
                    "SET example failed")
            db = root / f"{arch}.db"
            run("history", "--db", db, "add-vehicle", "Offline fixture", "Q5 example", "unknown", "2010", "unknown")
            require(db.read_bytes().startswith(b"SQLite format 3\0"), "Missing SQLite database")
            print(f"{arch} status, SET example and SQLite OK")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("expected_sha256", help="Digest from the trusted local build")
    parser.add_argument("--run-workers", action="store_true", help="Execute only your own trusted build")
    args = parser.parse_args()
    version = verify(args.archive, args.expected_sha256)
    if args.run_workers:
        smoke(args.archive, version)
