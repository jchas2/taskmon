#:package Microsoft.CodeAnalysis.CSharp@4.14.0

// Aligns consecutive related lines in columns, per "Column alignment" in docs/CODING_STYLE.md:
//   - fields and events: the name, then the '='
//   - properties: the name, then the '{' or '=>'
//   - parameters, one per line: the name, then the '=' of a default value
//   - locals: the '='; a using or const local doesn't share a column with a plain one
//   - assignment statements and object initializer members: the operator, right-aligned so the
//     values after '=' and '+=' line up
//   - enum members: the '='
//   - switch expression arms: the '=>', with a bare discard arm (_) right-aligned against it
//
// A group is a run of the same kind of line under the same parent (type, block, parameter list,
// initializer, enum or switch) on consecutive lines at the same indent. Comment lines don't end a group; anything
// else does: a blank line, an attribute line, an #if or another statement. To keep two lines out
// of each other's columns, put a blank line between them.
//
// A column sits one space past the longest entry, or further right where a line in the group
// already sits further right. Columns are never pulled left, so a group can share a wider column
// with its neighbours, as the properties of a data class often do. A member that spans lines is
// aligned by its first line. Lines holding two members, declarations of more than one variable
// and gaps holding a comment or a tab are left alone.
//
// Code under #if is only parsed when its symbol is defined, so each file is aligned once per
// symbol combination. Every rewritten file is checked to differ from the original only in spaces.
//
// Usage (from the repo root):
//   dotnet run eng/tools/align-columns.cs -- [--dry-run | --check] <file-or-directory>...
//
// --dry-run reports the groups it would align without writing.
// --check   writes nothing and exits 1 if any group is out of alignment (used by style.sh / style.ps1).
// Exits 1 if any file had an error.

using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

bool check  = args.Contains("--check");
bool dryRun = check || args.Contains("--dry-run");

List<string> inputs = args.Where(a => !a.StartsWith("--")).ToList();

if (inputs.Count == 0) {
    Console.Error.WriteLine("Usage: dotnet run eng/tools/align-columns.cs -- [--dry-run | --check] <file-or-directory>...");
    return 2;
}

List<string> files = [];

foreach (string input in inputs) {
    if (Directory.Exists(input)) {
        files.AddRange(Directory.EnumerateFiles(input, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(segment => segment is "obj" or "bin")));
    }
    else {
        files.Add(input);
    }
}

files.Sort(StringComparer.Ordinal);

string[][] symbolSets = [
    ["__WIN32__", "__APPLE__", "__LINUX__", "__UNIX__", "DEBUG"],
    ["__APPLE__", "__UNIX__"],
    ["__WIN32__"],
    ["__LINUX__", "__UNIX__"]
];

int changedFiles = 0, changedGroups = 0, changedLines = 0, errors = 0;

foreach (string file in files) {
    byte[] bytes = File.ReadAllBytes(file);
    bool   bom   = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
    string text  = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));

    string         newText    = text;
    SortedSet<int> groupLines = [];

    foreach (string[] symbols in symbolSets) {
        SyntaxTree       tree    = CSharpSyntaxTree.ParseText(newText, new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: symbols));
        SourceText       source  = tree.GetText();
        List<TextChange> changes = new Aligner(source).Align(tree.GetRoot(), groupLines);

        if (changes.Count > 0) {
            newText = source.WithChanges(changes.OrderBy(c => c.Span.Start)).ToString();
        }
    }

    if (newText == text) {
        continue;
    }

    string[] before = text.Split('\n');
    string[] after  = newText.Split('\n');

    if (before.Length != after.Length || before.Zip(after).Any(l => l.First.Replace(" ", "") != l.Second.Replace(" ", ""))) {
        errors++;
        Console.WriteLine($"ERROR {file}: alignment changed more than spaces, not written");
        continue;
    }

    changedFiles++;
    changedGroups += groupLines.Count;
    changedLines  += before.Zip(after).Count(l => l.First != l.Second);

    foreach (int line in groupLines) {
        Console.WriteLine($"{(check ? "UNALIGNED" : "ALIGNED")} {file}:{line}");
    }

    if (!dryRun) {
        byte[] outBytes = Encoding.UTF8.GetBytes(newText);
        File.WriteAllBytes(file, bom ? [0xEF, 0xBB, 0xBF, .. outBytes] : outBytes);
    }
}

