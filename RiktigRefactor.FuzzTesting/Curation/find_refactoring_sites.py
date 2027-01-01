"""Prints, as a JSON array, the places in a workspace where each refactoring might be accepted.

Usage: python find_refactoring_sites.py <workspace> <file listing one relative path per line>

The places are only likely ones: riktig-py decides. Rename and Extract Non-capturing Lambda / IIFE are picked elsewhere.
Every other refactoring of riktig-py needs places here, or a reason in RefactoringsNotFuzzed.cs; a test checks.
A name or comment option that is null is for the caller to fill in with a fresh one.
"""

import ast
import bisect
import io
import json
import re
import sys
import tokenize
import unicodedata
import warnings
from collections import Counter
from functools import cached_property
from pathlib import Path

FUNCTIONS = (ast.FunctionDef, ast.AsyncFunctionDef)
SCOPES = (*FUNCTIONS, ast.ClassDef, ast.Lambda)
LOOPS = (ast.For, ast.AsyncFor, ast.While)
JUMPS = (ast.Return, ast.Raise, ast.Break, ast.Continue)
EXPRESSIONS_WORTH_NAMING = (ast.Attribute, ast.BinOp, ast.Call, ast.Compare, ast.Subscript, ast.UnaryOp)
# The commonest comments that a tool or Python reads; each is a comment of its own. riktig-py knows more.
COMMENT_READ_BY_A_TOOL = re.compile(r"^#!|#\s*(?:noqa|type:|pragma|pylint:|flake8:|ruff:|mypy:|pyright:|fmt:|isort:|nosec)|-\*-", re.IGNORECASE)


class SourceFile:
    def __init__(self, path, text):
        self.path = path
        self.text = text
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

    @cached_property
    def keywords_and_names_of_definitions(self):
        """Where each `def` and `class` keyword is, with the token after it."""
        try:
            tokens = list(tokenize.generate_tokens(io.StringIO(self.text).readline))
        except (SyntaxError, tokenize.TokenError) as error:
            print(f"Skipping the definitions of {self.path}: {error}", file=sys.stderr)
            return []
        return [(keyword.start, name) for keyword, name in zip(tokens, tokens[1:]) if keyword.string in ("def", "class")]

    def name_of_definition(self, definition):
        """The position of the name, which may be on a later line than the keyword, or None where it is not found."""
        start = (definition.lineno, self.start_of(definition)["column"] - 1)
        found = self.keywords_and_names_of_definitions
        index = bisect.bisect_left([keyword_start for keyword_start, _ in found], start)
        if index == len(found):
            return None
        name = found[index][1]
        # ast has the name NFKC-normalized, which the source need not be.
        if unicodedata.normalize("NFKC", name.string) != definition.name:
            return None
        return {"line": name.start[0], "column": name.start[1] + 1}

    def at_cursor(self, refactoring, position, options=None):
        return self.site(refactoring, position, position, options)

    def over(self, refactoring, node, options):
        return self.site(refactoring, self.start_of(node), self.end_of(node), options)

    def name_of_alias(self, alias):
        return self.position(alias.lineno, alias.col_offset)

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
    """Inline Variable and Remove Dead Assignment, for variables of the function that are bound once."""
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


def split_variable_sites(source, function):
    """Assignments outside loops to variables of the function that are bound more than once, counting a parameter as bound."""
    parameters = [parameter.arg for parameter in parameters_of(function)]
    stores = [node.id for node in ast.walk(function) if isinstance(node, ast.Name) and isinstance(node.ctx, ast.Store)]
    times_bound = Counter([*parameters, *stores])
    in_loops = {
        id(inner)
        for loop in ast.walk(function)
        if isinstance(loop, LOOPS)
        for statement in loop.body
        for inner in ast.walk(statement)
    }
    for statement in statements_outside_nested_scopes(function):
        target = single_name_target(statement)
        if target is not None and times_bound[target.id] > 1 and id(statement) not in in_loops:
            yield source.at_cursor("split-variable", source.start_of(target), {"newName": None})


def is_made_of_literals(condition):
    parts = (ast.Constant, ast.BoolOp, ast.UnaryOp, ast.Compare, ast.boolop, ast.unaryop, ast.cmpop)
    return all(isinstance(node, parts) for node in ast.walk(condition))


