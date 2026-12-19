"""Check the Windows .NET distribution and native source provenance without loading a DLL.

Offline by default. --online adds public downloads and source checksum comparisons.
Use a private cache outside the checkout. Never extract upstream source archives.
"""
import argparse
from collections import Counter
import hashlib
import io
import json
from pathlib import Path
import re
import tempfile
import urllib.request
import zipfile

from audit_native import llvm, pdb_identity
from check_preview import require, verify
from pack_preview import DOCS, digest


def public_bytes(url, limit=64 << 20):
    with urllib.request.urlopen(url, timeout=90) as response:
        data = response.read(limit + 1)
    require(len(data) <= limit, "Reference download too large")
    return data


def reference(cache, filename, spec, algorithm, online):
    path = cache / filename
    if path.exists():
        data = path.read_bytes()
    else:
        require(online, f"Missing offline reference {filename}")
        data = public_bytes(spec["url"])
    require(hashlib.new(algorithm, data).hexdigest() == spec[algorithm], f"Hash mismatch: {filename}")
    if not path.exists():
        with path.open("xb") as f:
            f.write(data)
    return data


def runtime_files(z, review, cache, online):
    terms = review["license"]
    license_bytes = (DOCS / "upstream" / terms["file"]).read_bytes()
    require(digest(license_bytes) == terms["sha256"], "Runtime license changed")
    for rid, release in review["archives"].items():
        data = reference(cache, rid + ".zip", release, "sha512", online)
        folders = ["", "artifacts/probe-x64/"] if rid == "win-x64" else ["artifacts/probe-x86/"]
        with zipfile.ZipFile(io.BytesIO(data)) as original:
            require(original.read("LICENSE.txt") == license_bytes, "Different Windows runtime terms")
            names = [p for p in original.namelist() if p.endswith((".dll", ".exe")) and p != "dotnet.exe"]
            require(len(names) == (187 if rid == "win-x64" else 186), f"Check runtime layout: {rid}")
            for p in names:
                binary = original.read(p)
                for folder in folders:
                    require(z.read(folder + Path(p).name) == binary, f"Runtime mismatch: {p}")
            print(f"{rid}: {len(names)} runtime files x {len(folders)} locations, license OK")


def source_records(z, review, cache, online):
    records = {}
    with tempfile.TemporaryDirectory(prefix="OBDetektiv-origin-") as temp:
        for key, info in review["symbols"].items():
            arch, name = key.split("-", 1)
            data = z.read(f"artifacts/probe-{arch}/{name}")
            require(digest(data) == info["binarySha256"], f"Unexpected DLL: {key}")
            if name == "msquic.dll":
                require(review["msQuicBuild"].encode() in data, "Unexpected MsQuic build")
            dll = Path(temp) / key
            dll.write_bytes(data)
            pdb = dll.with_suffix(".pdb")
            spec = {"url": info["url"], "sha256": info["pdbSha256"]}
            symbols = reference(cache, pdb.name, spec, "sha256", online)
            if name == "msquic.dll":
                require(b"VER_GIT_HASH=" + review["msQuicBuild"].encode() in symbols, "MsQuic PDB build changed")
            pdb.write_bytes(symbols)
            listing = llvm("llvm-pdbutil", "dump", "-summary", "-files", pdb).replace("\\", "/")
            pdb_identity(dll, listing, info)
            found = {}
            for h, path in re.findall(
                    r"^- \(SHA-256: ([0-9a-fA-F]{64})\) [^\n]*?(?:/msquic/|/src/native/external/)(.+)",
                    listing, re.M):
                require(found.setdefault(path, h.lower()) == h.lower(), "Inconsistent source records")
            require(found, f"Missing file records: {key}")
            records[arch, name] = found
    for arch in ("x64", "x86"):
        require(records[arch, "hostfxr.dll"] == records[arch, "hostpolicy.dll"], "Different host inputs")
        for component, (dll, prefix, _) in SOURCE_GROUPS.items():
            count = sum(path.startswith(prefix) for path in records[arch, dll])
            expected = sum(review["components"][component]["match"][arch].values())
            require(count == expected, f"Unexpected {component} {arch} file count")
    return records


def compare_trees(item, header_only):
    def tree(repository, rev, prefix=""):
        url = f"https://api.github.com/repos/{repository}/git/trees/{rev}?recursive=1"
        result = json.loads(public_bytes(url))
        require(not result["truncated"] and result["sha"] == rev, "Unexpected source tree")
        return {f["path"].removeprefix(prefix): f["sha"] for f in result["tree"]
                if f["type"] == "blob" and f["path"].startswith(prefix)}
    embedded = tree("dotnet/dotnet", item["runtimeTree"])
    if header_only:
        del embedded["README.TXT"]
    require(len(embedded) == item["embeddedFiles"], "Embedded tree size changed")
    for key in ("commit", "manifestCommit", "readmeCommit"):
        if key not in item:
            continue
        upstream = tree(item["repository"], item[key], "include/rapidjson/" if header_only else "")
        matches = sum(upstream.get(path) == blob for path, blob in embedded.items())
        print(f"{item['repository']} {key}: {matches}/{len(embedded)} identical Git blobs")
        if key == "commit":
            require(matches == len(embedded), "Version file not corroborated")


SOURCE_GROUPS = {
    "RapidJSON": ("hostfxr.dll", "rapidjson/", "include/rapidjson/"),
    "zlib-ng": ("System.IO.Compression.Native.dll", "zlib-ng/", ""),
    "XDP": ("msquic.dll", "submodules/xdp-for-windows/", ""),
    "MsQuic-v2.5.12": ("msquic.dll", "src/", "src/"),
}


def compare_source(records, component, item):
    repo, rev = item["repository"], item["commit"]
    group = "MsQuic-v2.5.12" if component.startswith("MsQuic-") else component
    dll, prefix, upstream = SOURCE_GROUPS[group]
    if "runtimeTree" in item:
        compare_trees(item, component == "RapidJSON")
    data = public_bytes(f"https://codeload.github.com/{repo}/zip/{rev}")
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        base = archive.namelist()[0] + upstream
        for arch in ("x64", "x86"):
            counts = Counter()
            for path, checksum in records[arch, dll].items():
                if not path.startswith(prefix):
                    continue
                member = archive.getinfo(base + path.removeprefix(prefix))
                require(member.file_size < 8 << 20, "Oversized source file")
                raw = archive.read(member)
                crlf = raw.replace(b"\r\n", b"\n").replace(b"\n", b"\r\n")
                mode = "exact" if digest(raw) == checksum else "CRLF" if digest(crlf) == checksum else "different"
                counts[mode] += 1
            require(counts == item["match"][arch], f"Reassess {component} {arch}: {counts}")
            print(f"{component} {arch}: {dict(counts)}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("expected_sha256")
    parser.add_argument("cache", type=Path)
    parser.add_argument("--online", action="store_true", help="Fetch public references and compare public sources")
    args = parser.parse_args()
    args.cache.mkdir(parents=True, exist_ok=True)
    spec = json.loads((DOCS / "runtime-evidence.json").read_bytes())
    verify(args.archive, args.expected_sha256)
    with zipfile.ZipFile(args.archive) as z:
        runtime_files(z, spec, args.cache, args.online)
        records = source_records(z, spec, args.cache, args.online)
    print("Eight DLL/PDB identities checked. MsQuic exact public source remains unresolved.")
    if args.online:
        for name, item in spec["components"].items():
            compare_source(records, name, item)
    else:
        print("Offline run: upstream source comparisons skipped.")