string summary = $"{files.Count} files scanned, {changedGroups} groups ({changedLines} lines) in {changedFiles} files";

if (check) {
    Console.WriteLine($"\n{summary} out of alignment, {errors} errors");

    if (changedGroups > 0) {
        Console.WriteLine("Fix with: dotnet run eng/tools/align-columns.cs -- <file-or-directory>");
        Console.WriteLine("Lines that shouldn't share a column need a blank line between them.");
    }

    return changedGroups > 0 || errors > 0 ? 1 : 0;
}

Console.WriteLine($"\n{summary} {(dryRun ? "to align (dry run)" : "aligned")}, {errors} errors");
return errors > 0 ? 1 : 0;

sealed class Aligner(SourceText text)
{
    private enum Kind { Assignment, EnumMember, Field, Initializer, Local, Parameter, Property, SwitchArm }

    // The spaces between LeftEnd and RightStart set one column. RightLength right-aligns operators of
    // different lengths (= and +=), so the values after them still line up.
    private sealed record Gap(int LeftEnd, int RightStart, int RightLength);

    private sealed record Row(
        SyntaxNode Parent,
        Kind       Kind,
        int        Line,
        int        LastLine,
        int        LineStart,
        int        Indent,
        string     Modifiers,
        bool       Discard,
        Gap?[]     Gaps);

    public List<TextChange> Align(SyntaxNode root, SortedSet<int> groupLines)
    {
        List<TextChange> changes = [];
        List<Row>        rows    = root.DescendantNodes().Select(ToRow).OfType<Row>().ToList();

        foreach (IGrouping<(SyntaxNode, Kind), Row> siblings in rows.GroupBy(r => (r.Parent, r.Kind))) {
            List<Row> group = [];

            foreach (Row row in siblings.OrderBy(r => r.Line)) {
                if (group.Count > 0 && !Continues(group, row)) {
                    AlignGroup(group, changes, groupLines);
                    group = [];
                }

                group.Add(row);
            }

            AlignGroup(group, changes, groupLines);
        }

        return changes;
    }

    private void AlignGroup(List<Row> group, List<TextChange> changes, SortedSet<int> groupLines)
    {
        if (group.Count < 2) {
            return;
        }

        int   indent = group.FirstOrDefault(r => !r.Discard)?.Indent ?? group[0].Indent;
        int[] shift  = new int[group.Count];
        int   slots  = group.Max(r => r.Gaps.Length);
        int   before = changes.Count;

        for (int slot = 0; slot < slots; slot++) {
            int target = -1;

            for (int i = 0; i < group.Count; i++) {
                if (Slot(group[i], slot) is not { } gap) {
                    continue;
                }

                int left   = group[i].Discard ? indent + 1 : gap.LeftEnd - group[i].LineStart + shift[i];
                int column = gap.RightStart - group[i].LineStart + shift[i];

                target = Math.Max(target, Math.Max(left + 1, column) + gap.RightLength);
            }

            if (target < 0) {
                continue;
            }

            for (int i = 0; i < group.Count; i++) {
                Row row = group[i];

                if (Slot(row, slot) is not { } gap) {
                    continue;
                }

                if (row.Discard) {
                    Replace(
                        changes,
                        row.LineStart,
                        row.LineStart + row.Indent,
                        target - gap.RightLength - 2);

                    Replace(
                        changes,
                        gap.LeftEnd,
                        gap.RightStart,
                        1);

                    continue;
                }

                int left   = gap.LeftEnd - row.LineStart + shift[i];
                int spaces = target - gap.RightLength - left;

                Replace(
                    changes,
                    gap.LeftEnd,
                    gap.RightStart,
                    spaces);

                shift[i] += spaces - (gap.RightStart - gap.LeftEnd);
            }
        }

        if (changes.Count > before) {
            groupLines.Add(group[0].Line + 1);
        }
    }

