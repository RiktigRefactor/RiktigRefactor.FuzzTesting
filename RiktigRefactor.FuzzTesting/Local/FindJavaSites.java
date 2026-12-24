// Lists the places in a tree of Java sources where riktig-java might accept a refactoring.
// Usage: java FindJavaSites.java ROOT PATH_LIST

import com.sun.source.tree.*;
import com.sun.source.util.*;
import java.io.IOException;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.util.*;
import javax.lang.model.element.Modifier;
import javax.tools.*;

public class FindJavaSites {
    static final int MAX_STATEMENTS_PER_EXTRACTION = 3;

    static final Set<String> names = new LinkedHashSet<>();
    static final List<String> sites = new ArrayList<>();
    static final List<String> classes = new ArrayList<>();

    /** Methods by their parameters and body, to find duplicates. */
    static final Map<String, String[]> methodsByCode = new HashMap<>();

    public static void main(String[] args) throws IOException {
        Path root = Path.of(args[0]);
        List<JavaFileObject> sources = new ArrayList<>();
        for (String name : Files.readAllLines(Path.of(args[1]))) {
            if (!name.isEmpty()) {
                sources.add(source(name, Files.readString(root.resolve(name))));
            }
        }

        JavaCompiler compiler = ToolProvider.getSystemJavaCompiler();
        JavacTask task = (JavacTask) compiler.getTask(null, null, diagnostic -> {}, null, null, sources);
        List<CompilationUnitTree> units = new ArrayList<>();
        task.parse().forEach(units::add);
        SourcePositions positions = Trees.instance(task).getSourcePositions();
        for (CompilationUnitTree unit : units) {
            collectNames(unit);
        }
        for (CompilationUnitTree unit : units) {
            new Finder(unit, positions).scan(unit, null);
        }
        System.out.print("{\"names\":[" + String.join(",", names.stream().map(FindJavaSites::quoted).toList())
                + "],\"sites\":[" + String.join(",", sites) + "]}");
    }

    static JavaFileObject source(String name, String text) {
        String content = text.startsWith("\uFEFF") ? text.substring(1) : text;
        return new SimpleJavaFileObject(URI.create("string:///" + name.replace(" ", "%20")), JavaFileObject.Kind.SOURCE) {
            @Override
            public CharSequence getCharContent(boolean ignoreEncodingErrors) {
                return content;
            }

            @Override
            public String getName() {
                return name;
            }
        };
    }

    static void collectNames(CompilationUnitTree unit) {
        String packageName = unit.getPackageName() == null ? "" : unit.getPackageName() + ".";
        new TreeScanner<Void, String>() {
            @Override
            public Void visitClass(ClassTree node, String prefix) {
                String name = node.getSimpleName().toString();
                names.add(name);
                if (name.isEmpty() || prefix == null) {
                    return super.visitClass(node, null);
                }
                classes.add(prefix + name);
                return super.visitClass(node, prefix + name + ".");
            }

            @Override
            public Void visitMethod(MethodTree node, String prefix) {
                names.add(node.getName().toString());
                return super.visitMethod(node, null);
            }

            @Override
            public Void visitVariable(VariableTree node, String prefix) {
                names.add(node.getName().toString());
                return super.visitVariable(node, prefix);
            }

            @Override
            public Void visitIdentifier(IdentifierTree node, String prefix) {
                names.add(node.getName().toString());
                return null;
            }

            @Override
            public Void visitMemberSelect(MemberSelectTree node, String prefix) {
                names.add(node.getIdentifier().toString());
                return super.visitMemberSelect(node, prefix);
            }
        }.scan(unit, packageName);
    }

    static String quoted(String text) {
        StringBuilder quoted = new StringBuilder("\"");
        for (char c : text.toCharArray()) {
            if (c == '"' || c == '\\') {
                quoted.append('\\').append(c);
            } else if (c < ' ') {
                quoted.append(String.format("\\u%04x", (int) c));
            } else {
                quoted.append(c);
            }
        }
        return quoted.append('"').toString();
    }

    static String array(List<String> values) {
        return "[" + String.join(",", values) + "]";
    }

    static String styleOf(String name) {
        if (name.matches("[_$]*[A-Z0-9_]*[A-Z][A-Z0-9_]*")) {
            return "upper";
        }
        return !name.isEmpty() && Character.isUpperCase(name.charAt(0)) ? "pascal" : "camel";
    }

    static class Finder extends TreePathScanner<Void, Void> {
        private final CompilationUnitTree unit;
        private final SourcePositions positions;
        private final String file;
        private final String text;

