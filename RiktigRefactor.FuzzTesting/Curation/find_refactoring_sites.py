"""Prints, as a JSON array, the places in a workspace where each refactoring might be accepted.

Usage: python find_refactoring_sites.py <workspace> <file listing one relative path per line>

The places are only likely ones: riktig-py decides. Rename and Extract IIFE are picked elsewhere.
A name option that is null is for the caller to fill in with a fresh name.
"""

import ast
import json
import re
import sys
import warnings
from pathlib import Path

FUNCTIONS = (ast.FunctionDef, ast.AsyncFunctionDef)
EXPRESSIONS_WORTH_NAMING = (ast.Attribute, ast.BinOp, ast.Call, ast.Compare, ast.Subscript, ast.UnaryOp)


class SourceFile:
    def __init__(self, path, text):
        self.path = path
        self.lines = re.split(r"\r\n|\r|\n", text)
        self.tree = ast.parse(text)

    def position(self, line, byte_column):
        """A protocol position, whose column counts characters, from an ast position, whose column counts bytes."""
        before = self.lines[line - 1].encode("utf-8")[:byte_column]
        return {"line": line, "column": len(before.decode("utf-8")) + 1}

    def start_of(self, node):
        return self.position(node.lineno, node.col_offset)

    def end_of(self, node):
        return self.position(node.end_lineno, node.end_col_offset)

    def name_of_definition(self, function):
        line = self.lines[function.lineno - 1].encode("utf-8")
        return self.position(function.lineno, line.index(function.name.encode("utf-8"), function.col_offset))

    def at_cursor(self, refactoring, position, options=None):
        return self.site(refactoring, position, position, options)

    def over(self, refactoring, node, options):
        return self.site(refactoring, self.start_of(node), self.end_of(node), options)

    def site(self, refactoring, start, end, options):
        location = {"file": self.path, "start": start, "end": end}
        return {"refactoring": refactoring, "location": location, "options": options or {}}


def parameters_of(function):
    arguments = function.args
    return arguments.posonlyargs + arguments.args + arguments.kwonlyargs


def called_name(call):
    if isinstance(call.func, ast.Name):
        return call.func.id
    if isinstance(call.func, ast.Attribute):
        return call.func.attr
    return None


def passes_a_literal(call):
    return any(isinstance(value, ast.Constant) for value in [*call.args, *(keyword.value for keyword in call.keywords)])


def passes_self_first(call):
    return bool(call.args) and isinstance(call.args[0], ast.Name) and call.args[0].id == "self"


def single_name_target(statement):
    if isinstance(statement, ast.Assign) and len(statement.targets) == 1 and isinstance(statement.targets[0], ast.Name):
        return statement.targets[0]
    return None


def variable_sites(source, function):
    """Inline Variable and Remove dead assignment, for variables of the function that are bound once."""
    names = [node for node in ast.walk(function) if isinstance(node, ast.Name)]
    for statement in ast.walk(function):
        target = single_name_target(statement)
        if target is None:
            continue
        stores = sum(name.id == target.id and not isinstance(name.ctx, ast.Load) for name in names)
        if stores != 1:
            continue
        is_read = any(name.id == target.id and isinstance(name.ctx, ast.Load) for name in names)
        refactoring = "inline-variable" if is_read else "remove-dead-assignment"
        yield source.at_cursor(refactoring, source.start_of(target))


def return_from_each_branch_sites(source, tree):
    for node in ast.walk(tree):
        for _, block in ast.iter_fields(node):
            if not isinstance(block, list):
                continue
            for first, second in zip(block, block[1:]):
                if isinstance(first, ast.If) and first.orelse and isinstance(second, ast.Return) and isinstance(second.value, ast.Name):
                    yield source.at_cursor("return-from-each-branch", source.start_of(second.value))


def unroll_loop_sites(source, tree):
    for node in ast.walk(tree):
        if not isinstance(node, ast.For) or not isinstance(node.target, ast.Name):
            continue
        is_range = isinstance(node.iter, ast.Call) and called_name(node.iter) == "range"
        if is_range or isinstance(node.iter, (ast.Tuple, ast.List)):
            yield source.at_cursor("unroll-loop", source.start_of(node))