def simplify_constant_condition_sites(source, tree):
    """Each if and elif whose condition is made of literals."""
    for node in ast.walk(tree):
        if isinstance(node, ast.If) and is_made_of_literals(node.test):
            yield source.at_cursor("simplify-constant-condition", source.start_of(node))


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
        yield from split_variable_sites(source, function)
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
                            yield source.over("extract-constant", node, {"newName": None})


def module_name_of(path):
    """The dotted module name that riktig-py gives the file, or None; like riktigrefactor.workspace.module_name_for_path."""
    parts = path.split("/")
    if len(parts) > 1 and parts[0] == "src":
        parts = parts[1:]
    stem = parts[-1].removesuffix(".py")
    module_parts = parts[:-1] if stem == "__init__" else [*parts[:-1], stem]
    if not module_parts or not all(part.isidentifier() for part in module_parts):
        return None
    return ".".join(module_parts)


def statements_outside_nested_scopes(node):
    """The statements inside the node, without entering nested functions, classes, or lambdas."""
    for child in ast.iter_child_nodes(node):
        if isinstance(child, SCOPES):
            continue
        if isinstance(child, ast.stmt):
            yield child
        yield from statements_outside_nested_scopes(child)


def yields(statement):
    return isinstance(statement, (ast.Yield, ast.YieldFrom)) or any(
        isinstance(node, (ast.Yield, ast.YieldFrom)) for node in walk_outside_nested_scopes(statement)
    )


def walk_outside_nested_scopes(node):
    for child in ast.iter_child_nodes(node):
        if isinstance(child, SCOPES):
            continue
        yield child
        yield from walk_outside_nested_scopes(child)


def extract_generator_sites(source):
    """Single statements that yield, in functions defined with def."""
    for function in ast.walk(source.tree):
        if isinstance(function, ast.FunctionDef):
            for statement in statements_outside_nested_scopes(function):
                if yields(statement):
                    yield source.over("extract-generator", statement, {})


def statement_blocks(tree):
    """Each node that holds a list of statements, with that list."""
    for node in ast.walk(tree):
        for _, value in ast.iter_fields(node):
            if isinstance(value, list) and value and isinstance(value[0], ast.stmt):
                yield node, value


def last_statements_inside_with_blocks(statement):
    """The last statement of a `with` body, and of any `with` that is last in it."""
    while isinstance(statement, (ast.With, ast.AsyncWith)):
        statement = statement.body[-1]
        yield statement


def introduce_guard_clause_sites(source):
    """Each if that one of the forms might apply to."""
    for node, block in statement_blocks(source.tree):
        ends_function_or_iteration = isinstance(node, (*FUNCTIONS, ast.For, ast.AsyncFor, ast.While)) and block is node.body
        for index, statement in enumerate(block):
            if not isinstance(statement, ast.If):
                continue
            is_last_without_else = index == len(block) - 1 and not statement.orelse and ends_function_or_iteration
            is_followed_by_jump = not statement.orelse and index + 1 < len(block) and isinstance(block[index + 1], JUMPS)
            branch_ends_with_jump = statement.orelse and (
                isinstance(statement.body[-1], JUMPS) or isinstance(statement.orelse[-1], JUMPS)
            )
            if is_last_without_else or is_followed_by_jump or branch_ends_with_jump:
                yield source.at_cursor("introduce-guard-clause", source.start_of(statement))
        if ends_function_or_iteration:
            for statement in last_statements_inside_with_blocks(block[-1]):
                if isinstance(statement, ast.If) and not statement.orelse:
                    yield source.at_cursor("introduce-guard-clause", source.start_of(statement))


def is_elif(source, statement):
    if not isinstance(statement, ast.If):
        return False
    line = source.lines[statement.lineno - 1].encode("utf-8")
    return line.startswith(b"elif", statement.col_offset)


def is_nested_if_without_else(statement):
    inner = statement.body[0]
    return len(statement.body) == 1 and isinstance(inner, ast.If) and not statement.orelse and not inner.orelse


