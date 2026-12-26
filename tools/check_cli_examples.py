"""Exercise the published CLI examples with isolated synthetic inputs after a Release build."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
TFM = ET.parse(ROOT / "Directory.Build.props").findtext(".//TargetFramework")
CLI = ROOT / "src/OBDetektiv.Cli/bin/Release" / TFM / "OBDetektiv.Cli.dll"

# Ordered dependencies. Each line uses literal arguments without shell expansion.
COMMANDS = """\
status
telemetry-lab recording voltage-dips
correlation-review correlation-lab-ci.json 5 rpm voltage load
plan cruise
modules
reference-compare examples/reference-baseline-demo.json examples/reference-candidate-demo.json
reference-plan examples/reference-baseline-demo.json cruise
standard-obd-review 4101810FC848 43010571 47010571 4A00
uds-demo part positive
uds-demo faults unsupported
definitions examples/definitions-demo.json
signal-decode examples/definitions-demo.json demo-switch DEMO DEMO-A 0001 synthetic AA0104
uds-trace examples/uds-trace-demo.json
history help
agent cruise examples/agent-resume-transfer.csv automatic
route-decode 410008000001
support-info
kwp-offline local 06 6106AABB
tp20-offline examples/tp20-synthetic.txt
freeze-offline 05 00 42050082
route-review examples/route-trace-synthetic.json
inventory-review examples/inventory-synthetic.json
inventory-template
digital-review examples/digital-resume-demo.json
digital-demo
telemetry --demo --seconds 601 --cold --out measurement-demo.json
measurement-review measurement-demo.json examples/measurement-selection-demo.json
series-review measurement-demo.json 5 10 coolant rpm voltage
fault-case-review examples/fault-case-demo.json
fault-case-html examples/fault-case-demo.json fault-case-ci.html
dossier review examples/dossier-demo.json
guided-signals examples/dossier-demo.json
acquisition-plan examples/dossier-demo.json
recorder-plan battery
trigger-review examples/trigger-voltage-demo.json voltage below 12.5 0.2 2 2 2
electrical-plan examples/dossier-demo.json
definition-profiles examples/definitions-demo.json DEMO DEMO-A 0001 synthetic
dossier merge-digital examples/dossier-demo.json examples/digital-resume-demo.json dossier-ci.json
dossier html dossier-ci.json dossier-ci.html
dossier diff examples/dossier-demo.json dossier-ci.json
adapter-lab suite
lifecycle-lab suite
lab suite
vehicle-lab run combined resume brake-pedal faults modules
vehicle-lab run engine-unavailable resume faults modules
hypotheses examples/dossier-demo.json
investigation examples/dossier-demo.json
workflow-validate examples/q5-cruise-workflow.json
workflow-validate examples/q5-coolant-workflow.json
workflow-validate examples/q5-battery-workflow.json
workflow-review examples/q5-cruise-workflow.json examples/dossier-demo.json
repeat-signals examples/dossier-demo.json examples/dossier-demo.json
dossier attach-workflow examples/dossier-demo.json examples/q5-cruise-workflow.json workflow-dossier-ci.json
dossier archive-signals workflow-dossier-ci.json examples/dossier-demo.json run-A archive-dossier-ci.json
dossier signal-archive archive-dossier-ci.json
dossier html archive-dossier-ci.json archive-dossier-ci.html
csv-preview examples/external-csv-demo.csv semicolon
csv-import examples/external-csv-demo.csv examples/external-csv-mapping.json external-ci.json
telemetry-review external-ci.json
package-review examples/q5-offline-package.json
event-review examples/q5-offline-package.json measurement-demo.json
csv-import examples/event-synthetic.csv examples/event-synthetic-mapping.json event-ci.json
event-review examples/q5-offline-package.json event-ci.json
dossier telemetry coolant event-ci.json unknown event-dossier-ci.json
dossier attach-events event-dossier-ci.json examples/q5-offline-package.json event-dossier-rules-ci.json
investigation event-dossier-rules-ci.json
session-review examples/dossier-demo.json
module-history examples/reference-baseline-demo.json examples/reference-history-demo.json
gra-cycle demo set
bench 3
""".splitlines()


def run(work):
    shutil.copytree(ROOT / "examples", work / "examples")
    env = dict(os.environ, OBDETEKTIV_DATA_ROOT=str(work / "private"))
    for index, command in enumerate(COMMANDS, 1):
        print(f"{index}/{len(COMMANDS)} {command}", flush=True)
        output = subprocess.run(
            ["dotnet", str(CLI), *command.split()], check=True, stdout=subprocess.PIPE,
            env=env, cwd=work, timeout=120
        ).stdout
        if command.startswith("telemetry-lab "):
            (work / "correlation-lab-ci.json").write_bytes(output)
        elif command == "gra-cycle demo set":
            result = json.loads(output)
            if (result["source"], result["changed"], result["same"]) != ("simulation", 1, 11) or not result["nextCheck"]:
                raise ValueError("The README demonstration no longer matches the CLI")
        elif command.startswith("bench "):
            benchmark = ROOT / "artifacts/ci/benchmark.json"
            benchmark.parent.mkdir(exist_ok=True, parents=True)
            benchmark.write_text(json.dumps(json.loads(output), indent=2), encoding="utf-8")
    summary = f"Passed {len(COMMANDS)} synthetic CLI runs including the README example."
    print(summary)
    if os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as file:
            print(summary, file=file)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="obdetektiv-examples-") as directory:
        run(Path(directory))
