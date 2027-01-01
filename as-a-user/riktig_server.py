"""Applies protocol requests with an installed riktig-py, through its MCP server, as an AI agent does."""

import json
import re
import shutil
import subprocess
import sys
import time

PYTHON_VERSION = "{}.{}".format(*sys.version_info[:2])


class Server:
    def __init__(self):
        program = shutil.which("riktig-py")
        if program is None:
            sys.exit("riktig-py is not on PATH.")
        self.process = subprocess.Popen(
            [program, "mcp"], stdin=subprocess.PIPE, stdout=subprocess.PIPE
        )
        self.last_id = 0
        client = {"name": "katas", "version": "0"}
        self.ask(
            "initialize",
            {"protocolVersion": "2025-11-25", "capabilities": {}, "clientInfo": client},
        )
        self.send({"method": "notifications/initialized"})

    def send(self, message):
        self.process.stdin.write(
            json.dumps({"jsonrpc": "2.0", **message}).encode() + b"\n"
        )
        self.process.stdin.flush()

    def ask(self, method, parameters):
        self.last_id += 1
        self.send({"id": self.last_id, "method": method, "params": parameters})
        line = self.process.stdout.readline()
        if not line:
            raise RuntimeError("the server stopped")
        answer = json.loads(line)
        if "result" not in answer:
            raise RuntimeError(f"the server answers {answer}")
        return answer["result"]

    def apply(self, workspace, request):
        options = {**request["options"], "experimental": True, "python": PYTHON_VERSION}
        file = request["location"]["file"]
        if "keep" in options:
            options["keep"] = with_pattern(workspace, options["keep"], file)
        if "additionalOccurrences" in options:
            options["additionalOccurrences"] = [
                with_pattern(workspace, location, file)
                for location in options["additionalOccurrences"]
            ]
        result = self.ask(
            "tools/call",
            {
                "name": request["refactoring"].replace("-", "_"),
                "arguments": {
                    "workspace": str(workspace),
                    "location": with_pattern(workspace, request["location"], file),
                    "options": options,
                    "apply": True,
                },
            },
        )
        if result.get("isError"):
            raise RuntimeError(
                f"{request['refactoring']}: {result['content'][0]['text']}"
            )
        return result["structuredContent"]["edits"]


# Where a protocol line ends. `str.splitlines` also splits at form feeds, U+2028, and others.
LINE_BREAK = re.compile(r"\r\n|\r|\n")


def offset_in(text, position):
    line_starts = [0, *(found.end() for found in LINE_BREAK.finditer(text))]
    return line_starts[position["line"] - 1] + position["column"] - 1


def position_in(text, offset):
    lines = LINE_BREAK.split(text[:offset])
    return {"line": len(lines), "column": len(lines[-1]) + 1}


def with_pattern(workspace, location, file):
    """The tools want a pattern for the code at the location: the whole name at a cursor, or the whole range."""
    if "selectionPattern" in location:
        return location
    text = (workspace / location.get("file", file)).read_bytes().decode()
    start = offset_in(text, location["start"])
    end = offset_in(text, location["end"])
    if start == end:
        end = re.compile(r"\w*").match(text, start).end()
    # A pattern sees every line break as "\n".
    selected = LINE_BREAK.sub("\n", text[start:end])
    return {**location, "selectionPattern": re.escape(selected)}


def moved_by(edits, text_before, text_after, position):
    """Where the position is after the edits."""
    offset = offset_in(text_before, position)
    shift = sum(
        len(edit["newText"])
        - offset_in(text_before, edit["end"])
        + offset_in(text_before, edit["start"])
        for edit in edits
        if offset_in(text_before, edit["end"]) <= offset
    )
    return position_in(text_after, offset + shift)


def apply_all(workspace, requests, server, tell=lambda request, seconds: None):
    """`requests` have locations in the code before the first one, and are applied one after the other."""
    waiting = list(requests)
    while waiting:
        request = waiting.pop(0)
        texts = {
            file: (workspace / file).read_bytes().decode()
            for file in {other["location"]["file"] for other in waiting}
        }
        started = time.monotonic()
        edits = server.apply(workspace, request)
        tell(request, time.monotonic() - started)
        for other in waiting:
            location = other["location"]
            file = location["file"]
            after = (workspace / file).read_bytes().decode()
            edits_of_file = [edit for edit in edits if edit["file"] == file]
            for side in ("start", "end"):
                location[side] = moved_by(
                    edits_of_file, texts[file], after, location[side]
                )
