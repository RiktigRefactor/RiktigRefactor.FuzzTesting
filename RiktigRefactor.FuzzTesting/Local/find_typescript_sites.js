// Lists the places in a TypeScript workspace where riktig-ts might accept a refactoring.
// Usage: node find_typescript_sites.js ROOT PATH_LIST TSCONFIG TOOL
// TypeScript is loaded from where TOOL, a file of riktig-ts, would load it from.
"use strict";

const fs = require("fs");
const path = require("path");

const [root, pathList, tsconfig, tool] = process.argv.slice(2);
const ts = require(require.resolve("typescript", { paths: [path.dirname(fs.realpathSync(tool))] }));

const MAX_STATEMENTS_PER_EXTRACTION = 3;

const names = new Set();
const sites = [];

function workspaceFiles() {
    const config = ts.readConfigFile(tsconfig, ts.sys.readFile);
    const parsed = ts.parseJsonConfigFileContent(config.config, ts.sys, path.dirname(path.resolve(tsconfig)));
    const included = new Set(parsed.fileNames.map((name) => path.resolve(name)));
    return fs
        .readFileSync(pathList, "utf8")
        .split(/\r?\n/)
        .filter((name) => name && !/\.d\.[^/]*ts$/.test(name) && !name.split("/").includes("node_modules"))
        .filter((name) => included.has(path.resolve(root, name)))
        .map((name) => {
            const text = fs.readFileSync(path.join(root, name), "utf8").replace(/^\uFEFF/, "");
            return { name, source: ts.createSourceFile(name, text, ts.ScriptTarget.Latest, true) };
        });
}

/** A protocol position: 1-based, with a column that counts Unicode scalar values. */
function position(source, offset) {
    const { line, character } = source.getLineAndCharacterOfPosition(offset);
    const lineStart = source.getLineStarts()[line];
    return { line: line + 1, column: [...source.text.slice(lineStart, lineStart + character)].length + 1 };
}