def nested_condition_sites(source):
    """Split And-Condition and Join Nested Ifs: each if and elif without else that has such a condition or body."""
    for node in ast.walk(source.tree):
        if not isinstance(node, ast.If) or node.orelse:
            continue
        if isinstance(node.test, ast.BoolOp) and isinstance(node.test.op, ast.And):
            yield source.at_cursor("split-and-condition", source.start_of(node))
        if is_nested_if_without_else(node):
            yield source.at_cursor("join-nested-ifs", source.start_of(node))


def branches_with_else(source, statement):
    """The blocks of an if statement and its elif and else clauses, or an empty list when it has no else."""
    branches = [statement.body]
    while statement.orelse:
        if not is_elif(source, statement.orelse[0]):
            return [*branches, statement.orelse]
        statement = statement.orelse[0]
        branches.append(statement.body)
    return []


def branch_end_sites(source):
    """Consolidate Duplicate Conditional Fragments and Move Statement into Branches, for each if statement with an else."""
    for _, block in statement_blocks(source.tree):
        for index, statement in enumerate(block):
            if not isinstance(statement, ast.If) or is_elif(source, statement):
                continue
            branches = branches_with_else(source, statement)
            if len({ast.dump(branch[-1]) for branch in branches}) == 1:
                yield source.at_cursor("consolidate-duplicate-conditional-fragments", source.start_of(statement))
            if branches and index + 1 < len(block):
                yield source.at_cursor("move-statement-into-branches", source.start_of(block[index + 1]))


def compares_with_a_literal(statement):
    test = statement.test
    if not isinstance(test, ast.Compare) or not isinstance(test.ops[0], ast.Eq):
        return False
    return any(isinstance(operand, ast.Constant) for operand in [test.left, *test.comparators])


def chain_exclusive_ifs_sites(source):
    """Each if statement right before another one, when both compare with a literal.

    Few variables hold only literals, so the option assumes that the others have no unusual __eq__, which is rare.
    """
    for _, block in statement_blocks(source.tree):
        for first, second in zip(block, block[1:]):
            are_ifs = isinstance(first, ast.If) and isinstance(second, ast.If)
            if are_ifs and compares_with_a_literal(first) and compares_with_a_literal(second):
                yield source.at_cursor("chain-exclusive-ifs", source.start_of(first), {"allowCustomEquality": True})


def remove_unused_import_sites(source):
    """Names imported anywhere in the file, such as in a function or in `if TYPE_CHECKING:`, that nothing in the file reads."""
    names_read = {node.id for node in ast.walk(source.tree) if isinstance(node, ast.Name)}
    strings = {node.value for node in ast.walk(source.tree) if isinstance(node, ast.Constant) and isinstance(node.value, str)}
    for statement in ast.walk(source.tree):
        if isinstance(statement, ast.ImportFrom) and statement.module == "__future__":
            continue
        if not isinstance(statement, (ast.Import, ast.ImportFrom)):
            continue
        for alias in statement.names:
            bound = alias.asname or alias.name.split(".")[0]
            if alias.name != "*" and bound not in names_read and bound not in strings:
                yield source.at_cursor("remove-unused-import", source.name_of_alias(alias))


def module_functions(source):
    return [node for node in source.tree.body if isinstance(node, ast.FunctionDef)]


def without_name(function):
    return ast.dump(ast.FunctionDef(**{**{field: getattr(function, field) for field in function._fields}, "name": ""}))


def replace_duplicate_function_sites(source):
    """Module-level functions equal to an earlier one but for their names."""
    first_with_body = {}
    for function in module_functions(source):
        key = without_name(function)
        kept = first_with_body.setdefault(key, function)
        if kept is not function:
            options = {"keepName": kept.name}
            yield source.at_cursor("replace-duplicate-function", source.name_of_definition(function), options)


def extract_object_from_arguments_sites(source):
    """Two neighboring parameters of a module-level function, grouped into a new type."""
    for function in module_functions(source):
        parameters = [parameter.arg for parameter in function.args.args]
        for first, second in zip(parameters, parameters[1:]):
            options = {"parameters": [first, second], "typeName": None}
            yield source.at_cursor("extract-object-from-arguments", source.name_of_definition(function), options)


