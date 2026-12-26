"""Build a deterministic file-complete CycloneDX sidecar for a verified Windows ZIP.

This augments the embedded SBOM without modifying or redistributing the ZIP.
Prerequisites are the existing candidate review layout and local NuGet cache.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import zipfile

from audit_preview import audit
from check_preview import require, verify


def prop(component, key, value):
    component.setdefault("properties", []).append({"name": "obdetektiv:" + key, "value": value})


def digest(data):
    return hashlib.sha256(data).hexdigest()


def validate(bom, hashes):
    root = bom["metadata"]["component"]["bom-ref"]
    refs = {root}
    files = {}
    packages = set()
    for item in bom["components"]:
        ref = item["bom-ref"]
        require(ref and ref not in refs, "Duplicate component")
        refs.add(ref)
        if item["type"] == "file":
            path = item["name"]
            require(path not in files and ref == "file:" + path, "Ambiguous file")
            files[path] = item["hashes"]
        elif item["type"] == "library":
            packages.add(ref)
    require(files == {path: [{"alg": "SHA-256", "content": sha}] for path, sha in hashes.items()},
            "File coverage or hash mismatch")
    owners = set()
    for entry in bom["dependencies"]:
        name = entry["ref"]
        deps = entry["dependsOn"]
        require(name not in owners and name in refs and name not in deps, "Invalid dependency owner")
        require(set(deps) <= refs and len(deps) == len(set(deps)), "Unknown or duplicate dependency")
        owners.add(name)
    require(packages | {root} <= owners, "Missing dependency record")
    for item in bom["components"]:
        for attr in item.get("properties", []):
            if attr["name"] == "obdetektiv:nuget-component":
                require(attr["value"] in packages, "Unknown package owner")


def assemble(z, archive_hash, owners):
    bom = json.loads(z.read("OBDetektiv.cdx.json"))
    sources = json.loads(z.read("licenses/sources.json"))
    native = json.loads(z.read("licenses/windows-native.json"))
    names = z.namelist()
    require(len(names) == len({p.casefold() for p in names}), "ZIP path collision")
    hashes = {path: digest(z.read(path)) for path in names}
    root = bom["metadata"]["component"]
    rev = re.search(rb"(?m)^Application source: ([a-f0-9]{40})\r?$", z.read("THIRD-PARTY-NOTICES.txt"))
    require(rev, "Missing source revision")
    prop(root, "application-commit", rev[1].decode("ascii"))
    prop(root, "archive-sha256", archive_hash)
    prop(root, "scope", "All distributed files. External runtime installations excluded. "
         "Native source samples do not establish the full set of linked subcomponents.")
    files = {c["name"]: c for c in bom["components"] if c["type"] == "file"}
    libs = {c["bom-ref"]: c for c in bom["components"] if c["type"] == "library"}
    for key, source in sources["packages"].items():
        lib = libs[key]
        lib["hashes"] = [{"alg": "SHA-256", "content": source["sha256"]}]
        prop(lib, "hash-subject", "NuGet archive")
        if source.get("repository"):
            prop(lib, "declared-repository", source["repository"])
        if source.get("commit"):
            prop(lib, "declared-revision", source["commit"])
        elif key.startswith("SQLite/"):
            prop(lib, "embedded-source-id", sources["sqliteSourceId"])
        else:
            prop(lib, "revision-status", "unresolved")
    native_paths = {}
    for key, entries in native["libraries"].items():
        for asset, details in entries.items():
            for path in details["paths"]:
                require(path not in native_paths and owners.get(path) == key and
                        hashes.get(path) == details["sha256"], "Native mapping mismatch")
                native_paths[path] = asset
    require(set(owners) <= set(files), "Unlisted package asset")
    for path in sorted(names):
        if path not in files:
            component = {"type": "file", "name": path, "bom-ref": "file:" + path,
                         "hashes": [{"alg": "SHA-256", "content": hashes[path]}]}
            bom["components"].append(component)
            prop(component, "role", "documentation or distribution metadata")
            continue
        file = files[path]
        if path in owners:
            prop(file, "nuget-component", owners[path])
        else:
            prop(file, "role", "app host" if path.endswith(".exe") else "application build output")
        if path in native_paths:
            prop(file, "native-asset", native_paths[path])
            for sample in native["samples"].values():
                if Path(path).name == sample["dll"]:
                    prop(file, "source-sample", sample["component"] + " " + sample["url"])
    # Do not assert completeness of statically linked third-party components.
    bom["compositions"] = [{"aggregate": "incomplete", "assemblies": [root["bom-ref"]]}]
    validate(bom, hashes)
    return bom


def build(archive, expected, cache):
    verify(archive, expected)
    owners = audit(archive, cache)
    with archive.open("rb") as stream:
        require(hashlib.file_digest(stream, "sha256").hexdigest() == expected.lower(), "Archive changed")
        stream.seek(0)
        with zipfile.ZipFile(stream) as z:
            return assemble(z, expected.lower(), owners)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("expected_sha256")
    parser.add_argument("output", type=Path)
    parser.add_argument("--cache", type=Path, default=os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget/packages"))
    args = parser.parse_args()
    result = build(args.archive, args.expected_sha256, args.cache)
    payload = (json.dumps(result, indent=2, sort_keys=True) + "\n").encode()
    with args.output.open("xb") as target:
        target.write(payload)
    print(f"Distribution SBOM: {len(result['components'])} components. SHA-256 {digest(payload)}")
