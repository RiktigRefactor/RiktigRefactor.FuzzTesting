"""Adds up the report.json files of local runs: per refactoring, how many were applied, tested and failed."""

import collections
import json
import pathlib
import sys

TESTS_PASSED = ("Passed", "ToolError")

counts = collections.defaultdict(collections.Counter)
problems = []
for path in sorted(pathlib.Path(sys.argv[1]).glob("*/report.json")):
    outcome = json.loads(path.read_text(encoding="utf-8-sig"))["outcome"]
    verdict, guilty = outcome["verdict"], outcome.get("guilty")
    steps = outcome["steps"]
    # The steps before the first one that breaks the tests passed them; those after it were not tested.
    passed = len(steps) if verdict in TESTS_PASSED else 0
    if verdict == "Broken" and guilty:
        passed = [step["command"] for step in steps].index(guilty["command"])
    for number, step in enumerate(steps):
        counter = counts[step["action"]["refactoring"]]
        counter["applied"] += 1
        counter["tested"] += number < passed or (guilty is not None and number == passed)
        counter["failed"] += guilty is not None and number == passed
    if verdict != "Passed":
        command = guilty["command"] if guilty else ""
        problems.append(f"- {path.parent.name}: {verdict}, {len(steps)} applied. {command}")

print("| Refactoring | Applied | Tested | Failed |\n| --- | --- | --- | --- |")
for refactoring, counter in sorted(counts.items()):
    print(f"| {refactoring} | {counter['applied']} | {counter['tested']} | {counter['failed']} |")
print()
print("\n".join(problems))