        Finder(CompilationUnitTree unit, SourcePositions positions) throws IOException {
            this.unit = unit;
            this.positions = positions;
            this.file = unit.getSourceFile().getName();
            this.text = unit.getSourceFile().getCharContent(true).toString();
        }

        private int start(Tree tree) {
            return (int) positions.getStartPosition(unit, tree);
        }

        private int end(Tree tree) {
            return (int) positions.getEndPosition(unit, tree);
        }

        /** A protocol position: 1-based, with a column that counts Unicode scalar values. */
        private String position(int offset) {
            LineMap lines = unit.getLineMap();
            long line = lines.getLineNumber(offset);
            int column = text.codePointCount((int) lines.getStartPosition(line), offset) + 1;
            return "{\"line\":" + line + ",\"column\":" + column + "}";
        }

        /** Where the word {@code name} is at or after {@code from}, or -1. */
        private int wordAt(int from, String name) {
            for (int at = text.indexOf(name, Math.max(from, 0)); at >= 0; at = text.indexOf(name, at + 1)) {
                boolean startsWord = at == 0 || !Character.isJavaIdentifierPart(text.charAt(at - 1));
                int after = at + name.length();
                if (startsWord && (after == text.length() || !Character.isJavaIdentifierPart(text.charAt(after)))) {
                    return at;
                }
            }
            return -1;
        }

        private void site(String refactoring, int start, String more) {
            if (start >= 0) {
                sites.add("{\"refactoring\":" + quoted(refactoring) + ",\"file\":" + quoted(file) + ",\"start\":"
                        + position(start) + more + "}");
            }
        }

        private void at(String refactoring, int offset) {
            site(refactoring, offset, "");
        }

        private static String fresh(String option, String style) {
            return ",\"freshNames\":{" + quoted(option) + ":" + quoted(style) + "}";
        }

        private void over(String refactoring, Tree tree, String more) {
            if (start(tree) >= 0 && end(tree) >= 0) {
                site(refactoring, start(tree), ",\"ends\":[" + position(end(tree)) + "]" + more);
            }
        }

        @Override
        public Void visitImport(ImportTree node, Void unused) {
            at("remove-unused-import", start(node));
            return null;
        }

        @Override
        public Void visitClass(ClassTree node, Void unused) {
            String name = node.getSimpleName().toString();
            if (!name.isEmpty()) {
                int after = end(node.getModifiers()) >= 0 ? end(node.getModifiers()) : start(node);
                site("rename", wordAt(after, name), fresh("newName", "pascal"));
            }
            return super.visitClass(node, unused);
        }

        @Override
        public Void visitMethod(MethodTree node, Void unused) {
            String name = node.getName().toString();
            if (!name.equals("<init>") && node.getReturnType() != null) {
                int nameAt = wordAt(end(node.getReturnType()), name);
                site("rename", nameAt, fresh("newName", styleOf(name)));
                addMethod(node, nameAt);
            }
            return super.visitMethod(node, unused);
        }

        private void addMethod(MethodTree node, int nameAt) {
            List<String> parameters = node.getParameters().stream().map(p -> quoted(p.getName().toString())).toList();
            if (node.getModifiers().getFlags().contains(Modifier.STATIC)) {
                for (String receiver : parameters) {
                    site("convert-to-instance-method", nameAt, ",\"options\":{\"receiver\":" + receiver + "}");
                }
                addMove(nameAt);
            } else {
                at("make-method-static", nameAt);
            }
            if (parameters.size() >= 2) {
                site("extract-object-from-arguments", nameAt,
                        ",\"options\":{\"parameters\":" + array(parameters.subList(0, 2)) + "}"
                                + ",\"freshNames\":{\"typeName\":\"pascal\",\"parameterName\":\"camel\"}");
            }
            if (node.getBody() != null) {
                String code = node.getParameters().toString() + node.getBody();
                String[] kept = methodsByCode.get(code);
                if (kept == null) {
                    String position = position(nameAt).replaceAll("\\D+", " ").trim().replace(' ', ':');
                    methodsByCode.put(code, new String[] {file, position});
                } else {
                    site("replace-duplicate-method", nameAt,
                            ",\"options\":{\"keepAt\":" + quoted(kept[1]) + ",\"keepFile\":" + quoted(kept[0]) + "}");
                }
            }
        }

        private void addMove(int nameAt) {
            if (!classes.isEmpty()) {
                site("move-static-member", nameAt,
                        ",\"choices\":{\"target\":" + array(classes.stream().map(FindJavaSites::quoted).toList()) + "}");
            }
        }

