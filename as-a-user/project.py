"""Applies refactorings to a real project with an installed riktig-py, and runs the project's own tests before and after.

Usage: python project.py PROJECT.json   (such as projects/mypy.json; riktig-py must be on PATH)

The project file has the repository, the commit, the commands `setup` and `test`, which run in a shell in the checkout,
and the requests, whose locations are all in the code of that commit. A refusal fails the run too: each request was
accepted when it was chosen.
"""

import json
import subprocess
import sys
import tempfile
import time
from pathlib import Path

from riktig_server import Server, apply_all


def run(command, directory):
    print(f"$ {command}", flush=True)
    return subprocess.run(command, shell=True, cwd=directory, check=False).returncode


def check_out(project, directory):
    url = f"https://github.com/{project['repository']}"
    for arguments in (
        ["init", "--quiet"],
        ["fetch", "--quiet", "--depth", "1", url, project["commit"]],
        ["checkout", "--quiet", "FETCH_HEAD"],
    ):
        subprocess.run(["git", *arguments], cwd=directory, check=True)


def tell(request, seconds):
    file = request["location"]["file"]
    print(f"applied {request['refactoring']} in {file}: {seconds:.0f} s", flush=True)


def main():
    project = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8"))
    with tempfile.TemporaryDirectory() as directory:
        checkout = Path(directory).resolve()
        check_out(project, checkout)
        if run(project["setup"], checkout) or run(project["test"], checkout):
            sys.exit("STALE: the project's tests fail before any refactoring.")
        started = time.monotonic()
        try:
            apply_all(checkout, project["requests"], Server(), tell)
        except RuntimeError as error:
            sys.exit(f"FAILED: {error}")
        print(
            f"{len(project['requests'])} refactorings took {time.monotonic() - started:.0f} s"
        )
        subprocess.run(["git", "diff", "--stat"], cwd=checkout, check=True)
        if run(project["test"], checkout):
            subprocess.run(["git", "diff"], cwd=checkout, check=True)
            sys.exit("FAILED: the project's tests fail after the refactorings above.")
    print("The project's tests pass before and after.")


if __name__ == "__main__":
    main()
