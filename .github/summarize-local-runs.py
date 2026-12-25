"""Adds up the report.json files of local runs: per refactoring, how many were applied, tested and failed."""

import collections
import json
import pathlib
import sys

TESTS_PASSED = ("Passed", "ToolError")

counts = collections.defaultdict(collections.Counter)
project_counts = collections.defaultdict(collections.Counter)
sites = collections.defaultdict(set)
round_trips = collections.Counter()
tool_commits = set()
problems = []
for path in sorted(pathlib.Path(sys.argv[1]).glob("*/report.json")):
    report = json.loads(path.read_text(encoding="utf-8-sig"))
    outcome = report["outcome"]
    tool_commits.add(report["toolCommit"])
    # The artifact is named <project>-<refactoring>-<seed>.
    project = path.parent.name.split("-")[0]
    round_trips.update(f"{project}: {round_trip['result']}" for round_trip in outcome["roundTrips"])
    verdict, guilty = outcome["verdict"], outcome.get("guilty")
    steps = outcome["steps"]
    # The steps before the first one that breaks the tests passed them; those after it were not tested.
    passed = len(steps) if verdict in TESTS_PASSED else 0
    if verdict == "Broken" and guilty:
        passed = [step["command"] for step in steps].index(guilty["command"])
    for number, step in enumerate(steps):
        refactoring = step["action"]["refactoring"]
        sites[refactoring, project].add(step["site"])
        for counter in (counts[refactoring], project_counts[refactoring, project]):
            counter["applied"] += 1
            counter["tested"] += number < passed or (guilty is not None and number == passed)
            counter["failed"] += guilty is not None and number == passed
    if verdict != "Passed":
        command = guilty["command"] if guilty else ""
        problems.append(f"- {path.parent.name}: {verdict}, {len(steps)} applied. {command}")

print(f"Tool commit: {', '.join(sorted(tool_commits))}\n")
print("| Refactoring | Applied | Distinct sites | Tested | Failed |\n| --- | --- | --- | --- | --- |")
for refactoring, counter in sorted(counts.items()):
    distinct = sum(len(found) for (name, _), found in sites.items() if name == refactoring)
    print(f"| {refactoring} | {counter['applied']} | {distinct} | {counter['tested']} | {counter['failed']} |")
print("\n| Refactoring | Project | Applied | Distinct sites | Tested | Failed |\n| --- | --- | --- | --- | --- | --- |")
for (refactoring, project), counter in sorted(project_counts.items()):
    print(f"| {refactoring} | {project} | {counter['applied']} | {len(sites[refactoring, project])} | {counter['tested']} | {counter['failed']} |")
print()
for result, number in sorted(round_trips.items()):
    print(f"- Round trip, {result}: {number}")
print("\n".join(problems))
