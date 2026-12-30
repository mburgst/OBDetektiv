"""CLI process contracts for offline labs, refusal cases and private local history."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

from check_cli_examples import CLI, ROOT


# Misspellings, plausible aliases and reserved-looking names must never select an operation.
UNKNOWN_COMMANDS = (
    "dossIer", "stand-Session", "workshop-HTML", "short-command", "help-with-examples",
    "can-channel-review", "cli-command-errors", "_local-only", "_offline-command", "_offline-diagnostic",
    "_diagnostic-report",
)


def run(work):
    env = dict(os.environ, OBDETEKTIV_DATA_ROOT=str(work / "private"))
    shutil.copytree(ROOT / "examples", work / "examples")
    count = 0

    def invoke(*args, refuse=False):
        nonlocal count
        count += 1
        print(count, args[0] if args else "(default)", args[1] if len(args) > 1 else "", flush=True)
        result = subprocess.run(["dotnet", str(CLI), *args], env=env, cwd=work, timeout=120, capture_output=True)
        if refuse:
            if result.returncode != 1 or result.stdout:
                raise ValueError(f"Expected structured refusal for {args[0]}")
            error = json.loads(result.stderr)
            if not error.get("error"):
                raise ValueError(f"Missing refusal reason for {args[0]}")
            if isinstance(refuse, str) and error.get("type") != refuse:
                raise ValueError(f"Expected {refuse} from {args[:2]}: {result.stderr[:180]!r}")
            return error
        if result.returncode or result.stderr:
            raise ValueError(f"CLI failure {args[:2]}: {result.stderr[:300]!r}")
        if not args or args[0] in ("help", "--help"):
            return result.stdout.decode("utf-8")
        return json.loads(result.stdout)

    def require(ok):
        if not ok:
            raise ValueError(f"Unexpected result at check {count}")

    for command in UNKNOWN_COMMANDS:
        error = invoke(command, refuse="ArgumentException")
        require(error["error"] == f"Unbekannter Befehl: {command}" and not error["details"])

    # CLI defaults and abbreviated forms should preserve provenance and diagnostics.
    for family in ("adapter-lab", "probe-lab", "telemetry-lab", "vehicle-lab", "lab"):
        catalog = invoke(family, "list")
        require(catalog["source"] == "simulation" and catalog["scenarios"])
    require(invoke("adapter-lab", "run", "positive")["matchesExpectation"])
    require(invoke("lab", "run", "faults", "empty-faults")["matchesExpectation"])
    for mode in ("dossier", "run"):
        require(invoke("vehicle-lab", mode, "healthy", "resume")["source"] == "simulation")
    for action in ("adapter-lab", "probe-lab", "lifecycle-lab", "telemetry-lab", "lab", "vehicle-lab"):
        invoke(action, "run", refuse="ArgumentException")
    invoke("reference-template", refuse="ArgumentException")
    invoke("faults", "--demo", "--scenario", refuse="ArgumentException")
    invoke("faults", "--demo", "--scenario", "9000", refuse="ArgumentException")
    require(invoke("battery-history", "absent-history.json")["records"] == [])
    require(invoke("dossier")["commands"] == invoke("dossier", "help")["commands"])
    for size in (16001, 64001):
        (work / "oversize.csv").write_bytes(b"x" * size)
        invoke("dossier", "cruise", "oversize.csv", "unknown", "oversize.json", refuse="InvalidDataException")
        require(not (work / "oversize.json").exists())
    for op, arity in (("note", 6), ("attach-faults", 3), ("remove-reference", 2)):
        invoke("dossier", op, *(["missing.json"] * arity), refuse="FileNotFoundException")
    # These are public, supervised simulation commands with a closed set of synthetic outcomes.
    for scenario, state in (([], "simulated"), (["timeout"], "read-timeout"),
                            (["wrong-id"], "unexpected-id"), (["cleanup"], "cleanup-unconfirmed")):
        result = invoke("gd101-tp20", "supervise", *scenario)
        require(result["source"] == "simulation" and result["state"] == state
                and not result["liveAllowed"] and not result["routeConfirmed"])
    invoke("gd101-tp20", "long-sample", "bad", refuse=True)
    package = invoke("gra-cycle", "sample", "set", "A")
    for field in ("capture", "catalog"):
        (work / (field + ".json")).write_text(json.dumps(package[field]), encoding="utf-8")
    packed = invoke("gra-cycle", "pack", "capture.json", "catalog.json", "-", "A", "working", "12.5", "packed.json")
    require(packed["saved"] and json.loads((work / "packed.json").read_bytes())["context"]["supplyVolts"] == 12.5)
    profile_id = "1" * 32
    invoke("gra-cycle", "pack", "capture.json", "catalog.json", profile_id, "A", "unknown", "-", "bad.json", refuse=True)
    require(not (work / "bad.json").exists())
    invoke("gra-cycle", "pack", "capture.json", " ", "-", "A", "working", "-", "no-catalog.json",
           refuse="ArgumentException")
    require(not (work / "no-catalog.json").exists())
    for invalid in ("0", "51"):
        invoke("bench", invalid, refuse="ArgumentOutOfRangeException")
    invoke("bench", "3", "extra", refuse="ArgumentException")
    invoke("plan", "invalid", "extra", refuse="ArgumentException")
    invoke("reference-drive", "compare", "-", "a.json", refuse="ArgumentException")
    invoke("reference-drive", "invalid", "-", "a.json", "b.json", refuse="ArgumentException")
    invoke("agent", "cruise", "missing.csv", "manual", "extra", refuse="ArgumentException")
    stand = ["stand-session", "create", profile_id, "cycle", "2026-03-01T10:00:00Z", "on", "unknown", "none", "Note"]
    require(invoke(*stand, "-", "-", "stand.json")["saved"])
    require(json.loads((work / "stand.json").read_bytes())["note"] == "Note")
    invoke(*stand, "-", "packed.json", "mixed.json", refuse=True)
    invoke(*stand, "packed.json", "-", "mixed.json", refuse=True)
    require(not (work / "mixed.json").exists())
    drive = invoke("telemetry", "--demo")
    require(len(drive["frames"]) == 120)
    telemetry = ["history", "--db", "measurements.db"]
    vehicle_id = invoke(*telemetry, "add-vehicle", "Measurements", "Synthetic", "Series", "2010", "engine")["id"]
    for number, day in enumerate(("01", "02")):
        for i, frame in enumerate(drive["frames"]):
            frame["capturedAt"] = f"2026-01-{day}T08:{i // 60:02d}:{i % 60:02d}+00:00"
        name = f"telemetry-{day}.json"
        (work / name).write_text(json.dumps(drive), encoding="utf-8")
        item = invoke(*telemetry, "import", vehicle_id, "telemetry", name, "Drive", *([] if number else ["1000"]),
                      "--captured", "2026-03-01T11:00:00+01:00")
        require(item["source"] == "simulation" and item["capturedAt"].startswith(f"2026-01-{day}T08:00:00"))
        if number == 0:
            previous = item["id"]
    for metric in ([], ["rpm"]):
        comparison = invoke(*telemetry, "compare", previous, item["id"], *metric)
        require(comparison["kind"] == "telemetry" and comparison["result"]["meanChange"] == 0)
    invoke(*telemetry, "compare", item["id"], previous, refuse=True)
    require(invoke("replay", name) == drive)
    for question in ("key-on", "boost"):
        require(invoke("quality", question, name)["source"] == "simulation")
    # Invalid or duplicate settings must never replace a previously saved profile.
    invoke(*telemetry, "countercheck-settings", refuse="ArgumentException")
    settings = [*telemetry, "countercheck-settings", vehicle_id]
    defaults = invoke(*settings)
    saved = invoke(*settings, "--available", "basic,pressure", "--minutes", "1440")
    require(saved["minutes"] == 1440 and invoke(*settings) == saved)
    for invalid in (("--minutes", "unlimited", "--minutes", "1"), ("--minutes", "0"),
                    ("--available", "all,basic"), ("--minutes", "1", "--reset"),
                    ("--reset", "--available", "all"), ("--available", "none", "extra")):
        invoke(*settings, *invalid, refuse="ArgumentException")
    require(invoke(*settings) == saved)
    single = invoke(*settings, "--minutes", "unlimited")
    require(single.get("minutes") is None and single["available"] == saved["available"])
    require(invoke(*settings, "--reset") == defaults and invoke(*settings) == defaults)
    invoke(*telemetry, "visit-check", refuse="ArgumentException")
    invoke(*telemetry, "visit-capture", vehicle_id, profile_id, "1", "reference", "review",
           "--manual", "100", "100", "test", refuse="InvalidDataException")
    # Manual findings are selected by number and cause in one specific review.
    manual = [*telemetry, "visit-check", vehicle_id, profile_id]
    invoke(*manual, "1", "reference", "review", refuse="ArgumentException")
    invoke(*manual, "1", "reference", "review", "supports", "a", "b", refuse="ArgumentException")
    invoke(*manual, "1", "reference", "review", "clear", "note", refuse="ArgumentException")
    invoke(*manual, "1", "reference", "review", "verified", refuse="ArgumentException")
    invoke(*manual, "--profile", "one", "reference", "review", "supports", refuse="FormatException")
    invoke(*manual, "--profile", "1", "reference", "review", "inconclusive", "x" * 401,
           refuse="InvalidDataException")
    invoke(*manual, "1", "reference", "review", "supports", "a\tb", refuse="InvalidDataException")
    recurrent = [*telemetry, "visit-recurrences"]
    # Invalid budget options must be rejected before attempting to open a review.
    for options in (
        ("--minutes",), ("--available",), ("--minutes", "1441"), ("--minutes", "+1"),
        ("--minutes", "1.5"), ("--minutes", "1", "--minutes", "2"),
        ("--available", "basic", "--available", "extended"),
        ("--available", "all,context"), ("--available", "none,context"), ("--available", "basic,basic"),
        ("--available", "basic,"), ("--available", "Basic"), ("--available", "1"),
        ("--available", "64"), ("--available", "-1"), ("--available", "basic,64"),
    ):
        invoke(*recurrent, vehicle_id, profile_id, "--profile", "1", *options, refuse="ArgumentException")
    # A supported override reaches the deliberately missing visit instead of failing parsing.
    for options in (("--available", "all"), ("--minutes", "unlimited")):
        invoke(*recurrent, vehicle_id, profile_id, "--profile", "1", *options, refuse="InvalidDataException")
    invoke(*manual, "1", "--available", "64", "reference", "review", "supports", refuse="ArgumentException")
    invoke(*recurrent, "-", refuse="ArgumentException")
    invoke(*recurrent, vehicle_id, profile_id, "--profile", "1", "extra", refuse="ArgumentException")
    invoke(*recurrent, vehicle_id, profile_id, "--profile", "abc", refuse="FormatException")
    invoke(*recurrent, "-", profile_id, "--profile", refuse="InvalidOperationException")
    invoke(*recurrent, vehicle_id, profile_id, "--profile", refuse=True)
    for scope in (vehicle_id, "-"):
        require(invoke(*telemetry, "visit-versions", scope, profile_id) == [])
        invoke(*telemetry, "compare-visit", scope, profile_id, "1", "2", refuse=True)
        invoke(*telemetry, "restore-visit", scope, profile_id, "1", "2", "--confirm", refuse=True)
        require(not invoke(*telemetry, "delete-visit", scope, profile_id, "2", "--confirm")["deleted"])
    invoke(*telemetry, "restore-visit", "-", profile_id, "1", "2", "no", refuse="ArgumentException")
    invoke(*telemetry, "compare-visit", "--align", "utc", refuse="ArgumentException")
    invoke(*telemetry, "compare-visit", "-", profile_id, "1", "2", "--align", refuse="ArgumentException")
    require(len(invoke(*telemetry, "list", vehicle_id)) == 2)

    help_text = invoke("help")
    require(invoke() == help_text == invoke("--help"))
    require("JSON-Ausgabe" in help_text and "Szenarien ·" in help_text)
    for topic in ("reference-template", "visit-report", "history", "gra-cycle"):
        require(topic in help_text and topic in invoke("help", topic))
    invoke("help", "unknown", refuse=True)
    invoke("help", "history", "unexpected", refuse=True)

    # Invalid selections only. None of these argument lists can reach device discovery.
    invoke("elm-ports", "extra", refuse="ArgumentException")
    invoke("engine-uds", "invalid", "invalid", "no", "--confirm-engine-route", refuse="ArgumentException")
    # The synthetic port and all-zero placeholder are format fixtures only. Each
    # list fails plan validation in the parent, before any worker is constructed.
    fake = ("COM999", "0" * 64)
    for seconds in ("invalid", "14", "61"):
        invoke("elm-battery", *fake, seconds, "--confirm-stationary", "--confirm-start-test",
               refuse="ArgumentException")
    for samples, interval, options in (("x", "1", []), ("1", "x", []), ("301", "1", []),
                                       ("1", "1", ["--extended"]), ("1", "11", ["--out", "never.json"])):
        invoke("elm-live", *fake, samples, interval, "--confirm-stationary-stable", "--confirm-mode01",
               *options, refuse="ArgumentException")
    require(not (work / "never.json").exists())
    for command, flags in (
        ("elm-probe", ["--confirm-stationary"]),
        ("elm-battery", ["invalid", "--confirm-stationary", "no"]),
        ("elm-battery", ["invalid", "--confirm-stationary", "--confirm-start-test"]),
        ("elm-faults", ["--confirm-stationary-stable", "no"]),
        ("elm-faults", ["--confirm-stationary-stable", "--confirm-0100-03"]),
        ("elm-data", ["--confirm-stationary-stable", "no"]),
        ("elm-data", ["--confirm-stationary-stable", "--confirm-standard-read"]),
        ("elm-live", ["0", "0", "--confirm-stationary-stable", "no"]),
        ("elm-live", ["0", "0", "--confirm-stationary-stable", "--confirm-mode01"]),
        ("elm-live", ["0", "0", "--confirm-drive-passive", "--confirm-mode01", "--extended"]),
        ("engine-uds", ["--confirm-stationary", "no"]),
    ):
        invoke(command, "invalid", "invalid", *flags, refuse="ArgumentException")
    for option in (["--unknown"], ["--bad", "x"], ["--sha256", "bad"],
                   ["--sha256", "bad", "--unknown", "bad"], ["--sha256", "bad", "--dll-path", "relative"]):
        invoke("probe", "invalid", "--confirm", *option, refuse="ArgumentException")
    for suffix in ([], ["--bad", "out"], ["--out", " "], ["--out", "--bad"], ["--out", "never.json"]):
        invoke("obd-snapshot", "invalid", "--confirm-stationary", "--sha256", "bad", "--dll-path",
               "relative", *suffix, refuse="ArgumentException")
    for command in ("obd-route", "obd-faults"):
        invoke(command, "invalid", "--confirm-stationary", refuse="ArgumentException")
    require(not (work / "never.json").exists())

    invoke("visit-report", "invalid.html", "--ambient", "51", refuse=True)
    require(not (work / "invalid.html").exists())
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

    def check_stand_series():
        # Assign A and B by outcome even when input order is reversed.
        starts = ("B.json", "A.json")
        series = invoke("stand-session", "series", *starts)
        require(series["schema"] == "autodiag.stand-series.v1" and series["source"] == "simulation")
        require(series["pair"]["a"]["reportedCruise"] == "working" and series["pair"]["b"]["reportedCruise"] == "failed")
        invoke("stand-session", "series", "A.json", refuse=True)
        sheet = work / "starts.html"
        invoke("stand-session", "series-html", sheet.name, "A.json", "A.json", refuse=True)
        require(not sheet.exists())
        saved = invoke("stand-session", "series-html", sheet.name, *starts)
        require(saved == {"source": "simulation", "saved": True})
        original = sheet.read_bytes()
        require(all(label in original for label in (b"SIMULATION", b"Gegenprobe", b"Demo-A", b"Demo-B")))
        invoke("stand-session", "series-html", sheet.name, *reversed(starts), refuse=True)
        require(sheet.read_bytes() == original)

    for family in ("gra-cycle", "stand-session"):
        for slot in ("A", "B"):
            args = ["set", slot] if family == "gra-cycle" else [slot]
            data = invoke(family, "sample", *args)
            (work / (slot + ".json")).write_text(json.dumps(data), encoding="utf-8")
        action = "compare" if family == "gra-cycle" else "review"
        require(invoke(family, action, "A.json", "B.json")["source"] == "simulation")
        invoke(family, action, "A.json", "A.json", refuse=True)
        if family == "stand-session":
            check_stand_series()
        path = work / (family + ".html")
        invoke(family, "html", "A.json", "B.json", path.name)
        original = path.read_bytes()
        require(len(original) > 100)
        invoke(family, "html", "A.json", "B.json", path.name, refuse=True)
        require(original == path.read_bytes())

    def guide(*options, refuse=False):
        return invoke("stand-session", "series", *options, "B.json", "A.json", refuse=refuse)

    require(guide()["guide"]["next"]["id"] == "assignment")
    answers = "assignment=yes,transfer=no"
    conflict = guide("--answers", answers)["guide"]
    require(conflict["next"]["id"] == "repeat-transfer" and conflict["causes"][0]["status"] == "mixed")
    for bad in ("transfer=yes", "assignment=no,transfer=yes", "assignment=maybe", "assignment", "a" * 257):
        guide("--answers", bad, refuse=True)
    invoke("stand-session", "series-html", "guide.html", "--answers", answers, "A.json", "B.json")
    require("Widerspruch" in (work / "guide.html").read_text(encoding="utf-8"))

    # Commands that use synthetic data must require an explicit choice and keep the label on disk.
    for command in ("scan", "faults", "cruise", "telemetry"):
        invoke(command, refuse=True)
    require(invoke("scan", "--demo")["source"] == "simulation")
    require(invoke("faults", "--demo", "--scenario", "healthy")["faults"] == [])
    for bad in ("0", "unknown", "--out"):
        invoke("faults", "--demo", "--scenario", bad, refuse=True)
    require(invoke("cruise", "--demo", "--step", "on")["source"] == "simulation")
    report = invoke("cruise", "--demo", "--out", "cruise.json")
    require(report["source"] == "simulation" and invoke("report", "cruise.json") == report)
    require(invoke("assess", "cruise.json")["source"] == "simulation")
    invoke("cruise", "--demo", "--out", "cruise.json", refuse=True)
    require(json.loads((work / "cruise.json").read_bytes()) == report)

    recording = invoke("telemetry", "--demo", "--seconds", "60", "--out", "drive.json")
    require(recording["source"] == "simulation" and len(recording["frames"]) == 60)
    require(invoke("replay", "drive.json", "--csv", "drive.csv") == recording)
    csv = (work / "drive.csv").read_text(encoding="utf-8-sig")
    require(csv.startswith("source;timestamp;") and all(row.startswith("simulation;") for row in csv.splitlines()[1:]))
    invoke("replay", "drive.json", "--csv", "drive.csv", refuse=True)
    require((work / "drive.csv").read_text(encoding="utf-8-sig") == csv)
    for options in ([], ["--motor", "2.0 TDI"], ["--engine", "benzin"], ["--engine", "diesel", "--motor", "2.0"]):
        analysis = invoke("live-review", "drive.json", *options)
        require(analysis["source"] == "simulation" and analysis["frames"] == 60)
    for options in (["--engine"], ["--engine", "invalid"], ["--unknown", "value"]):
        invoke("live-review", "drive.json", *options, refuse=True)
    require(invoke("telemetry-review", "drive.json")["durationSeconds"] == 59)
    require(invoke("telemetry-compare", "drive.json", "rpm", "speed", "--window", "5")["durationSeconds"] == 5)
    require(invoke("telemetry-compare", "drive.json", "rpm", "speed")["durationSeconds"] == 59)
    require(invoke("plan", "cruise") in invoke("plan"))
    timings = invoke("bench")["measurements"]
    require(len(timings) == 3 and all(t["iterations"] == 5 for t in timings))
    require(invoke("agent", "cruise", "examples/agent-resume-transfer.csv") ==
            invoke("agent", "cruise", "examples/agent-resume-transfer.csv", "unknown"))
    require(invoke("thermostat-compare", "drive.json", "drive.json")["change"] == "notComparable")
    invoke("repair-compare", "examples/q5-offline-package.json", "drive.json", "drive.json", refuse=True)
    require(invoke("telemetry-lab", "dossier", "warmup")["source"] == "simulation")
    require(invoke("lifecycle-lab", "run", "success")["matchesExpectation"])
    trials = invoke("elm-live-lab", "suite")
    require(trials["source"] == "simulation" and trials["passed"] == trials["total"] > 0)

    # Keep the source and unknown capture time of the simulated snapshot unchanged.
    data = invoke("elm-data-lab", "run", "mil-on")["result"]["data"]
    require(data["source"] == "simulation-elm" and data["capturedUtc"] is None)
    vehicle = "vehicle.json"
    (work / vehicle).write_text(json.dumps({"schema": "autodiag.vehicle-data.v1", "data": data}), encoding="utf-8")
    require(invoke("readiness-guide", vehicle)["level"] == "abnormal")
    require(invoke("freeze-story", vehicle)["code"] == "P0128")
    healthy = invoke("elm-data-lab", "run", "diesel")["result"]["data"]
    (work / "healthy.json").write_text(json.dumps({"schema": "autodiag.vehicle-data.v1", "data": healthy}), encoding="utf-8")
    invoke("freeze-story", "healthy.json", refuse="InvalidOperationException")
    require(invoke("freeze-coverage", vehicle, "drive.json")["state"] == "unknown")
    require(invoke("vehicle-data-compare", vehicle, vehicle)[0]["level"] == "abnormal")
    require(invoke("vehicle-history", "--store")["summary"]["level"] == "notAssessable")
    require(invoke("battery-history")["records"] == [])
    view = invoke("vehicle-history", vehicle, "--vehicle", "<script>demo</script>", "--html", "vehicle.html")
    require(view["summary"]["level"] == "notAssessable" and view["skipped"] == 0)
    saved = (work / "vehicle.html").read_bytes()
    require(saved and b"<script>demo" not in saved)
    for options in (["--store", vehicle], [vehicle, "--unknown"], [vehicle, "--html", "invalid.txt"],
                    [vehicle, "--html", "vehicle.html"], [vehicle, "--html", "a.html", "--html", "b.html"]):
        invoke("vehicle-history", *options, refuse=True)
    require((work / "vehicle.html").read_bytes() == saved and not (work / "invalid.txt").exists())

    matrix = "examples/signal-matrix.csv"
    require(invoke("signal-assess", matrix)["source"] == "manual-unverified")
    require(invoke("workshop-html", matrix, "matrix.html")["source"] == "manual-unverified")
    invoke("workshop-html", matrix, "matrix.html", refuse=True)
    require("manual-unverified" in (work / "matrix.html").read_text(encoding="utf-8"))
    require(invoke("csv-suggest", "examples/event-synthetic.csv", "--start", "2026-01-01T10:00:00+01:00")["timeFormat"] == "elapsed-seconds")
    invoke("csv-suggest", "examples/event-synthetic.csv", "--start", "2026-01-01T10:00:00", refuse=True)
    require(invoke("dtc-decode", "43010128")["codes"] == ["P0128"])
    invoke("dtc-decode", "430128", refuse=True)
    require(invoke("uds-identity-decode", "62F18754455354")["source"] == "offline-unverified")
    require(invoke("uds-offline", "part", "7F2231")["source"] == "offline-unverified")
    require(invoke("uds-dtc-decode", "5902FF")["records"] == [])
    invoke("uds-identity-decode", "7F2231", refuse=True)
    invoke("workspace-review", case, refuse=True)
    invoke("journal-review", case, refuse=True)
    support = invoke("support-info")
    require(support["liveScope"] == "experimental" and str(work) not in json.dumps(support))
    if support["architecture"] in ("X64", "X86"):
        require(invoke("runtime-check", support["architecture"].lower())["compatible"])
        other = "x64" if support["architecture"] == "X86" else "x86"
        count += 1
        mismatch = subprocess.run(["dotnet", str(CLI), "runtime-check", other],
                                  env=env, cwd=work, timeout=120, capture_output=True)
        require(mismatch.returncode == 2 and not mismatch.stderr and not json.loads(mismatch.stdout)["compatible"])

    # Missing arguments and unknown lab actions must stop at the public command parser.
    for command in ("stand-session", "supply-review", "next-check", "gra-cycle", "gra-lab", "stand-lab",
                    "elm-lab", "elm-fault-lab", "elm-live-lab", "elm-data-lab", "battery-lab", "history-lab",
                    "probe-lab", "lifecycle-lab", "adapter-lab", "telemetry-lab", "vehicle-lab", "lab",
                    "gd101-tp20", "gd101-id", "gra-direct", "invalid-command"):
        invoke(command, "not-an-action", refuse=True)
    for command in ("readiness-guide", "vehicle-history", "vehicle-data-compare", "live-review", "elm-battery",
                    "elm-probe", "elm-data", "elm-faults", "elm-live", "engine-uds", "obd-route",
                    "obd-snapshot", "obd-faults"):
        invoke(command, refuse=True)
    invoke("battery-history", "a", "b", refuse=True)
    invoke("elm-live", "--extended", refuse=True)

    # A bad command shape must be refused before opening an input file. No driver, port or worker.
    for command in (
        "session-review module-history recorder-plan electrical-plan guided-signals journal-review workflow-review "
        "workflow-validate repeat-signals investigation csv-preview hypotheses fault-case-review fault-case-html "
        "package-review repair-compare event-review workspace-review measurement-review digital-review standard-obd-review "
        "reference-plan reference-review reference-compare inventory-review route-review kwp-offline tp20-offline freeze-offline "
        "definition-profiles definitions signal-decode uds-trace telemetry-compare uds-demo uds-offline signal-assess "
        "telemetry-review uds-dtc-decode uds-identity-decode dtc-info dtc-decode workshop-html route-decode replay assess report "
        "supply-review next-check freeze-story freeze-coverage thermostat-compare quality"
    ).split():
        invoke(command, refuse="ArgumentException")
    for command in ("fault-case-demo", "digital-demo", "inventory-template", "modules", "support-info", "plan", "bench"):
        invoke(command, "unexpected", "extra", refuse="ArgumentException")
    invoke("module-history", *(["missing.json"] * 33), refuse="ArgumentException")
    invoke("csv-preview", matrix, "automatic", refuse="ArgumentException")
    for ext, flag, delimiter in [("csv", "comma", ","), ("tsv", "tab", "\t")]:
        name = "columns." + ext
        (work / name).write_text("t" + delimiter + "n\n1" + delimiter + "42\n", encoding="utf-8")
        preview = invoke("csv-preview", name, flag)
        require(preview["headers"] == ["t", "n"] and preview["rows"] == [["1", "42"]])
    for command in (
        "demo diff recheck recheck-html review cruise preview-signals update-signals telemetry attach-faults "
        "attach-events attach-workflow remove-workflow remove-reference definition-match archive-signals signal-archive "
        "merge-digital note html"
    ).split():
        invoke("dossier", command, *(["missing"] * 8), refuse="ArgumentException")
    require(invoke("agent")["mode"] == "offline-only")
    for sub in ("cruise", "cruise-demo", "telemetry", "other"):
        invoke("agent", sub, refuse="ArgumentException")
    require(invoke("agent", "cruise-demo", "cruise.json") is not None)
    for context in ([], ["unknown"]):
        require(invoke("agent", "telemetry", "coolant", "drive.json", *context) is not None)
    (work / "oversize.csv").write_bytes(b"x" * 64001)
    invoke("agent", "cruise", "oversize.csv", refuse="InvalidDataException")
    invoke("signal-assess", "oversize.csv", refuse="InvalidDataException")
    invoke("workshop-html", "oversize.csv", "oversize.html", refuse="InvalidDataException")
    require(not (work / "oversize.html").exists())

    # Each lab report must preserve its provenance independently, including an empty local store.
    for index, (options, simulated, faults, live) in enumerate((
        ([], False, False, False),
        (["--no-codes", "--ambient", "-40"], False, True, False),
        (["--codes", "P0128,P0401", "--ambient", "50"], False, True, False),
        (["--history-store"], False, False, False),
        (["--history-lab", "stable"], True, False, False),
        (["--data-lab", "mil-on"], True, False, False),
        (["--live", "drive.json"], True, False, True),
    )):
        name = f"synthetic-{index}.html"
        result = invoke("visit-report", name, *options)
        require((result["simulated"], result["faults"], result["live"]) == (simulated, faults, live))
        require((work / name).stat().st_size > 100)
    for size in (8001, 32001):
        (work / "long.txt").write_text("x" * size, encoding="utf-8")
        invoke("visit-report", "invalid.html", "--notes", "long.txt", refuse=True)
    for options in (["--codes", ",".join(["P0128"] * 257)], ["--ambient", "50.01"],
                    ["--history-lab", "stable", "--history-store"], ["--history-store", "--history-lab", "stable"],
                    ["--fault-lab", "multi", "--codes", "P0128"], ["--vehicle", "--no-codes"]):
        invoke("visit-report", "invalid.html", *options, refuse=True)
    require(not (work / "invalid.html").exists())
    require(invoke("thermostat-review", "drive.json", "--no-codes") is not None)
    for lab in ("battery-lab", "elm-data-lab", "history-lab"):
        suite = invoke(lab, "suite")
        require(suite["source"] == "simulation" and suite["total"] == suite["passed"] > 0)
    require(invoke("elm-lab", "list"))
    require(invoke("elm-lab", "run", "normal")["passed"])
    adapter = invoke("elm-lab", "capture", "normal")
    (work / "adapter.json").write_text(json.dumps(adapter), encoding="utf-8")
    require(invoke("elm-review", "adapter.json")["source"] == "simulation")
    require(invoke("elm-review", "adapter.json", "adapter.html")["source"] == "simulation")
    require("SIMULATION" in (work / "adapter.html").read_text(encoding="utf-8"))
    invoke("elm-review", "adapter.json", "adapter.html", refuse=True)
    require(invoke("readiness-guide", "--data-lab", "mil-on")["level"] == "abnormal")
    invoke("readiness-guide", "--data-lab", "no-route", refuse=True)
    invoke("elm-data-lab", "review", "no-route", refuse=True)
    require(invoke("gra-direct", "sample", "03") is not None)
    require(invoke("gd101-tp20", "abi", "03", "timeout") is not None)
    for command in ("trigger-review", "acquisition-plan", "probe-review", "motor-preview", "quality",
                    "gra-review", "elm-review", "visit-report", "thermostat-review", "worker-check",
                    "csv-suggest", "csv-import", "series-review", "correlation-review", "gra-module-faults",
                    "driver-file-check", "driver-check", "dtc-guide"):
        invoke(command, refuse="ArgumentException")
    for command in ("probe-review --journal", "worker-check other", "quality other drive.json",
                    "csv-suggest a --typo 1", "series-review drive.json bad 1 rpm",
                    "series-review drive.json 1 bad rpm", "correlation-review drive.json bad rpm speed",
                    "trigger-review drive.json rpm above bad 1 1 1 1", "driver-file-check a --bad value",
                    "vehicle-lab unknown other", "lab unknown a b", "adapter-lab unknown a"):
        invoke(*command.split(), refuse="ArgumentException")
    # Only incomplete commands with a non-device placeholder and no confirmations.
    for command, args in (
        ("elm-battery", ["invalid", "invalid", "0", "no", "no"]),
        ("elm-data", ["invalid", "invalid", "no", "no"]),
        ("elm-faults", ["invalid", "invalid", "no", "no"]),
        ("elm-probe", ["invalid", "invalid", "no"]),
        ("elm-live", ["invalid", "invalid", "0", "0", "no", "no"]),
        ("elm-live", ["invalid", "invalid", "0", "0", "no", "no", "--out", "never.json"]),
        ("elm-live", ["invalid", "invalid", "0", "0", "no", "no", "--bad", "never.json"]),
        ("engine-uds", ["invalid", "invalid", "no", "no"]),
        ("obd-snapshot", ["invalid", "no"]),
    ):
        invoke(command, *args, refuse="ArgumentException")
    require(not (work / "never.json").exists())
    for args in (["--db"], ["vehicles", "--captured", "0"], ["import", "--captured"]):
        invoke("history", *args, refuse="ArgumentException")

    def history(*args, db="test.db", refuse=False):
        return invoke("history", "--db", db, *args, refuse=refuse)

    require(Path(history("path")["path"]).name == "test.db")
    require(history()["commands"] == history("help")["commands"])
    history("attach-reference", "missing.json", "absent", "new.json", refuse=True)
    require(not (work / "new.json").exists())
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
    # A failed deletion, bad date or malformed import leaves the existing database unchanged.
    require(history("visits", "-") == [] and history("visits", profile) == [])
    for args in (["restore", "backup.db", "extra.db", "no"], ["delete", note, "no"],
                 ["delete-vehicle", profile, "no"], ["delete-visit", "-", note, "1", "no"],
                 ["import"], ["import-reference"], ["maintenance"], ["compare"], ["bind-dossier"],
                 ["attach-reference"], ["show", note, "--captured", "2026-01-01"], ["import", "--captured"],
                 ["reference-plan"], ["module-history"], ["unknown"]):
        history(*args, refuse=True)
    invoke("history", "--db", refuse="ArgumentException")
    require(not (work / "extra.db").exists() and len(history("list", profile)) == 1)
    require(history("delete", note, "--confirm")["deleted"])
    require(history("list", profile) == [])
    require(history("delete-vehicle", profile, "--confirm")["deleted"] and not history("vehicles"))
    require("synthetic-only" in history("show", note, db="copy.db")["payload"])
    # Reuse the isolated backup. A manual note cannot be used as evidence in a fault comparison.
    history("fault-case", note, note, db="copy.db", refuse="InvalidDataException")
    history("compare", note, note, db="copy.db", refuse="InvalidDataException")
    history("compare", note, note, "rpm", db="copy.db", refuse="InvalidDataException")
    history("advise", note, "cruise", db="copy.db", refuse="InvalidDataException")
    require(history("list-dossier-references", profile, db="copy.db") == [])
    simulated = history("import", profile, "cruise", "cruise.json", "Demo", db="copy.db")
    advice = history("advise", simulated["id"], "cruise", db="copy.db")
    require(advice["historical"] is True and advice["entryId"] == simulated["id"])
    history("import", profile, "cruise", "cruise.json", "Demo", "120", db="copy.db")
    history("import", profile, "cruise", "cruise.json", "Demo", "120", "extra", db="copy.db",
            refuse="ArgumentException")
    print(f"Passed {count} CLI process checks including expected refusals.")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="OBDetektiv offline CLI ") as folder:
        run(Path(folder))