def swaps_of_neighbors(names):
    for index in range(len(names) - 1):
        yield [*names[:index], names[index + 1], names[index], *names[index + 2 :]]


def valid_parameter_orders(arguments):
    """The orders that swap two neighbors, without moving one across `/`, `*`, or a parameter with a default value."""
    positional = [*arguments.posonlyargs, *arguments.args]
    first_with_default = len(positional) - len(arguments.defaults)
    borders = sorted({0, len(arguments.posonlyargs), first_with_default, len(positional)})
    groups = [[parameter.arg for parameter in positional[start:end]] for start, end in zip(borders, borders[1:])]
    groups.append([arguments.vararg.arg] if arguments.vararg else [])
    groups.append([parameter.arg for parameter in arguments.kwonlyargs])
    groups.append([arguments.kwarg.arg] if arguments.kwarg else [])
    for index, group in enumerate(groups):
        for swapped in swaps_of_neighbors(group):
            yield [name for part in [*groups[:index], swapped, *groups[index + 1 :]] for name in part]


def reorder_parameters_sites(source):
    """Module-level functions without a decorator."""
    for function in source.tree.body:
        if isinstance(function, FUNCTIONS) and not function.decorator_list:
            for names in valid_parameter_orders(function.args):
                yield source.at_cursor("reorder-parameters", source.name_of_definition(function), {"parameters": names})


def modules_imported_by(source):
    for statement in source.tree.body:
        if isinstance(statement, ast.Import):
            yield from (alias.name for alias in statement.names)
        elif isinstance(statement, ast.ImportFrom) and statement.level == 0 and statement.module:
            yield statement.module
            yield from (f"{statement.module}.{alias.name}" for alias in statement.names)


def move_to_module_sites(source, workspace_modules):
    """Module-level functions, to each other workspace module that the file imports directly in its module."""
    own_name = module_name_of(source.path)
    targets = sorted({name for name in modules_imported_by(source) if name in workspace_modules and name != own_name})
    for function in module_functions(source):
        for target in targets:
            yield source.at_cursor("move-to-module", source.name_of_definition(function), {"target": target})


def change_type_annotation_sites(source):
    """Everything with a type. A quoted builtin is a type that the tool always knows, and that Python never evaluates."""
    for node in ast.walk(source.tree):
        if isinstance(node, FUNCTIONS) and node.returns is not None:
            position = source.name_of_definition(node)
        elif isinstance(node, ast.arg) and node.annotation is not None:
            position = source.start_of(node)
        elif isinstance(node, ast.AnnAssign) and isinstance(node.target, ast.Name):
            position = source.start_of(node.target)
        else:
            continue
        yield source.at_cursor("change-type-annotation", position, {"type": '"object"'})


def top_level_classes(source):
    return [node for node in source.tree.body if isinstance(node, ast.ClassDef)]


def make_method_static_sites(source):
    """Methods with a receiver and no decorator, in module-level classes."""
    for class_node in top_level_classes(source):
        for member in class_node.body:
            if isinstance(member, FUNCTIONS) and not member.decorator_list and member.args.args:
                yield source.at_cursor("make-method-static", source.name_of_definition(member))


def is_plain_staticmethod(member):
    return (
        isinstance(member, FUNCTIONS)
        and len(member.decorator_list) == 1
        and isinstance(member.decorator_list[0], ast.Name)
        and member.decorator_list[0].id == "staticmethod"
    )


def may_override(class_node, method):
    """Whether a base class, which is `object` when none is written, may have the method."""
    if method.name in ("__init__", "__new__"):
        return False
    return bool(class_node.bases) or (method.name.startswith("__") and method.name.endswith("__"))


def has_override_marker(method):
    names = [getattr(decorator, "attr", getattr(decorator, "id", None)) for decorator in method.decorator_list]
    return "override" in names


def add_override_marker_sites(source):
    """Methods without the marker that may override one of a base class, and each class that has such a method."""
    for class_node in ast.walk(source.tree):
        if not isinstance(class_node, ast.ClassDef):
            continue
        methods = [
            member
            for member in class_node.body
            if isinstance(member, FUNCTIONS) and may_override(class_node, member) and not has_override_marker(member)
        ]
        for method in methods:
            yield source.at_cursor("add-override-marker", source.name_of_definition(method))
        if methods:
            yield source.at_cursor("add-override-marker", source.name_of_definition(class_node))


