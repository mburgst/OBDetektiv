"""Offline evidence checks for Windows native assets. No DLL loading or disassembly."""
import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import re
import struct
import subprocess
import tempfile
import uuid
import zipfile

from check_preview import require, verify
from pack_preview import CACHE, DOCS, digest


from preview_framework import HOSTS, LAUNCHER, reviews


def archive_hash(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def llvm(*args):
    return subprocess.check_output(args, timeout=180).decode("utf-8", errors="replace")


def sections(data):
    pe, = struct.unpack_from("<I", data, 60)
    require(data[pe:pe+4] == b"PE\0\0", "Invalid PE")
    count, = struct.unpack_from("<H", data, pe+6)
    optional, = struct.unpack_from("<H", data, pe+20)
    result = {}
    for i in range(count):
        name, size, _, raw, pos = struct.unpack_from("<8s4I", data, pe+24+optional+40*i)
        name = name.rstrip(b"\0").decode("ascii")
        require(name not in result and pos+raw <= len(data), "Invalid host sections")
        result[name] = data[pos:pos+min(size, raw)]
    return result


def hosts(z, folder):
    for arch, sha in HOSTS.items():
        archive = folder / f"host-{arch}.nupkg"
        require(archive_hash(archive) == sha, f"Unexpected host template package {arch}")
        with zipfile.ZipFile(archive) as source:
            template = sections(source.read(f"runtimes/win-{arch}/native/apphost.exe"))
        placeholder = b"c3ab8ff13720e8ad9047dd39466b3c8974e592c2fa383d4a3960714caef0c4f2"
        require(template[".data"].count(placeholder) == 1, "Host name placeholder")
        paths = [f"artifacts/probe-{arch}/OBDetektiv.Cli.exe"]
        if arch == "x64":
            paths.append("OBDetektiv.Desktop.exe")
        for path in paths:
            expected = template.copy()
            name = Path(path).with_suffix(".dll").name.encode("ascii")
            expected[".data"] = template[".data"].replace(placeholder, name.ljust(64, b"\0"))
            actual = sections(z.read(path))
            # The SDK adds application resources, including the version and icon.
            require(actual.pop(".rsrc", None), "Missing application resources")
            expected.pop(".rsrc", None)
            require(actual == expected, f"Unexpected host sections in {path}")
    print("Three app hosts match template sections except resources and expected DLL name")


def pdb_guid(info):
    # LLVM 18 prints the raw signature bytes, LLVM 21 prints the GUID itself.
    (raw, guid), = re.findall(r"PDBGUID:\s*(?:\(([A-Fa-f0-9 ]+)\)|\{([A-Fa-f0-9-]+)})", info)
    return uuid.UUID(bytes_le=bytes.fromhex(raw)) if raw else uuid.UUID(guid)


def pdb_identity(dll, symbols, expected):
    info = llvm("llvm-readobj", "--coff-debug-directory", dll)
    age, = re.findall(r"PDBAge:\s*(\d+)", info)
    dll_id = pdb_guid(info)
    pdb_id = uuid.UUID(re.search(r"GUID:\s*\{([^}]+)}", symbols)[1])
    pdb_age = int(re.search(r"\bAge:\s*(\d+)", symbols)[1])
    require(dll_id == pdb_id == uuid.UUID(expected["guid"]) and
            int(age) == pdb_age == expected["age"], "PE and PDB identity mismatch")


def text_objects(symbols):
    # The per-module summary may report a zero-length first contribution.
    # Require at least one non-empty .text contribution from the linker table.
    headers, sections = symbols.split("Section Contributions")
    modules = {int(i): path.replace("\\", "/") for i, path in
               re.findall(r"Mod (\d+) \| \x60([^\x60]+)\x60", headers)}
    code = {int(i) for i, size in re.findall(
        r"SC\[\.text\]\s+\| mod = (\d+), [^,]+, size = (\d+)", sections) if int(size)}
    counts = Counter()
    for i in code:
        path = modules[i]
        if "third_party/externals/" in path:
            counts[path.split("third_party/externals/")[1].split("/")[0]] += 1
        elif "/modules/skcms/" in path:
            counts["skcms"] += 1
        elif path.endswith("/harfbuzz-subset-msvc.obj"):
            counts["harfbuzz-subset-msvc"] += 1
    return counts


def graphics(z, review, cache, work):
    packages = json.loads((DOCS / "sources.json").read_bytes())["packages"]
    for dll, expected in review["symbols"].items():
        package, = [name for name, assets in review["libraries"].items() if "win-x64/" + dll in assets]
        name, version = package.lower().split("/")
        archive = cache / name / version / f"{name}.{version}.nupkg"
        require(archive_hash(archive) == packages[package]["sha256"], "Unexpected graphics package")
        pdb = (work / dll).with_suffix(".pdb")
        with zipfile.ZipFile(archive) as source:
            data = source.read("runtimes/win-x64/native/" + pdb.name)
            require(digest(data) == expected["sha256"], "Unreviewed symbols")
            pdb.write_bytes(data)
        del data
        (work / dll).write_bytes(z.read(dll))
        symbols = llvm("llvm-pdbutil", "dump", "-summary", "-modules", "-section-contribs", pdb)
        pdb_identity(work / dll, symbols, expected)
        counts = text_objects(symbols)
        require(counts == expected["sampledTextObjects"], f"Different linked objects: {counts}")
        listing = llvm("llvm-pdbutil", "dump", "-files", pdb).replace("\\", "/")
        recorded = {(path, alg, h.lower()) for alg, h, path in re.findall(
            r"^- \((MD5|SHA-256): ([\dA-Fa-f]+)\) .*?/externals/skia/(.+)", listing, re.M)}
        samples = [(p, v["algorithm"], v["digest"]) for p, v in review["samples"].items() if v["dll"] == dll]
        require(samples and set(samples) <= recorded, "PDB source checksum mismatch")
        print(f"{dll}: GUID, age, {sum(counts.values())} selected code objects, {len(samples)} source records OK")


def binaries(z, review, dia, work):
    paths = {}
    for group in review["libraries"].values():
        for key, entry in group.items():
            for path in entry["paths"]:
                require(path not in paths and digest(z.read(path)) == entry["sha256"], "Native digest mismatch")
                paths[path] = key
    if "diaSymReader" in review:
        require(dia and archive_hash(dia) == review["diaSymReader"]["packageSha256"],
                "Missing or unexpected DiaSymReader archive")
        with zipfile.ZipFile(dia) as original:
            require(original.read("License.txt") == (DOCS / "upstream/DiaSymReader-Native.txt").read_bytes(),
                    "DiaSymReader terms differ")
            readers = [p for p in paths if Path(p).name.startswith("Microsoft.DiaSymReader.Native.")]
            require(len(readers) == 3, "Unexpected reader set")
            for path in readers:
                rid, name = paths[path].split("/")
                require(z.read(path) == original.read(f"runtimes/{rid}/native/{name}"), "Reader mismatch")
    for path in paths:
        if path.endswith("System.IO.Compression.Native.dll"):
            data = z.read(path)
            require(b"zlib-ng 2.2.5" in data, "Check zlib-ng version")
            local = work / Path(path).name
            local.write_bytes(data)
            exports = llvm("llvm-readobj", "--coff-exports", local)
            for name in ("BrotliDecoderCreateInstance", "BrotliEncoderCreateInstance", "CompressionNative_Crc32"):
                require("Name: " + name in exports, "Compression export missing")
    angle = z.read("av_libglesv2.dll")
    for indicator in ["git hash: " + review["angle"]["commitPrefix"], *review["angle"]["evidence"]]:
        require(indicator.encode() in angle, "ANGLE marker changed")
    print(f"{len(paths)} pinned native paths and ANGLE OK")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("expected_sha256")
    parser.add_argument("diasym_package", type=Path, nargs="?", help="Local original Microsoft.DiaSymReader.Native nupkg")
    parser.add_argument("--cache", type=Path, default=CACHE)
    parser.add_argument("--host-packages", type=Path, help="Directory with original host-x64.nupkg and host-x86.nupkg")
    args = parser.parse_args()
    verify(args.archive, args.expected_sha256)
    reviewed = json.loads((DOCS / "windows-native.json").read_bytes())
    with tempfile.TemporaryDirectory(prefix="OBDetektiv-native-") as directory, zipfile.ZipFile(args.archive) as z:
        if LAUNCHER in z.namelist():
            reviewed = reviews()[1]
            require(json.loads(z.read("licenses/windows-native.json")) == reviewed, "Native inventory changed")
            require(args.host_packages, "Supply the two original app host packages")
        if args.host_packages:
            hosts(z, args.host_packages)
        else:
            print("SDK app host comparison skipped")
        binaries(z, reviewed, args.diasym_package, Path(directory))
        graphics(z, reviewed, args.cache, Path(directory))