def function_sites(source, names_called_with_literals, names_called_with_self):
    top_level = [node for node in source.tree.body if isinstance(node, ast.FunctionDef)]
    for function in top_level:
        parameters = function.args.posonlyargs + function.args.args
        if parameters and function.name in names_called_with_self:
            options = {"receiver": parameters[0].arg}
            yield source.at_cursor("convert-to-instance-method", source.name_of_definition(function), options)
    for function in ast.walk(source.tree):
        if not isinstance(function, FUNCTIONS):
            continue
        yield from variable_sites(source, function)
        for node in ast.walk(function):
            if node is not function and isinstance(node, FUNCTIONS):
                yield source.at_cursor("move-to-module-level", source.name_of_definition(node))
        if function.name in names_called_with_literals:
            for parameter in parameters_of(function):
                if parameter.annotation is None and parameter.arg not in ("self", "cls"):
                    yield source.at_cursor("replace-parameter-with-value", source.start_of(parameter))


def inline_function_sites(source, module_function_names):
    for node in ast.walk(source.tree):
        if isinstance(node, ast.Call) and isinstance(node.func, ast.Name) and node.func.id in module_function_names:
            yield source.at_cursor("inline-function", source.start_of(node.func))


def evaluated_expressions(statement):
    """The expressions of a statement that Extract Variable can take from."""
    if isinstance(statement, (ast.Expr, ast.Assign, ast.AugAssign, ast.Return)):
        return [statement.value]
    if isinstance(statement, ast.If):
        return [statement.test]
    if isinstance(statement, ast.For):
        return [statement.iter]
    return []


def walk_outside_format_strings(node):
    if isinstance(node, ast.JoinedStr) or type(node).__name__ == "TemplateStr":
        return
    yield node
    for child in ast.iter_child_nodes(node):
        yield from walk_outside_format_strings(child)


def extraction_sites(source):
    """Extract Variable and Extract Constant, inside functions."""
    for function in ast.walk(source.tree):
        if not isinstance(function, FUNCTIONS):
            continue
        for statement in function.body:
            for inner in ast.walk(statement):
                for expression in filter(None, evaluated_expressions(inner)):
                    for node in walk_outside_format_strings(expression):
                        if isinstance(node, EXPRESSIONS_WORTH_NAMING):
                            yield source.over("extract-variable", node, {"newName": None})
                        elif isinstance(node, ast.Constant) and not (isinstance(inner, ast.Expr) and node is expression):
                            yield source.over("extract-constant", node, {"name": None})


def read_sources(workspace, paths):
    for path in paths:
        try:
            yield SourceFile(path, (workspace / path).read_text(encoding="utf-8-sig"))
        except (SyntaxError, UnicodeDecodeError, ValueError) as error:
            print(f"Skipping {path}: {error}", file=sys.stderr)


def find_sites(sources):
    module_function_names = set()
    names_called_with_literals = set()
    names_called_with_self = set()
    for source in sources:
        module_function_names.update(node.name for node in source.tree.body if isinstance(node, ast.FunctionDef))
        for node in ast.walk(source.tree):
            if isinstance(node, ast.Call):
                if passes_a_literal(node):
                    names_called_with_literals.add(called_name(node))
                if passes_self_first(node):
                    names_called_with_self.add(called_name(node))
    for source in sources:
        yield from return_from_each_branch_sites(source, source.tree)
        yield from unroll_loop_sites(source, source.tree)
        yield from function_sites(source, names_called_with_literals, names_called_with_self)
        yield from inline_function_sites(source, module_function_names)
        yield from extraction_sites(source)


def main():
    warnings.simplefilter("ignore", SyntaxWarning)
    workspace, path_list = Path(sys.argv[1]), Path(sys.argv[2])
    sources = list(read_sources(workspace, path_list.read_text(encoding="utf-8").splitlines()))
    unique = {json.dumps(site, sort_keys=True): site for site in find_sites(sources)}
    json.dump(list(unique.values()), sys.stdout)


if __name__ == "__main__":
    main()