    private Row? Build(
        SyntaxNode                                                       parent,
        Kind                                                             kind,
        SyntaxNode                                                       node,
        string                                                           modifiers,
        bool                                                             discard,
        params (SyntaxToken Left, SyntaxToken Right, int RightLength)?[] gaps)
    {
        // Attributes on the lines above a member aren't part of its row.
        SyntaxToken first = node.GetFirstToken();
        SyntaxToken start = node is MemberDeclarationSyntax { AttributeLists.Count: > 0 } member
            ? member.AttributeLists[^1].GetLastToken().GetNextToken()
            : first;

        if (Line(first.SpanStart) != Line(start.SpanStart)) {
            first = start;
        }

        int line      = Line(first.SpanStart);
        int lineStart = text.Lines[line].Start;

        if (!IsSpaces(lineStart, first.SpanStart) || SharesLastLine(node)) {
            return null;
        }

        Gap?[] columns = new Gap?[gaps.Length];

        for (int i = 0; i < gaps.Length; i++) {
            if (gaps[i] is not { } gap || Line(gap.Left.Span.End) != line || Line(gap.Right.SpanStart) != line) {
                continue;
            }

            if (!IsSpaces(gap.Left.Span.End, gap.Right.SpanStart)) {
                return null;
            }

            columns[i] = new Gap(gap.Left.Span.End, gap.Right.SpanStart, gap.RightLength);
        }

        if (columns.All(c => c == null)) {
            return null;
        }

        return new Row(
            parent,
            kind,
            line,
            Line(node.GetLastToken().Span.End),
            lineStart,
            first.SpanStart - lineStart,
            modifiers,
            discard,
            columns);
    }

    private bool Continues(List<Row> group, Row row)
    {
        Row last = group[^1];

        if (row.Line != last.LastLine + 1 && !OnlyCommentsBetween(last.LastLine, row.Line)) {
            return false;
        }

        if (!row.Discard && group.FirstOrDefault(r => !r.Discard) is { } indented && indented.Indent != row.Indent) {
            return false;
        }

        return row.Modifiers == group[0].Modifiers;
    }

    private Row? Declaration(
        SyntaxNode                parent,
        Kind                      kind,
        SyntaxNode                node,
        string                    modifiers,
        VariableDeclarationSyntax declaration)
    {
        VariableDeclaratorSyntax variable = declaration.Variables[0];
        SyntaxToken              nameEnd  = variable.ArgumentList?.GetLastToken() ?? variable.Identifier;

        // Locals of different types line up their '=' only; fields line up their names as well.
        return Build(
            parent,
            kind,
            node,
            modifiers,
            false,
            kind == Kind.Field ? (declaration.Type.GetLastToken(), variable.Identifier, 0) : null,
            variable.Initializer is { } initializer ? (nameEnd, initializer.EqualsToken, 0) : null);
    }

    private bool IsSpaces(int start, int end)
    {
        for (int i = start; i < end; i++) {
            if (text[i] != ' ') {
                return false;
            }
        }

        return true;
    }

    private int Line(int position) => text.Lines.GetLineFromPosition(position).LineNumber;

    private static string LocalModifiers(LocalDeclarationStatementSyntax local) =>
        string.Join(' ', new[] { local.AwaitKeyword, local.UsingKeyword }
            .Concat(local.Modifiers)
            .Where(token => !token.IsKind(SyntaxKind.None))
            .Select(token => token.Text));

    private bool OnlyCommentsBetween(int lastLine, int line)
    {
        for (int l = lastLine + 1; l < line; l++) {
            if (!text.Lines[l].ToString().TrimStart().StartsWith("//")) {
                return false;
            }
        }

        return true;
    }

    private static void Replace(
        List<TextChange> changes,
        int              start,
        int              end,
        int              spaces)
    {
        if (end - start != spaces) {
            changes.Add(new TextChange(TextSpan.FromBounds(start, end), new string(' ', spaces)));
        }
    }

