"""Exercise only offline CLI data flows in a trusted, locally built Windows ZIP."""
import argparse
from collections import Counter
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import zipfile

from check_preview import require, verify

MARK = "PrivateFixture73195"
METRICS = ("load", "coolant", "map", "rpm", "speed", "iat", "maf", "voltage")
REFERENCE = Path(__file__).resolve().parents[1] / "examples/reference-baseline-demo.json"


def scan(z):
    """Targeted indicator checks, not a proof of absence of personal data."""
    roots = (str(Path.home()), str(REFERENCE.parents[1]))
    tokens = ("-----begin private key-----", "-----begin rsa private key-----",
              "-----begin openssh private key-----", "github_pat_", MARK.lower(),
              *(root.lower().replace("\\", "/") for root in roots))
    for path in z.namelist():
        payload = z.read(path).lower().replace(b"\\", b"/")
        require(not payload.startswith(b"sqlite format 3\0"), f"Database in {path}")
        # Inspect ordinary strings and Windows wide strings.
        for data in (payload, payload.replace(b"\0", b"")):
            require(not any(t.encode() in data for t in tokens), f"Private data indicator in {path}")
            require(not re.search(rb"gh[pousr]_[a-z0-9]{30,}|akia[a-z0-9]{16}", data), f"Key pattern in {path}")
            require(not re.search(rb"\b(?:wau|wa1|wua|tru|wvw)[a-hj-npr-z0-9]{14}\b", data), f"VIN pattern in {path}")
    print(f"{len(z.namelist())} files checked for selected path, database, key and VIN indicators")


def exercise(root, arch):
    cli = root / f"artifacts/probe-{arch}/OBDetektiv.Cli.exe"
    work = root / (MARK + arch)
    work.mkdir()
    db = work / "private.db"
    env = os.environ.copy()
    env.pop("OBDETEKTIV_OPERATION_LOG", None)

    def run(*args, reject=False):
        result = subprocess.run([cli, *args], cwd=work, env=env, capture_output=True, timeout=120)
        require(result.returncode == (1 if reject else 0),
                f"{arch} {args[3] if args[0]=='history' else args[0]} exit {result.returncode}")
        if not reject:
            return json.loads(result.stdout)

    def history(*args, database=db, reject=False):
        return run("history", "--db", database, *args, reject=reject)

    vehicle = history("add-vehicle", MARK, "Model", "Engine", "2010", "Auto")["id"]
    note = history("maintenance", vehicle, MARK, MARK + "Note", "987654")["id"]
    denied = work / "denied.json"
    history("share", note, denied, reject=True)
    require(not denied.exists(), "Maintenance note shared")
    raw = work / "private.json"
    require(history("export", note, raw)["privacy"] == "private-raw-data" and
            MARK + "Note" in raw.read_text(encoding="utf-8-sig"), "Expected private note in raw export")
    backup = work / "backup.db"
    restored = work / "restored.db"
    history("backup", backup)
    require(MARK.encode() in backup.read_bytes(), "Expected plain text in backup")
    require(history("delete", note, "--confirm")["deleted"], "Delete synthetic note")
    history("show", note, reject=True)
    auto, = (work / "backups").glob("before-delete-*.db")
    require((MARK + "Note").encode() in auto.read_bytes(), "Expected plain text in pre-deletion backup")
    history("restore", backup, restored, "--confirm")
    require(MARK + "Note" in history("show", note, database=restored)["payload"], "Restore lost data")

    def check_public(obj, *ids):
        text = json.dumps(obj)
        for token in (MARK, vehicle, note, "987654", "P0133", "43010133", "2020-03-05", "2026-01-01",
                      str(work), *ids):
            require(token not in text, "Private value in support output")

    support = run("support-info")
    check_public(support)
    require(set(support) == {"schema", "version", "platform", "architecture", "nativeMessageSize",
                             "operationalLogging", "liveScope", "privacy"} and
            support["schema"] == "autodiag.support-info.v1" and support["operationalLogging"] is False
            and support["architecture"].lower() == arch, "Unexpected support-info")

    def share(item, kind, source, expected):
        path = work / (kind + "-share.json")
        receipt = history("share", item["id"], path)
        require(receipt == {"path": str(path), "privacy": "allowlisted-summary-review-before-sharing"},
                "Missing local path or privacy warning")
        data = path.read_bytes()
        public = json.loads(data)
        check_public(public, item["id"], item["capturedAt"], item["addedAt"])
        require(public == {"schema": "autodiag.support-summary.v1", "kind": kind, "source": source,
                           "summary": expected, "limitation": "Nur technische Zählwerte; vor Veröffentlichung prüfen."},
                "Unexpected support summary: " + kind)
        history("share", item["id"], path, reject=True)
        require(data == path.read_bytes(), "Replaced existing summary")

    faults = work / "faults.json"
    faults.write_text(json.dumps(dict(source="elm-mode03-experimental", responder="7E8",
                                     status="positive-response", codes=["P0133"], raw="43010133",
                                     limitation=MARK)), encoding="utf-8")
    item = history("import", vehicle, "faults", faults, MARK, "987654", "--captured", "2020-03-05T12:34:56Z")
    share(item, "faults", "unverified-elm-mode03-7E8", {"count": 1})
    reference = json.loads(REFERENCE.read_bytes())
    reference["vehicleAlias"] = MARK
    path = work / "reference.json"
    path.write_text(json.dumps(reference), encoding="utf-8")
    item = history("import-reference", vehicle, path, MARK, MARK, "987654")
    share(item, "reference-scan", "simulation", dict(documentedModules=4, responded=4, negative=0, noResponse=0))
    path = work / "cruise.json"
    cruise = run("cruise", "--demo", "--out", path)
    states = Counter(r["observation"] for r in cruise["results"])
    item = history("import", vehicle, "cruise", path, MARK, "987654")
    share(item, "cruise", "simulation", {"steps": [dict(state=s, count=n) for s, n in states.items()]})
    path = work / "telemetry.json"
    recording = run("telemetry", "--demo", "--seconds", "12", "--out", path)
    frames = recording["frames"]
    counts = Counter(v["id"] for f in frames for v in f["values"] if v.get("value") is not None)
    item = history("import", vehicle, "telemetry", path, MARK, "987654")
    share(item, "telemetry", "simulation", {"frames": len(frames), "metrics": [
        {"metric": name, "available": counts[name]} for name in METRICS]})
    print(f"{arch} support-info, four summaries, rejection, raw export, backup/delete/restore OK")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("expected_sha256", help="Digest from a trusted local build. Runs both offline CLIs.")
    args = parser.parse_args()
    verify(args.archive, args.expected_sha256)
    with tempfile.TemporaryDirectory(prefix="OBDetektiv offline privacy ") as temp:
        with zipfile.ZipFile(args.archive) as z:
            scan(z)
            z.extractall(temp)
        for arch in ("x64", "x86"):
            exercise(Path(temp), arch)