function styleOf(name) {
    const bare = name.replace(/^[_$#]+/, "");
    if (/^[A-Z0-9_]*[A-Z][A-Z0-9_]*$/.test(bare)) return "upper";
    return /^[A-Z]/.test(bare) ? "pascal" : "camel";
}

const files = workspaceFiles();
const classes = [];
for (const file of files) {
    const visit = (node) => {
        if (ts.isClassDeclaration(node) && node.name) classes.push(`${file.name}#${node.name.text}`);
        if (ts.isIdentifier(node)) names.add(node.text);
        ts.forEachChild(node, visit);
    };
    visit(file.source);
}

/** Functions by their parameters and body, to find duplicates. */
const functionsByCode = new Map();

for (const file of files) {
    const { source } = file;

    const site = (refactoring, start, more = {}) =>
        sites.push({ refactoring, file: file.name, start: position(source, start), ...more });
    const at = (refactoring, node, more) => site(refactoring, node.getStart(source), more);
    const over = (refactoring, node, more) =>
        site(refactoring, node.getStart(source), { ends: [position(source, node.getEnd())], ...more });

    const addStatementRuns = (statements) => {
        for (let first = 0; first < statements.length; first++) {
            const ends = statements
                .slice(first, first + MAX_STATEMENTS_PER_EXTRACTION)
                .map((statement) => position(source, statement.getEnd()));
            const start = statements[first].getStart(source);
            site("extract-method", start, { ends, freshNames: { newName: "camel" } });
            site("extract-iife", start, { ends });
        }
    };

    const addFunction = (node, name) => {
        const parameters = node.parameters.filter((p) => ts.isIdentifier(p.name)).map((p) => p.name.text);
        const isMethod = ts.isMethodDeclaration(node) && ts.isClassLike(node.parent);
        const isStatic = isMethod && (ts.getCombinedModifierFlags(node) & ts.ModifierFlags.Static) !== 0;
        if (isMethod && !isStatic) at("make-method-static", name);
        if (!isMethod || isStatic) {
            for (const receiver of parameters) at("convert-to-instance-method", name, { options: { receiver } });
        }
        if (ts.isFunctionDeclaration(node)) {
            if (ts.isSourceFile(node.parent)) {
                const others = files.filter((other) => other !== file).map((other) => other.name);
                if (others.length > 0) at("move-to-module", name, { choices: { target: others } });
            } else {
                at("move-to-module-level", name);
            }
        }
        if (parameters.length >= 2) {
            at("extract-object-from-arguments", name, {
                options: { parameters: parameters.slice(0, 2) },
                freshNames: { typeName: "pascal" },
            });
        }
        if (node.body) {
            const code = node.parameters.map((p) => p.getText(source)).join(",") + node.body.getText(source);
            const kept = functionsByCode.get(code);
            if (kept) {
                at("replace-duplicate-method", name, { options: { keepAt: kept.at, keepFile: kept.file } });
            } else {
                const kept = position(source, name.getStart(source));
                functionsByCode.set(code, { at: `${kept.line}:${kept.column}`, file: file.name });
            }
        }
    };

    const visit = (node) => {
        const name = node.name;
        const declares =
            name &&
            ts.isIdentifier(name) &&
            (ts.isFunctionDeclaration(node) ||
                ts.isClassDeclaration(node) ||
                ts.isInterfaceDeclaration(node) ||
                ts.isTypeAliasDeclaration(node) ||
                ts.isEnumDeclaration(node) ||
                ts.isEnumMember(node) ||
                ts.isMethodDeclaration(node) ||
                ts.isPropertyDeclaration(node) ||
                ts.isPropertySignature(node) ||
                ts.isGetAccessorDeclaration(node) ||
                ts.isSetAccessorDeclaration(node) ||
                ts.isVariableDeclaration(node) ||
                ts.isParameter(node) ||
                ts.isTypeParameterDeclaration(node));
        if (declares) at("rename", name, { freshNames: { newName: styleOf(name.text) } });

        if ((ts.isFunctionDeclaration(node) || ts.isMethodDeclaration(node)) && name && ts.isIdentifier(name)) {
            addFunction(node, name);
        }
        const isMember = ts.isMethodDeclaration(node) || ts.isPropertyDeclaration(node);
        if (isMember && ts.isClassLike(node.parent) && (ts.getCombinedModifierFlags(node) & ts.ModifierFlags.Static) !== 0) {
            const targets = classes.filter((target) => target !== `${file.name}#${node.parent.name?.text}`);
            if (targets.length > 0) at("move-static-member", name, { choices: { target: targets } });
        }
        if (ts.isParameter(node) && ts.isIdentifier(node.name)) at("replace-parameter-with-value", node.name);

        if (ts.isBlock(node) || ts.isSourceFile(node) || ts.isCaseClause(node) || ts.isDefaultClause(node)) {
            addStatementRuns(node.statements);
        }
        if (ts.isIfStatement(node)) at("introduce-guard-clause", node);
        if (ts.isForStatement(node) || ts.isForOfStatement(node) || ts.isForInStatement(node) || ts.isWhileStatement(node)) {
            at("unroll-loop", node);
        }
        if (ts.isReturnStatement(node) && node.expression && ts.isIdentifier(node.expression)) {
            at("return-from-each-branch", node.expression);
        }
        if (ts.isVariableDeclaration(node) && ts.isIdentifier(node.name) && ts.isVariableDeclarationList(node.parent)) {
            at("inline-variable", node.name);
            at("remove-dead-assignment", node.name);
        }
        if (
            ts.isExpressionStatement(node) &&
            ts.isBinaryExpression(node.expression) &&
            node.expression.operatorToken.kind === ts.SyntaxKind.EqualsToken &&
            ts.isIdentifier(node.expression.left)
        ) {
            at("remove-dead-assignment", node.expression.left);
        }
        if (ts.isImportSpecifier(node) || ts.isNamespaceImport(node)) at("remove-unused-import", node.name);
        if (ts.isImportClause(node) && node.name) at("remove-unused-import", node.name);

        if (
            ts.isNumericLiteral(node) ||
            ts.isStringLiteral(node) ||
            ts.isNoSubstitutionTemplateLiteral(node) ||
            node.kind === ts.SyntaxKind.TrueKeyword ||
            node.kind === ts.SyntaxKind.FalseKeyword
        ) {
            const isModuleName = ts.isImportDeclaration(node.parent) || ts.isExportDeclaration(node.parent);
            if (!isModuleName) over("extract-constant", node, { freshNames: { newName: "upper" } });
        }
        if (ts.isCallExpression(node)) {
            const called = ts.isPropertyAccessExpression(node.expression) ? node.expression.name : node.expression;
            at("inline-function", called);
        }
        if (
            ts.isCallExpression(node) ||
            ts.isBinaryExpression(node) ||
            ts.isPropertyAccessExpression(node) ||
            ts.isElementAccessExpression(node) ||
            ts.isNewExpression(node) ||
            ts.isConditionalExpression(node) ||
            ts.isTemplateExpression(node) ||
            ts.isObjectLiteralExpression(node) ||
            ts.isArrayLiteralExpression(node)
        ) {
            over("extract-variable", node, { freshNames: { newName: "camel" } });
            over("extract-iife", node);
        }
        ts.forEachChild(node, visit);
    };
    visit(source);
}

process.stdout.write(JSON.stringify({ names: [...names], sites }));
