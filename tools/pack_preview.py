"""Assemble a local Windows candidate from fresh publish outputs. Never upload."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import struct
import xml.etree.ElementTree as ET
import zipfile

from preview_framework import LAUNCHER, host_notices, launcher, reviews, validate_framework

ROOT = Path(__file__).resolve().parents[1]
DOCS = ROOT / "docs" / "preview"
CACHE = Path(os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget/packages"))
APACHE_SHA256 = "cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30"
SQLITE_NOTICE_SHA256 = "99464c3a88df7b708ce59e462cdcb85f72dfc9b1335b4fcc68be56131b634b95"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def inspect_app(folder, project, arch, version, packages, edges):
    deps = read_json(folder / (project + ".deps.json"))
    config = read_json(folder / (project + ".runtimeconfig.json"))["runtimeOptions"]
    target = deps["runtimeTarget"]["name"]
    libraries = deps["targets"][target]
    validate_framework(config)
    require(target.endswith("/win-" + arch) and f"{project}/{version}" in libraries
            and not any(k.startswith("runtimepack.") for k in libraries),
            f"Wrong architecture, build or runtime in {folder}")
    exe = (folder / (project + ".exe")).read_bytes()
    pe = struct.unpack_from("<I", exe, 60)[0]
    require(exe[pe:pe+4] == b"PE\0\0" and struct.unpack_from("<H", exe, pe+4)[0]
            == {"x64": 0x8664, "x86": 0x14c}[arch], "Wrong app host")
    allowed = {project + suffix for suffix in (".exe", ".deps.json", ".runtimeconfig.json")}
    for key, entry in libraries.items():
        name = key.removeprefix("runtimepack.")
        packages.add(name)
        for dep, value in entry.get("dependencies", {}).items():
            edges.setdefault(name, set()).add(dep.removeprefix("runtimepack.") + "/" + value)
        for asset in ("runtime", "native", "resources"):
            allowed.update(Path(f).name for f in entry.get(asset, {}))
    files = {f.name for f in folder.iterdir() if f.is_file()}
    require(not files - allowed, f"Unexpected files {files - allowed}")
    require(not allowed - files, f"Missing files {allowed - files}")
    return [f for f in folder.iterdir() if f.is_file()]


def exclude_graphics_symbols(files, work):
    """Keep upstream publish output intact. Remove only the two known native PDBs from the ZIP and its manifest."""
    manifest = "OBDetektiv.Desktop.deps.json"
    deps = read_json(files[manifest])
    libraries = deps["targets"][deps["runtimeTarget"]["name"]]
    changed = False
    for key, entry in libraries.items():
        package = key.split("/")[0]
        if package not in ("HarfBuzzSharp.NativeAssets.Win32", "SkiaSharp.NativeAssets.Win32"):
            continue
        pdb = "lib" + package.split(".")[0] + ".pdb"
        native = entry.get("native", {})
        if native.pop("runtimes/win-x64/native/" + pdb, None) is not None:
            del files[pdb]
            changed = True
    if changed:
        clean = work / manifest
        clean.write_text(json.dumps(deps, indent=2), encoding="utf-8")
        files[manifest] = clean
    for name in files:
        require(name.endswith((".dll", ".exe", ".deps.json", ".runtimeconfig.json")),
                f"Unexpected publish asset {name}")


def third_party(key, extra, notices):
    package = CACHE / key.lower()
    name, version = key.split("/")
    meta = ET.parse(package / (name.lower() + ".nuspec")).getroot().find("{*}metadata")
    license_id = meta.findtext("{*}license")
    rights = meta.findtext("{*}copyright") or meta.findtext("{*}authors")
    license_files = {"Avalonia.Angle.Windows.Natives": "LICENSE", "SQLite": "LICENSE.txt"}
    require(license_id and rights and (license_id in ("MIT", "Apache-2.0")
            or license_files.get(name) == license_id), f"Review license for {key}")
    notices.extend(["", f"{name} {version}", rights, "License: " + license_id])
    for f in sorted(package.rglob("*")):
        if f.is_file() and f.name.lower().startswith(("license", "third-party-notices", "notice", "copying", "copyright")):
            path = f"licenses/{name}-{version}/{f.name}"
            require(path not in extra, f"Duplicate notice for {key}")
            extra[path] = f.read_bytes()
            notices.append(path)
    if name in license_files:
        path = f"licenses/{name}-{version}/{license_id}"
        require(path in extra, f"Missing license for {key}")
        if name == "SQLite":
            require(digest(extra[path]) == SQLITE_NOTICE_SHA256, "Review SQLite public domain notice")
            return {"name": "SQLite Public Domain"}
        return {"name": f"{name} bundled LICENSE"}
    return {"id": license_id}


def add_reviewed_sources(packages, extra, notices):
    review, native = reviews()
    external = {k for k in packages if not k.startswith("OBDetektiv.")}
    require(external == set(review["packages"]), "Review sources and licenses for changed dependencies")
    for key in sorted(external):
        name, ver = key.lower().split("/")
        archive = CACHE / name / ver / f"{name}.{ver}.nupkg"
        with archive.open("rb") as stream:
            checksum = hashlib.file_digest(stream, "sha256").hexdigest()
        require(checksum == review["packages"][key]["sha256"], f"Unreviewed NuGet archive {key}")
    extra["licenses/sources.json"] = json.dumps(review, indent=2).encode()
    extra["licenses/windows-native.json"] = json.dumps(native, indent=2).encode()
    notices.extend(["", "Package hashes, source revisions and notice origins: licenses/sources.json",
                    "Native file inventory and supporting evidence: licenses/windows-native.json",
                    "Supplementary upstream notices include possible native dependencies across platforms.",
                    "Where applicable to embedded components:",
                    "This software is based in part on the work of the Independent JPEG Group.",
                    "Portions of this software are copyright © 2026 The FreeType Project (https://freetype.org). "
                    "All rights reserved."])
    for item in [*review["notices"].values(), *native["noticeOrigins"].values()]:
        name = item["file"]
        require(re.fullmatch(r"[a-zA-Z0-9._-]+", name) and ".." not in name, "Invalid notice path")
        if name == "Apache-2.0.txt":
            require(item["sha256"] == APACHE_SHA256, "Unexpected Apache notice")
            continue
        path = "licenses/upstream/" + name
        content = (DOCS / "upstream" / name).read_bytes()
        require(digest(content) == item["sha256"], f"Check upstream notice {name}")
        if path not in extra:  # identical texts at different pinned origins
            extra[path] = content
            notices.append(path)
    return native


def inventory(version, revision, packages, edges, files, extra, apache):
    require(digest(apache) == APACHE_SHA256, "Check the Apache 2.0 license file")
    extra["licenses/Apache-2.0.txt"] = apache
    mit = extra["LICENSE"].decode().split("Permission is hereby granted", 1)[1]
    notices = ["OBDetektiv | Third-party components", "Application source: " + revision,
               "Apache-2.0: see licenses/Apache-2.0.txt",
               "MIT terms for entries marked MIT, with their respective copyright notices:",
               "", "Permission is hereby granted" + mit]
    notices.extend(["", "Microsoft.NETCore.App.Host.win-x64 and win-x86 10.0.16 (SDK app host templates)",
                    "Copyright Microsoft Corporation. MIT. The .NET runtime is installed separately.",
                    *sorted(p for p in extra if p.startswith("licenses/Microsoft.NETCore.App.Host-"))])
    components = []
    for key in sorted(packages):
        name, ver = key.split("/")
        component = {"type": "library", "name": name, "version": ver, "bom-ref": key}
        if name.startswith("OBDetektiv."):
            component["licenses"] = [{"license": {"id": "MIT"}}]
        else:
            component["purl"] = f"pkg:nuget/{name}@{ver}"
            component["licenses"] = [{"license": third_party(key, extra, notices)}]
        components.append(component)
    native = add_reviewed_sources(packages, extra, notices)
    pinned = {p: item["sha256"] for group in native["libraries"].values()
              for item in group.values() for p in item["paths"]}
    require(pinned.keys() <= files.keys(), "Missing reviewed native assets")
    extra["THIRD-PARTY-NOTICES.txt"] = ("\n".join(notices) + "\n").encode()
    for path, file in sorted(files.items()):
        sha = digest(file.read_bytes())
        require(path not in pinned or pinned[path] == sha, f"Native file changed: {path}")
        component = {"type": "file", "name": path, "bom-ref": "file:" + path,
                     "hashes": [{"alg": "SHA-256", "content": sha}]}
        if file.name.endswith(".exe"):
            component["licenses"] = [{"license": {"id": "MIT"}}]
        components.append(component)
    require(all(deps <= packages for deps in edges.values()), "Unresolved dependency")
    bom = {"bomFormat": "CycloneDX", "specVersion": "1.6", "version": 1,
           "metadata": {"component": {"type": "application", "name": "OBDetektiv",
                                      "version": version, "bom-ref": "preview"}},
           "components": components,
           "dependencies": [{"ref": "preview", "dependsOn": sorted(k for k in packages
                             if k.startswith(("OBDetektiv.Desktop/", "OBDetektiv.Cli/")))}] +
                           [{"ref": k, "dependsOn": sorted(edges.get(k, []))} for k in sorted(packages)]}
    extra["OBDetektiv.cdx.json"] = json.dumps(bom, indent=2).encode()


def pack(work, apache_path, host_packages):
    build = read_json(work / "build.json")
    version, revision = build["version"], build["revision"]
    require(re.fullmatch(r"\d+\.\d+\.\d+-preview\.\d+", version)
            and re.fullmatch("[a-f0-9]{40}", revision), "Invalid build record")
    payload = work / "payload"
    files, packages, edges = {}, set(), {}
    for folder, app, arch in [(payload, "OBDetektiv.Desktop", "x64"),
                              (payload / "artifacts/probe-x86", "OBDetektiv.Cli", "x86"),
                              (payload / "artifacts/probe-x64", "OBDetektiv.Cli", "x64")]:
        for f in inspect_app(folder, app, arch, version, packages, edges):
            files[f.relative_to(payload).as_posix()] = f
    require(set(files.values()) == {f for f in payload.rglob("*") if f.is_file()},
            "Unexpected nested payload")
    exclude_graphics_symbols(files, work)
    extra = {"LICENSE": (ROOT / "LICENSE").read_bytes(),
             "START-HIER.txt": (DOCS / "START-HIER.txt").read_bytes()}
    extra.update(host_notices(host_packages))
    launch = work / LAUNCHER
    launch.write_bytes(launcher())
    files[LAUNCHER] = launch
    inventory(version, revision, packages, edges, files, extra, apache_path.read_bytes())
    print(f"{len(packages)} components, {len(files)} published files, {len(extra)} additions")
    names = sorted([*files, *extra])
    require(len(names) == len(set(n.casefold() for n in names)), "Path collision")
    needles = [str(p).lower().encode(enc) for p in (ROOT, Path.home())
               for enc in ("utf-8", "utf-16le")]
    stem = f"OBDetektiv-{version}-win-x64"
    output = ROOT / "artifacts" / stem
    require(not output.exists(), f"Candidate already exists: {output}")
    candidate = work / stem
    candidate.mkdir()
    archive = candidate / (stem + ".zip")
    hashes = {}
    with zipfile.ZipFile(archive, "x", zipfile.ZIP_DEFLATED) as z:
        for path in names:
            data = files[path].read_bytes() if path in files else extra[path]
            lower = data.lower().replace(b"\\", b"/")
            require(not any(n.replace(b"\\", b"/") in lower for n in needles),
                    f"Local path in {path}")
            hashes[path] = digest(data)
            info = zipfile.ZipInfo(path)
            z.writestr(info, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=6)
    extracted = candidate / "unpacked"
    with zipfile.ZipFile(archive) as z:
        from audit_native import hosts
        hosts(z, host_packages)
        require(z.namelist() == names, "ZIP entries differ")
        z.extractall(extracted)
    require(hashes == {p.relative_to(extracted).as_posix(): digest(p.read_bytes())
                       for p in extracted.rglob("*") if p.is_file()}, "ZIP readback mismatch")
    with archive.open("rb") as stream:
        checksum = hashlib.file_digest(stream, "sha256").hexdigest()
    (candidate / (archive.name + ".sha256")).write_text(f"{checksum}  {archive.name}\n", encoding="ascii")
    draft = (DOCS / "github.md").read_text(encoding="utf-8")
    for marker, value in {"VERSION": version, "ZIP": archive.name, "HASH": checksum,
                          "SIZE": f"{archive.stat().st_size/1048576:.1f}"}.items():
        draft = draft.replace("@" + marker + "@", value)
    (candidate / "release-draft.md").write_text(draft, encoding="utf-8")
    output.parent.mkdir(exist_ok=True)
    candidate.rename(output)
    print(f"LOCAL ONLY {output} SHA256 {checksum}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("work", type=Path)
    parser.add_argument("apache_path", type=Path, help="Unmodified Apache LICENSE-2.0.txt")
    parser.add_argument("--host-packages", type=Path, required=True, help="Reviewed host-x64 and host-x86 nupkgs")
    args = parser.parse_args()
    pack(args.work, args.apache_path, args.host_packages)