        @Override
        public Void visitVariable(VariableTree node, Void unused) {
            String name = node.getName().toString();
            Tree parent = getCurrentPath().getParentPath().getLeaf();
            boolean declaredType = node.getType() != null && end(node.getType()) >= 0;
            int after = declaredType ? end(node.getType()) : start(node);
            int nameAt = name.isEmpty() ? -1 : wordAt(after, name);
            site("rename", nameAt, fresh("newName", styleOf(name)));
            if (parent instanceof MethodTree) {
                at("replace-parameter-with-value", nameAt);
            } else if (parent instanceof BlockTree || parent instanceof CaseTree) {
                at("inline-variable", nameAt);
                at("remove-dead-assignment", start(node));
            } else if (parent instanceof ClassTree && node.getModifiers().getFlags().contains(Modifier.STATIC)) {
                addMove(nameAt);
            }
            return super.visitVariable(node, unused);
        }

        @Override
        public Void visitBlock(BlockTree node, Void unused) {
            addStatementRuns(node.getStatements());
            return super.visitBlock(node, unused);
        }

        private void addStatementRuns(List<? extends StatementTree> statements) {
            for (int first = 0; first < statements.size(); first++) {
                int from = start(statements.get(first));
                List<String> ends = new ArrayList<>();
                for (int last = first; last < statements.size() && last < first + MAX_STATEMENTS_PER_EXTRACTION; last++) {
                    if (end(statements.get(last)) >= 0) {
                        ends.add(position(end(statements.get(last))));
                    }
                }
                if (from >= 0 && !ends.isEmpty()) {
                    site("extract-method", from, ",\"ends\":" + array(ends) + fresh("newName", "camel"));
                    site("extract-iife", from, ",\"ends\":" + array(ends));
                }
            }
        }

        @Override
        public Void visitIf(IfTree node, Void unused) {
            at("introduce-guard-clause", start(node));
            at("return-from-each-branch", start(node));
            return super.visitIf(node, unused);
        }

        @Override
        public Void visitForLoop(ForLoopTree node, Void unused) {
            at("unroll-loop", start(node));
            return super.visitForLoop(node, unused);
        }

        @Override
        public Void visitEnhancedForLoop(EnhancedForLoopTree node, Void unused) {
            at("unroll-loop", start(node));
            return super.visitEnhancedForLoop(node, unused);
        }

        @Override
        public Void visitAssignment(AssignmentTree node, Void unused) {
            if (getCurrentPath().getParentPath().getLeaf() instanceof ExpressionStatementTree) {
                at("remove-dead-assignment", start(node));
            }
            return super.visitAssignment(node, unused);
        }

        @Override
        public Void visitLiteral(LiteralTree node, Void unused) {
            if (node.getValue() != null) {
                over("extract-constant", node, fresh("newName", "upper"));
            }
            return super.visitLiteral(node, unused);
        }

        private void addExpression(ExpressionTree node) {
            over("extract-variable", node, fresh("newName", "camel"));
            over("extract-iife", node, "");
        }

        @Override
        public Void visitMethodInvocation(MethodInvocationTree node, Void unused) {
            ExpressionTree select = node.getMethodSelect();
            if (select instanceof MemberSelectTree member) {
                at("inline-function", wordAt(end(member.getExpression()), member.getIdentifier().toString()));
            } else {
                at("inline-function", start(select));
            }
            addExpression(node);
            return super.visitMethodInvocation(node, unused);
        }

        @Override
        public Void visitBinary(BinaryTree node, Void unused) {
            addExpression(node);
            return super.visitBinary(node, unused);
        }

        @Override
        public Void visitMemberSelect(MemberSelectTree node, Void unused) {
            Tree parent = getCurrentPath().getParentPath().getLeaf();
            boolean isCalled = parent instanceof MethodInvocationTree call && call.getMethodSelect() == node;
            if (!isCalled && !isPartOfAName()) {
                addExpression(node);
            }
            return super.visitMemberSelect(node, unused);
        }

        /** Whether this is in a package, import or type name, which is not an expression. */
        private boolean isPartOfAName() {
            for (TreePath path = getCurrentPath(); path != null; path = path.getParentPath()) {
                if (path.getLeaf() instanceof ImportTree || path.getLeaf() instanceof PackageTree) {
                    return true;
                }
            }
            return false;
        }

        @Override
        public Void visitArrayAccess(ArrayAccessTree node, Void unused) {
            addExpression(node);
            return super.visitArrayAccess(node, unused);
        }

        @Override
        public Void visitNewClass(NewClassTree node, Void unused) {
            addExpression(node);
            return super.visitNewClass(node, unused);
        }

        @Override
        public Void visitConditionalExpression(ConditionalExpressionTree node, Void unused) {
            addExpression(node);
            return super.visitConditionalExpression(node, unused);
        }
    }
}
