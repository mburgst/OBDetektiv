"""Review local Git history for distribution risks without printing matched values.

No network, checkout or changes to the Git database. Review every reachable blob,
including deleted files. A clean result cannot certify rights or authorship.
"""
import hashlib
import re
import subprocess
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BINARY = (b"MZ", b"\x7fELF", b"SQLite format 3\0", b"PK\x03\x04", b"7z\xbc\xaf\x27\x1c")
PRIVATE_FILE = re.compile(
    rb"(?:^|/)(?:godiag|sessions|recordings|private|backups|logs|recovery)/|"
    rb"(?:^|/)\.env(?:\.|$)|\.(?:pfx|p12|key|pem|dll|exe|sys|msi|db|sqlite|sqlite3|"
    rb"db-wal|db-shm|log|odx|pdx|clb|lbl|autodiag-case\.json)$", re.I)
SECRETS = re.compile(
    rb"-----BEGIN (?:OPENSSH |RSA |EC |DSA |ENCRYPTED )?PRIVATE KEY-----|"
    rb"gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{40,}|AKIA[A-Z0-9]{16}|"
    rb"https?://[^\s/:@]{2,}:[^\s/@]{6,}@")
VIN = re.compile(rb"\b(?:WAU|WA1|WUA|TRU|WVW)[A-HJ-NPR-Z0-9]{14}\b", re.I)
HOME = re.compile(rb"(?i)\b[a-z]:[\\/]+users[\\/]+[\w.-]+[\\/]|/(?:home|Users)/[\w.-]+/")


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT)


def findings(data, path=b""):
    if data.startswith(BINARY):
        yield "archive, executable or database"
    if data.startswith(b"version https://git-lfs.github.com/spec/v1"):
        yield "external LFS object"
    raw = data.replace(b"\0", b"")
    if SECRETS.search(raw):
        yield "credential indicator"
    if HOME.search(raw):
        yield "absolute user path"
    # The report and UI masking tests use the same synthetic value.
    if path in (b"tests/OBDetektiv.Checks/DossierChecks.cs", b"tests/OBDetektiv.UiSmoke/Program.cs"):
        raw = raw.replace(b"WVWZZZ1K" + b"Z6W000001", b"[fixture]")
    # The visit comparison uses a different example. Recognize one reviewed declaration
    # only in that test. Never exempt its value elsewhere, even in the same source file.
    if path == b"tests/OBDetektiv.Checks/VisitVersionChecks.cs":
        declaration = re.search(rb'(?m)^[ \t]*(const string vin = "[A-Z0-9]{17}";)\r?$', raw)
        if declaration and hashlib.sha256(declaration[1]).hexdigest() == (
                "86dadea86f40cc94d3dc08fd8efd5f27ec38f6a07202ef4a6705348ab2b50413"):
            raw = raw[:declaration.start(1)] + b"[fixture]" + raw[declaration.end(1):]
    if VIN.search(raw):
        yield "VIN-like string"


def main():
    if git("rev-parse", "--is-shallow-repository").strip() != b"false":
        raise ValueError("Full Git history required. A shallow checkout cannot be reviewed.")
    commits = git("rev-list", "--all", "--count").strip().decode()
    names = set(git("log", "--all", "--no-renames", "--name-only", "--format=", "-z").split(b"\0"))
    counts = Counter()
    flagged = []
    for path in names:
        if PRIVATE_FILE.search(path):
            flagged.append(("tracked private file type", b"path"))
    objects = {}
    for entry in git("rev-list", "--objects", "--all").splitlines():
        oid, _, path = entry.partition(b" ")
        objects[oid] = path
    with subprocess.Popen(["git", "cat-file", "--batch"], cwd=ROOT, stdin=subprocess.PIPE, stdout=subprocess.PIPE) as stream:
        for oid in objects:
            stream.stdin.write(oid+b"\n")
            stream.stdin.flush()
            obj, kind, size = stream.stdout.readline().split()
            n = int(size)
            if n > 64*1024*1024:
                raise ValueError(f"Oversized Git object {oid[:12].decode()}")
            data = stream.stdout.read(n)
            if obj != oid or len(data) != n or stream.stdout.read(1) != b"\n":
                raise ValueError("Incomplete history review")
            if kind not in (b"blob", b"commit", b"tag"):
                continue
            counts[kind.decode()] += 1
            if kind != b"blob":
                data = data.partition(b"\n\n")[2]
            for reason in findings(data, objects[oid]):
                flagged.append((reason, oid[:12]))
        stream.stdin.close()
        if stream.wait() or counts["commit"] != int(commits) or not counts["blob"]:
            raise ValueError("Incomplete Git object list")
    print(f"Reviewed {commits} commits and {counts['blob']} distinct blobs across local refs.")
    for reason, oid in flagged:
        print(f"Review {oid.decode()} ({reason})")
    if flagged:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
