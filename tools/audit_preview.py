"""Cross-check a verified Windows ZIP against the original NuGet archives.

Run dotnet nuget verify separately. This checks distribution content, not
cryptographic trust, embedded native source versions or legal sufficiency.
"""
import argparse
from collections import Counter, defaultdict
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import xml.etree.ElementTree as ET
import zipfile

from preview_framework import HOST_DIR, HOST_NOTICES, LAUNCHER, reviews
from check_preview import require, verify
from pack_preview import APACHE_SHA256, ROOT, SQLITE_NOTICE_SHA256, digest


def check_native(z, index, components, manifests):
    path = "licenses/windows-native.json"
    require(path in z.namelist(), "Missing Windows native review")
    raw = z.read(path)
    native = json.loads(raw)
    if LAUNCHER in z.namelist():
        require(native == reviews()[1] and any(path in line for line in index), "Native review changed")
    else:
        require(raw == (ROOT / "docs/preview/windows-native.json").read_bytes(), "Native review changed")
        terms = native["windowsLicense"]
        require(terms["name"] + " applies to " + ", ".join(terms["appliesTo"]) in index
                and terms["url"] in index and any(path in line for line in index), "Windows terms missing")
    expected = {(pkg, key, p): item["sha256"] for pkg, files in native["libraries"].items()
                for key, item in files.items() for p in item["paths"]}
    actual = {}
    for manifest in manifests:
        dep = json.loads(z.read(manifest))
        target = dep["runtimeTarget"]["name"]
        rid = target.split("/")[-1]
        for pkg, entry in dep["targets"][target].items():
            for asset in entry.get("native", {}):
                name = PurePosixPath(asset).name
                location = (PurePosixPath(manifest).parent / name).as_posix()
                actual[pkg.removeprefix("runtimepack."), rid + "/" + name, location] = digest(z.read(location))
    require(expected == actual, "Unreviewed native files or architectures")
    if LAUNCHER in z.namelist():
        require(len(expected) == 6 and all(not k.startswith("Microsoft.NETCore.App.Runtime") for k, _, _ in actual),
                "Unexpected native payload")
        for c in components:
            if c["type"] == "file":
                expected_license = [{"license": {"id": "MIT"}}] if c["name"].endswith(".exe") else None
                require(c.get("licenses") == expected_license, "Check file license")
        print("Six native paths and three MIT app hosts, no runtime packs")
        return native["noticeOrigins"]
    special = {p for _, _, p in expected if PurePosixPath(p).name in terms["appliesTo"]}
    required = [{"license": {"name": terms["name"], "url": terms["url"]}}]
    labeled = {c["name"] for c in components if c["type"] == "file" and c.get("licenses") == required}
    require(labeled == special and len(special) == 6, "Missing or unexpected .NET Library License")
    print(f"{len(actual)} native paths and {len(special)} Windows license exceptions OK")
    return native["noticeOrigins"]


def check_sources(z, index, packages, native_notices):
    source = "licenses/sources.json"
    require(source in z.namelist(), "Missing provenance and supplemental license review")
    raw = z.read(source)
    review = json.loads(raw)
    if LAUNCHER in z.namelist():
        require(review == reviews()[0], "Unexpected framework-dependent inventory")
    else:
        require(raw == (ROOT / "docs/preview/sources.json").read_bytes(), "Unexpected source inventory")
    require(set(review["packages"]) == set(packages), "Unreviewed package set")
    require(any(source in line for line in index) and
            any("Independent JPEG Group" in line for line in index) and
            any("2026 The FreeType Project" in line for line in index), "Incomplete acknowledgements")
    names = {source, "licenses/Apache-2.0.txt", "licenses/windows-native.json"}
    if LAUNCHER in z.namelist():
        for name, sha in HOST_NOTICES.items():
            path = HOST_DIR + name
            require(path in index and digest(z.read(path)) == sha, "App host notice mismatch")
            names.add(path)
    for item in [*review["notices"].values(), *native_notices.values()]:
        name = item["file"]
        path = ("licenses/" if name == "Apache-2.0.txt" else "licenses/upstream/") + name
        require(any(path in line for line in index) and digest(z.read(path)) == item["sha256"],
                f"Missing or changed notice {name}")
        names.add(path)
    sqlite = [f for f in z.namelist() if PurePosixPath(f).name == "e_sqlite3.dll"]
    require(len(sqlite) == 3 and all(review["sqliteSourceId"].encode("ascii") in z.read(f) for f in sqlite),
            "Check SQLite source ID against upstream release")
    print(f"{len(names)-3} supplemental license files, source inventory and three SQLite IDs OK")
    return review["packages"], names