def move_static_member_sites(source, classes_of_other_modules):
    """
    Static methods and literal class attributes, to each module-level class of the file defined before their class,
    and to each module-level class of another module, where the move may need to change imports.
    """
    classes = top_level_classes(source)
    for index, source_class in enumerate(classes):
        for member in source_class.body:
            if is_plain_staticmethod(member):
                position = source.name_of_definition(member)
            elif single_name_target(member) is not None and isinstance(member.value, ast.Constant):
                position = source.start_of(member.targets[0])
            else:
                continue
            for target_class in classes[:index]:
                yield source.at_cursor("move-static-member", position, {"target": target_class.name})
            for qualified_name in classes_of_other_modules:
                yield source.at_cursor("move-static-member", position, {"target": qualified_name, "allowImportChanges": True})


def comment_sites(source):
    """Change Comment and Remove Comment: each whole comment.

    That is a comment after code, or all those on consecutive lines that start in the same column, where only the first may have code before it.
    """
    try:
        tokens = list(tokenize.generate_tokens(io.StringIO(source.text).readline))
    except (SyntaxError, tokenize.TokenError) as error:
        print(f"Skipping the comments of {source.path}: {error}", file=sys.stderr)
        return
    comments = []
    last_key = None
    for token in tokens:
        if token.type != tokenize.COMMENT:
            continue
        line, column = token.start
        text = token.string.rstrip()
        start = {"line": line, "column": column + 1}
        end = {"line": line, "column": column + len(text) + 1}
        if COMMENT_READ_BY_A_TOOL.search(text):
            comments.append([start, end])
            last_key = None
            continue
        kind = (column, text.startswith("#:"))
        if last_key == (line - 1, kind) and not token.line[:column].strip():
            comments[-1][1] = end
        else:
            comments.append([start, end])
        last_key = (line, kind)
    for start, end in comments:
        yield source.site("change-comment", start, end, {"newText": None})
        yield source.site("remove-comment", start, end, None)


def add_type_annotation_sites(source):
    """Everything without a type, with the quoted builtin that change_type_annotation_sites also uses."""
    options = {"type": '"object"'}
    for node in ast.walk(source.tree):
        if isinstance(node, FUNCTIONS):
            if node.returns is None:
                yield source.at_cursor("add-type-annotation", source.name_of_definition(node), options)
            for parameter in parameters_of(node):
                if parameter.annotation is None and parameter.arg not in ("self", "cls"):
                    yield source.at_cursor("add-type-annotation", source.start_of(parameter), options)
        elif isinstance(node, ast.stmt) and single_name_target(node) is not None:
            yield source.at_cursor("add-type-annotation", source.start_of(node.targets[0]), options)


def else_if_sites(source):
    """Collapse Else-If, at each if that is alone in an else clause, and Expand Else-If, at each elif."""
    for node in ast.walk(source.tree):
        if not isinstance(node, ast.If) or len(node.orelse) != 1 or not isinstance(node.orelse[0], ast.If):
            continue
        inner = node.orelse[0]
        refactoring = "expand-else-if" if is_elif(source, inner) else "collapse-else-if"
        yield source.at_cursor(refactoring, source.start_of(inner))


def empty_conditional_sites(source):
    """
    Introduce Empty Conditional, before each statement of a function, on each of its parameters,
    and Remove Empty Conditional, at each if and elif whose body is only `pass`.
    """
    for node in ast.walk(source.tree):
        if isinstance(node, ast.If) and all(isinstance(statement, ast.Pass) for statement in node.body):
            yield source.at_cursor("remove-empty-conditional", source.start_of(node))
        if isinstance(node, FUNCTIONS):
            names = [parameter.arg for parameter in parameters_of(node) if parameter.arg not in ("self", "cls")]
            for statement in statements_outside_nested_scopes(node):
                for name in names:
                    options = {"condition": f"{name} is None"}
                    yield source.at_cursor("introduce-empty-conditional", source.start_of(statement), options)


