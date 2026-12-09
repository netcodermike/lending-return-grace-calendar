"""Verify sample output and malformed inputs with an already built project."""
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parent
COMMAND = ["dotnet", str(ROOT / "bin/Release/net8.0/App.dll")]


def run(path, expected_code=0, summary=False):
    arguments = [*COMMAND, str(path)]
    if summary:
        arguments.append("--summary")
    result = subprocess.run(arguments, cwd=ROOT, text=True, encoding="utf-8", capture_output=True, timeout=20)
    assert result.returncode == expected_code, (result.returncode, result.stdout, result.stderr)
    if summary:
        return result.stdout.strip()
    return json.loads(result.stdout) if expected_code == 0 else result.stderr.strip()


def variant(data, expected_code=0):
    with TemporaryDirectory() as directory:
        path = Path(directory) / "input.json"
        path.write_text(json.dumps(data), encoding="utf-8")
        return run(path, expected_code)


sample = json.loads((ROOT / "sample.json").read_text(encoding="utf-8"))
report = run(ROOT / "sample.json")
summary = run(ROOT / "sample.json", summary=True)
assert variant({}, 2), "Expected a clear error for missing input fields"

rows = report["deadlines"]
assert [(row["due"], row["graceEnds"]) for row in rows] == [
    ("2026-12-09", "2026-12-11"), ("2026-12-14", "2026-12-16"), ("2026-12-28", "2026-12-28"),
]
assert [(row["closedDuringLoan"], row["closedDuringGrace"]) for row in rows] == [(3, 0), (2, 1), (3, 0)]
assert "Return by 2026-12-09" in summary
edge = variant({"closedWeekdays": [], "closedDates": [], "checkouts": [
    {"id": "Level", "checkout": "2028-02-28", "loanOpenDays": 1, "graceOpenDays": 1}
]})["deadlines"][0]
assert (edge["due"], edge["graceEnds"]) == ("2028-02-29", "2028-03-01")
assert "closed day" in variant({**sample, "checkouts": [
    {**sample["checkouts"][0], "checkout": "2026-12-07"}
]}, 2)
assert "YYYY-MM-DD" in variant({**sample, "closedDates": ["12/07/2026"]}, 2)
assert "Unknown" in variant({**sample, "closedWeekdays": ["1"]}, 2)
assert "At least one" in variant({**sample, "closedWeekdays": [
    "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"
]}, 2)
assert report["asOf"] == "2026-12-10"
assert [row["status"] for row in rows] == ["in-grace", "on-loan", "upcoming"]
assert "Status as of 2026-12-10" in summary
without_as_of = variant({key: value for key, value in sample.items() if key != "asOf"})
assert "asOf" not in without_as_of and all("status" not in row for row in without_as_of["deadlines"])
boundary = {
    "closedWeekdays": [], "closedDates": [],
    "checkouts": [{"id": "Last day", "checkout": "9999-12-30", "loanOpenDays": 1, "graceOpenDays": 0}],
}
assert variant(boundary)["deadlines"][0]["graceEnds"] == "9999-12-31"
assert "Last day has a deadline beyond 9999-12-31" in variant({
    **boundary, "checkouts": [{**boundary["checkouts"][0], "graceOpenDays": 1}],
}, 2)
dated = variant({
    "asOf": "2026-12-10", "closedWeekdays": [], "closedDates": [],
    "checkouts": [
        {"id": str(day), "checkout": f"2026-12-{day:02d}", "loanOpenDays": 1, "graceOpenDays": grace}
        for day, grace in [(11, 0), (10, 0), (9, 0), (8, 1), (7, 1)]
    ],
})
assert dated["asOf"] == "2026-12-10"
assert [row["status"] for row in dated["deadlines"]] == [
    "upcoming", "on-loan", "due-today", "in-grace", "past-grace",
]
assert "YYYY-MM-DD" in variant({**sample, "asOf": "December 10"}, 2)
print("Sample, edge case and invalid input checks passed.")