    // True when another member or statement follows this one on its last line, as in
    // "X = 1, Y = 2," or "a = 1; b = 2;".
    private bool SharesLastLine(SyntaxNode node)
    {
        SyntaxToken last = node.GetLastToken();
        SyntaxToken next = last.GetNextToken();

        if (next.IsKind(SyntaxKind.CommaToken) || next.IsKind(SyntaxKind.SemicolonToken)) {
            next = next.GetNextToken();
        }

        return !next.IsKind(SyntaxKind.None)
            && !next.IsKind(SyntaxKind.CloseBraceToken)
            && !next.IsKind(SyntaxKind.CloseBracketToken)
            && !next.IsKind(SyntaxKind.CloseParenToken)
            && Line(next.SpanStart) == Line(last.Span.End);
    }

    private static Gap? Slot(Row row, int slot) => slot < row.Gaps.Length ? row.Gaps[slot] : null;

    private static SyntaxNode StatementParent(StatementSyntax statement) =>
        statement.Parent is GlobalStatementSyntax global ? global.Parent! : statement.Parent!;

    private Row? ToRow(SyntaxNode node) => node switch {
        BaseFieldDeclarationSyntax { Declaration.Variables.Count: 1 } field
            => Declaration(
                field.Parent!,
                Kind.Field,
                field,
                "",
                field.Declaration),
        PropertyDeclarationSyntax { ExplicitInterfaceSpecifier: null } property
            => Build(
                property.Parent!,
                Kind.Property,
                property,
                "",
                false,
                (property.Type.GetLastToken(), property.Identifier, 0),
                (property.AccessorList?.OpenBraceToken ?? property.ExpressionBody?.ArrowToken) is { } open ? (property.Identifier, open, 0) : null),
        LocalDeclarationStatementSyntax { Declaration.Variables.Count: 1 } local
            => Declaration(
                StatementParent(local),
                Kind.Local,
                local,
                LocalModifiers(local),
                local.Declaration),
        ParameterSyntax { Type: { } type, Parent: BaseParameterListSyntax list } parameter
            => Build(
                list,
                Kind.Parameter,
                parameter,
                "",
                false,
                (type.GetLastToken(), parameter.Identifier, 0),
                parameter.Default is { } value ? (parameter.Identifier, value.EqualsToken, 0) : null),
        ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment } statement
            => Build(
                StatementParent(statement),
                Kind.Assignment,
                statement,
                "",
                false,
                (assignment.Left.GetLastToken(), assignment.OperatorToken, assignment.OperatorToken.Span.Length)),
        AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax initializer } assignment
            when initializer.IsKind(SyntaxKind.ObjectInitializerExpression) || initializer.IsKind(SyntaxKind.WithInitializerExpression)
            => Build(
                initializer,
                Kind.Initializer,
                assignment,
                "",
                false,
                (assignment.Left.GetLastToken(), assignment.OperatorToken, assignment.OperatorToken.Span.Length)),
        AnonymousObjectMemberDeclaratorSyntax { NameEquals: { } nameEquals } member
            => Build(
                member.Parent!,
                Kind.Initializer,
                member,
                "",
                false,
                (nameEquals.Name.GetLastToken(), nameEquals.EqualsToken, 0)),
        EnumMemberDeclarationSyntax { EqualsValue: { } equalsValue } enumMember
            => Build(
                enumMember.Parent!,
                Kind.EnumMember,
                enumMember,
                "",
                false,
                (enumMember.Identifier, equalsValue.EqualsToken, 0)),
        SwitchExpressionArmSyntax arm
            => Build(
                arm.Parent!,
                Kind.SwitchArm,
                arm,
                "",
                arm is { Pattern: DiscardPatternSyntax, WhenClause: null },
                (((SyntaxNode?)arm.WhenClause ?? arm.Pattern).GetLastToken(), arm.EqualsGreaterThanToken, 0)),
        _ => null
    };
}