def introduce_parameter_sites(source):
    """Literals in module-level functions."""
    for function in module_functions(source):
        for statement in function.body:
            for node in walk_outside_format_strings(statement):
                if isinstance(node, ast.Constant) and not isinstance(statement, ast.Expr):
                    yield source.over("introduce-parameter", node, {"newName": None})


def remove_unused_returned_value_sites(source):
    """Each value of each returned tuple."""
    for node in ast.walk(source.tree):
        if isinstance(node, ast.Return) and isinstance(node.value, ast.Tuple):
            for value in node.value.elts:
                yield source.at_cursor("remove-unused-returned-value", source.start_of(value))


def conditions_in(condition):
    """The condition, and the operands of its `and`, `or`, and `not`."""
    yield condition
    if isinstance(condition, ast.BoolOp):
        for value in condition.values:
            yield from conditions_in(value)
    elif isinstance(condition, ast.UnaryOp) and isinstance(condition.op, ast.Not):
        yield from conditions_in(condition.operand)


def replace_condition_with_known_value_sites(source):
    """Each condition inside an if statement that uses a name of that statement's condition."""
    for outer in ast.walk(source.tree):
        if not isinstance(outer, ast.If):
            continue
        decided = {node.id for node in ast.walk(outer.test) if isinstance(node, ast.Name)}
        for statement in [*outer.body, *outer.orelse]:
            for inner in ast.walk(statement):
                if not isinstance(inner, ast.If):
                    continue
                for condition in conditions_in(inner.test):
                    if any(isinstance(node, ast.Name) and node.id in decided for node in ast.walk(condition)):
                        yield source.over("replace-condition-with-known-value", condition, {})


def read_sources(workspace, paths):
    for path in paths:
        try:
            yield SourceFile(path, (workspace / path).read_text(encoding="utf-8-sig"))
        except (SyntaxError, UnicodeDecodeError, ValueError) as error:
            print(f"Skipping {path}: {error}", file=sys.stderr)


def find_sites(sources):
    module_function_names = set()
    workspace_modules = {module_name_of(source.path) for source in sources} - {None}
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
        classes_of_other_modules = [
            f"{module_name_of(other.path)}.{node.name}"
            for other in sources
            if other.path != source.path and module_name_of(other.path)
            for node in top_level_classes(other)
        ]
        yield from return_from_each_branch_sites(source, source.tree)
        yield from unroll_loop_sites(source, source.tree)
        yield from simplify_constant_condition_sites(source, source.tree)
        yield from function_sites(source, names_called_with_literals, names_called_with_self)
        yield from inline_function_sites(source, module_function_names)
        yield from extraction_sites(source)
        yield from extract_generator_sites(source)
        yield from introduce_guard_clause_sites(source)
        yield from nested_condition_sites(source)
        yield from branch_end_sites(source)
        yield from chain_exclusive_ifs_sites(source)
        yield from remove_unused_import_sites(source)
        yield from replace_duplicate_function_sites(source)
        yield from extract_object_from_arguments_sites(source)
        yield from reorder_parameters_sites(source)
        yield from change_type_annotation_sites(source)
        yield from move_to_module_sites(source, workspace_modules)
        yield from make_method_static_sites(source)
        yield from add_override_marker_sites(source)
        yield from move_static_member_sites(source, classes_of_other_modules)
        yield from comment_sites(source)
        yield from add_type_annotation_sites(source)
        yield from else_if_sites(source)
        yield from empty_conditional_sites(source)
        yield from introduce_parameter_sites(source)
        yield from remove_unused_returned_value_sites(source)
        yield from replace_condition_with_known_value_sites(source)


def main():
    warnings.simplefilter("ignore", SyntaxWarning)
    workspace, path_list = Path(sys.argv[1]), Path(sys.argv[2])
    sources = list(read_sources(workspace, path_list.read_text(encoding="utf-8").splitlines()))
    places_found = (site for site in find_sites(sources) if site["location"]["start"])
    unique = {json.dumps(site, sort_keys=True): site for site in places_found}
    json.dump(list(unique.values()), sys.stdout)


if __name__ == "__main__":
    main()
