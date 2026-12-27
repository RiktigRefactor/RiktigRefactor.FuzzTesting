"""Follows the katas of RiktigRefactor.Python with an installed riktig-py.

The tests of that repo call the functions of its source. This runs the program that a user gets: every step must give
the code that the kata expects, and the program must still pass.

Usage: python katas.py KATAS_DIRECTORY   (such as RiktigRefactor.Python/tests/katas; riktig-py must be on PATH)
"""

import json
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

from riktig_server import Server, apply_all


def check_program(workspace):
    done = subprocess.run(
        [sys.executable, "-s", "-B", "main.py"],
        cwd=workspace,
        capture_output=True,
        text=True,
        check=False,
    )
    if done.returncode != 0:
        raise RuntimeError(f"the program fails:\n{done.stderr}")


def follow(kata, server):
    with tempfile.TemporaryDirectory() as directory:
        workspace = Path(directory).resolve() / "program"
        shutil.copytree(kata / "input", workspace)
        check_program(workspace)
        for step in sorted((kata / "steps").iterdir()):
            requests = [
                json.loads(line)
                for line in (step / "actions.jsonl").read_text().splitlines()
            ]
            try:
                apply_all(workspace, requests, server)
                for expected in (step / "expected").rglob("*.py"):
                    file = expected.relative_to(step / "expected")
                    if (workspace / file).read_bytes() != expected.read_bytes():
                        raise RuntimeError(f"{file} is not as expected")
                check_program(workspace)
            except RuntimeError as error:
                raise RuntimeError(f"{kata.name}, {step.name}: {error}") from error


def main():
    server = Server()
    problems = []
    katas = sorted(path for path in Path(sys.argv[1]).iterdir() if path.is_dir())
    for kata in katas:
        try:
            follow(kata, server)
            print(f"passed: {kata.name}")
        except RuntimeError as error:
            problems.append(error)
            print(f"FAILED: {error}")
    if problems or not katas:
        sys.exit(f"{len(problems)} of {len(katas)} katas failed.")


if __name__ == "__main__":
    main()