def audit(archive, cache):
    with zipfile.ZipFile(archive) as z:
        components = json.loads(z.read("OBDetektiv.cdx.json"))["components"]
        index = z.read("THIRD-PARTY-NOTICES.txt").decode("utf-8").splitlines()
        require(z.read("LICENSE").split() == (ROOT / "LICENSE").read_bytes().split(), "OBDetektiv license")
        require(digest(z.read("licenses/Apache-2.0.txt")) == APACHE_SHA256, "Apache license")
        require(" ".join(z.read("LICENSE").decode().split("Permission is hereby granted")[1].split())
                in " ".join(" ".join(index).split()), "Incomplete MIT terms")
        declared = {c["bom-ref"]: c for c in components if c["type"] == "library"}
        assets = defaultdict(dict)
        deps = [p for p in z.namelist() if p.endswith(".deps.json")]
        require(len(deps) == 3, "Expected three app manifests")
        for manifest in deps:
            path = PurePosixPath(manifest)
            data = json.loads(z.read(manifest))
            target = data["targets"][data["runtimeTarget"]["name"]]
            for lib, entry in target.items():
                key = lib.removeprefix("runtimepack.")
                require(key in declared, f"Missing component {key}")
                if data["libraries"][lib]["type"] == "project":
                    require(key.split("/")[0] in {"OBDetektiv.Cli", "OBDetektiv.Desktop", "OBDetektiv.Core",
                                                "OBDetektiv.History", "OBDetektiv.J2534"}, key)
                    continue
                assets.setdefault(key, {})  # include metapackages with no runtime assets
                for kind in ("native", "runtime", "resources"):
                    for raw in entry.get(kind, {}):
                        full = (path.parent / PurePosixPath(raw).name).as_posix()
                        assets[key][full] = digest(z.read(full))
        require(set(assets) == {k for k, v in declared.items() if "purl" in v}, "NuGet set mismatch")
        native_notices = check_native(z, index, components, deps)
        sources, supplements = check_sources(z, index, assets, native_notices)
        licenses = Counter()
        notices = set()
        matched = set()
        for key, files in sorted(assets.items()):
            name, version = key.split("/")
            n = name.lower()
            package = cache / n / version / f"{n}.{version}.nupkg"
            with package.open("rb") as stream:
                sha256 = hashlib.file_digest(stream, "sha256").hexdigest()
            with zipfile.ZipFile(package) as p:
                require(".signature.p7s" in p.namelist(), f"No signature for {key}")
                spec, = [f for f in p.namelist() if f.lower() == n + ".nuspec"]
                meta = ET.fromstring(p.read(spec)).find("{*}metadata")
                require(meta.findtext("{*}id") == name and meta.findtext("{*}version") == version, key)
                repo = meta.find("{*}repository")
                require(sources[key] == {"sha256": sha256,
                                         "repository": repo.get("url") if repo is not None else None,
                                         "commit": (repo.get("commit") or None) if repo is not None else None},
                        f"Source mismatch {key}")
                license_name = meta.findtext("{*}license")
                rights = meta.findtext("{*}copyright") or meta.findtext("{*}authors")
                offset = index.index(f"{name} {version}")
                require(index[offset+1:offset+3] == [rights, "License: " + license_name],
                        f"Notice mismatch {key}")
                expected = {"id": license_name}
                if name == "SQLite":
                    require(license_name == "LICENSE.txt" and digest(p.read(license_name)) == SQLITE_NOTICE_SHA256,
                            "Review SQLite public domain notice")
                    expected = {"name": "SQLite Public Domain"}
                elif license_name == "LICENSE":
                    require(name == "Avalonia.Angle.Windows.Natives" and "LICENSE" in p.namelist(), key)
                    expected = {"name": name + " bundled LICENSE"}
                else:
                    require(license_name in {"MIT", "Apache-2.0"}, f"Review {key}")
                require(declared[key]["licenses"] == [{"license": expected}], f"SBOM license {key}")
                licenses[license_name] += 1
                wanted = {PurePosixPath(f).name for f in files}
                contents = set()
                for item in p.namelist():
                    base = PurePosixPath(item).name
                    if base in wanted:
                        contents.add((base, digest(p.read(item))))
                    if not item.endswith("/") and base.lower().startswith(
                            ("license", "third-party-notices", "notice", "copying", "copyright")):
                        note = f"licenses/{name}-{version}/{base}"
                        require(note in index and z.read(note) == p.read(item), f"Notice mismatch {note}")
                        notices.add(note)
                for file, sha in files.items():
                    require((PurePosixPath(file).name, sha) in contents, f"Package mismatch {key} {file}")
                    require(file not in matched, f"Duplicate attribution {file}")
                    matched.add(file)
        expected = {p for p in z.namelist() if p.startswith("licenses/")}
        require(notices | supplements == expected, "Unexpected license file")
        generated = {LAUNCHER} if LAUNCHER in z.namelist() else set()
        for manifest in deps:
            path = PurePosixPath(manifest)
            app = path.name.removesuffix(".deps.json")
            for file in (app + ".exe", app + ".dll", app + ".runtimeconfig.json", path.name,
                         "OBDetektiv.Core.dll", "OBDetektiv.History.dll", "OBDetektiv.J2534.dll"):
                generated.add((path.parent / file).as_posix())
        all_files = {c["name"] for c in components if c["type"] == "file"}
        require(matched | generated == all_files and not matched & generated, "Unattributed assets")
        print(f"{len(assets)} packages, {len(matched)} matching files, {len(generated)} build outputs")
        print(f"{len(notices)} original notice files, licenses {dict(licenses)}")
        return {file: key for key, files in assets.items() for file in files}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("expected_sha256")
    parser.add_argument("--cache", type=Path, default=os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget/packages"))
    args = parser.parse_args()
    verify(args.archive, args.expected_sha256)
    audit(args.archive, args.cache)
