"""CLI process contracts for offline labs, refusal cases and private local history."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

from check_cli_examples import CLI, ROOT


def run(work):
    env = dict(os.environ, OBDETEKTIV_DATA_ROOT=str(work / "private"))
    shutil.copytree(ROOT / "examples", work / "examples")
    count = 0

    def invoke(*args, refuse=False):
        nonlocal count
        count += 1
        print(count, args[0], args[1] if len(args) > 1 else "", flush=True)
        result = subprocess.run(["dotnet", str(CLI), *args], env=env, cwd=work, timeout=120, capture_output=True)
        if refuse:
            if result.returncode != 1 or result.stdout or not json.loads(result.stderr).get("error"):
                raise ValueError(f"Expected structured refusal for {args[0]}")
            return
        if result.returncode or result.stderr:
            raise ValueError(f"CLI failure {args[:2]}: {result.stderr[:300]!r}")
        if args[0] == "help":
            return result.stdout.decode("utf-8")
        return json.loads(result.stdout)

    def require(ok):
        if not ok:
            raise ValueError(f"Unexpected result at check {count}")

    help_text = invoke("help")
    require("JSON-Ausgabe" in help_text and "Szenarien ·" in help_text)
    for topic in ("reference-template", "visit-report", "history", "gra-cycle"):
        require(topic in help_text and topic in invoke("help", topic))
    invoke("help", "unknown", refuse=True)
    invoke("help", "history", "unexpected", refuse=True)

    (work / "notes.txt").write_text("<script>synthetic</script>", encoding="utf-8")
    report = invoke("visit-report", "report.html", "--notes", "notes.txt", "--vehicle", "Example",
                    "--fault-lab", "multi", "--history-lab", "cleared", "--data-lab", "mil-on", "--ambient", "7")
    require(report["simulated"] and report["faults"] and not report["live"])
    html = (work / "report.html").read_text(encoding="utf-8")
    require("SIMULATION" in html and "&lt;script&gt;" in html and "<script>synthetic" not in html)
    for options in (["--ambient", "-41"], ["--ambient", "NaN"], ["--codes", "invalid"],
                    ["--codes", "P0128", "--no-codes"], ["--vehicle"], ["--unknown"],
                    ["--notes", "notes.txt", "--notes", "notes.txt"]):
        invoke("visit-report", "invalid.html", *options, refuse=True)
        require(not (work / "invalid.html").exists())

    case = "examples/dossier-demo.json"
    invoke("dossier", "attach-workflow", case, "examples/q5-cruise-workflow.json", "workflow.json")
    invoke("dossier", "remove-workflow", "workflow.json", "without.json")
    require(json.loads((work / "workflow.json").read_bytes()).get("workflow") is not None)
    require(json.loads((work / "without.json").read_bytes()).get("workflow") is None)
    invoke("dossier", "archive-signals", case, case, "Earlier", "archive.json")
    require(invoke("dossier", "signal-archive", "archive.json") is not None)
    invoke("dossier", "signal-archive", case, refuse=True)
    for lab in ("battery-lab", "elm-data-lab", "history-lab", "elm-live-lab", "gra-lab", "stand-lab"):
        cases = invoke(lab, "list")
        if lab == "elm-live-lab":
            require(cases["source"] == "simulation")
            cases = cases["scenarios"]
        require(len(cases) > 1)
        require(invoke(lab, "run", cases[0]["id"]) is not None)
        invoke(lab, "run", "not-a-scenario", refuse=True)
    for command in ("agent help", "dossier help", "dossier demo", "fault-case-demo", "battery-history --example",
                    "elm-data-lab review mil-on", "dtc-info P0128", "dtc-guide P0128 P0401", "reference-review examples/reference-candidate-demo.json",
                    "reference-review examples/reference-baseline-demo.json", "gd101-tp20 plan",
                    "gd101-tp20 inspect examples/gd101-tp20-observation.json",
                    "gd101-tp20 gateway-record examples/gd101-gateway-record.json",
                    "gd101-tp20 gateway-trace examples/gd101-gateway-first.json",
                    "gra-direct review examples/gra-direct-03.json", "gra-module-faults demo",
                    "gra-module-faults examples/gra-module-faults-demo.json", "gra-cycle list", "next-check demo set",
                    "csv-suggest examples/event-synthetic.csv", "standard-obd-review - - - -"):
        require(invoke(*command.split()) is not None)
    for tool in ("carport", "autodiag", "other"):
        template = invoke("reference-template", tool)
        require(template["tool"] == tool and not template["modules"] and template["capturedAt"].startswith("0001-01-01"))
        (work / "blank.json").write_text(json.dumps(template), encoding="utf-8")
        invoke("reference-review", "blank.json", refuse=True)
    invoke("reference-template", "unknown", refuse=True)
    for module in ("19", "03", "16"):
        for family in ("gd101-id", "gd101-tp20"):
            sample = invoke(family, "sample", module)
            require(sample["source"] == "simulation")
            (work / "sample.json").write_text(json.dumps(sample), encoding="utf-8")
            review = invoke(family, "review", "sample.json")
            require(review["source"] == "simulation" and review["liveAllowed"] is False)
            require(invoke(family, "simulate", module)["liveAllowed"] is False)
    for scenario in ("mismatch", "negative", "silent", "supply"):
        require(invoke("gra-direct", "simulate", "03", scenario)["scenario"] == scenario)
    for family in ("gra-cycle", "stand-session"):
        for slot in ("A", "B"):
            args = ["set", slot] if family == "gra-cycle" else [slot]
            data = invoke(family, "sample", *args)
            (work / (slot + ".json")).write_text(json.dumps(data), encoding="utf-8")
        action = "compare" if family == "gra-cycle" else "review"
        require(invoke(family, action, "A.json", "B.json")["source"] == "simulation")
        invoke(family, action, "A.json", "A.json", refuse=True)
        path = work / (family + ".html")
        invoke(family, "html", "A.json", "B.json", path.name)
        original = path.read_bytes()
        require(len(original) > 100)
        invoke(family, "html", "A.json", "B.json", path.name, refuse=True)
        require(original == path.read_bytes())

    def history(*args, db="test.db", refuse=False):
        return invoke("history", "--db", db, *args, refuse=refuse)

    profile = history("add-vehicle", "Test profile", "Synthetic", "Series", "2010", "engine")["id"]
    require(len(history("vehicles")) == 1 and not history("list", profile))
    history("maintenance", profile, "Note", "synthetic-only", "-2", refuse=True)
    note = history("maintenance", profile, "Note", "synthetic-only", "123")["id"]
    require(len(history("list", profile)) == 1)
    history("share", note, "share.json", refuse=True)
    require(not (work / "share.json").exists())
    history("export", note, "private.json")
    history("export", note, "private.json", refuse=True)
    history("backup", "backup.db")
    history("verify-backup", "backup.db")
    history("restore", "backup.db", "copy.db", refuse=True)
    require(not (work / "copy.db").exists())
    history("restore", "backup.db", "copy.db", "--confirm")
    history("restore", "backup.db", "copy.db", "--confirm", refuse=True)
    require("synthetic-only" in history("show", note, db="copy.db")["payload"])
    print(f"Passed {count} CLI process checks including expected refusals.")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="OBDetektiv offline CLI ") as folder:
        run(Path(folder))
