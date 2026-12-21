#:package Microsoft.CodeAnalysis.CSharp@4.14.0

// Wraps calls with four or more arguments, per "Wrapping" in docs/CODING_STYLE.md, and sets the
// statement holding the call apart with blank lines:
//
//   AppendBlankLines(text, newLine);
//
//   AppendTemplateSection(
//       text,
//       section,
//       template,
//       templateSection,
//       newLine);
//
//   return text.ToString();
//
// The '(' ends the line it is on, each argument starts a line of its own four spaces in from that
// line, and the ')' follows the last argument. An argument that spans lines, such as a lambda,
// moves as a whole. Method calls, object creation and constructor initializers (: base(...)) are
// checked; attributes and indexers are not.
//
// The statement holding the call needs a blank line before it, unless the line before ends with
// '{' or starts with '}', and a blank line after it, unless the line after starts with '}'. A
// comment directly above the statement belongs to it, so the blank line goes above the comment.
// Preprocessor lines count as braces, and so does a case label above the first statement of its
// section. A call that isn't inside a statement, such as one in a field
// initializer or an expression-bodied member, is wrapped but needs no blank lines.
//
// An argument list with a comment or #if between its arguments, or with a multi-line string in an
// argument that would move, is reported to be wrapped by hand. Code under #if is only parsed when
// its symbol is defined, so each file is read once per symbol combination. Every rewritten file is
// checked to differ from the original only in whitespace.
//
// Usage (from the repo root):
//   dotnet run eng/tools/wrap-calls.cs -- [--dry-run | --check] <file-or-directory>...
//
// --dry-run reports the calls it would wrap and the blank lines it would add, without writing.
// --check   writes nothing and exits 1 if anything needs fixing (used by style.sh / style.ps1).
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
    Console.Error.WriteLine("Usage: dotnet run eng/tools/wrap-calls.cs -- [--dry-run | --check] <file-or-directory>...");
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

const int MaxRounds = 20;

int changedFiles = 0, unwrappedCalls = 0, missingLines = 0, errors = 0;

foreach (string file in files) {
    byte[] bytes = File.ReadAllBytes(file);
    bool   bom   = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
    string text  = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));

    // Findings are read from the original text, so the line numbers reported are the file's own.
    Findings findings = new();

    foreach (string[] symbols in symbolSets) {
        SyntaxTree tree = Parse(text, symbols);
        new Wrapper(tree.GetText()).Find(tree.GetRoot(), findings);
    }

    foreach (int line in findings.Problems) {
        errors++;
        Console.WriteLine($"ERROR {file}:{line}: the argument list holds a comment, #if or multi-line string, wrap it by hand");
    }

    if (findings.Unwrapped.Count == 0 && findings.Before.Count == 0 && findings.After.Count == 0) {
        continue;
    }

    string newText = text;

    if (!dryRun) {
        // Wrapping a call moves the calls inside it, so they are wrapped in a later round, and the
        // blank lines go in once nothing is left to wrap.
        bool changed = true;

        for (int round = 0; changed && round < MaxRounds; round++) {
            changed = false;

            foreach (string[] symbols in symbolSets) {
                SyntaxTree       tree    = Parse(newText, symbols);
                SourceText       source  = tree.GetText();
                Wrapper          wrapper = new(source);
                List<TextChange> changes = wrapper.Wrap(tree.GetRoot());

                if (changes.Count == 0) {
                    changes = wrapper.Space(tree.GetRoot());
                }

                if (changes.Count > 0) {
                    newText = source.WithChanges(changes.OrderBy(c => c.Span.Start)).ToString();
                    changed = true;
                }
            }
        }

        if (changed) {
            errors++;
            Console.WriteLine($"ERROR {file}: still changing after {MaxRounds} rounds, not written");
            continue;
        }

        if (WithoutWhitespace(text) != WithoutWhitespace(newText)) {
            errors++;
            Console.WriteLine($"ERROR {file}: wrapping changed more than whitespace, not written");
            continue;
        }
    }

    changedFiles++;
    unwrappedCalls += findings.Unwrapped.Count;
    missingLines   += findings.Before.Count + findings.After.Count;

    foreach (int line in findings.Unwrapped) {
        Console.WriteLine($"{(check ? "UNWRAPPED" : "WRAPPED")} {file}:{line}");
    }

    foreach (int line in findings.Before) {
        Console.WriteLine($"{(check ? "NO BLANK LINE BEFORE" : "BLANK LINE BEFORE")} {file}:{line}");
    }

    foreach (int line in findings.After) {
        Console.WriteLine($"{(check ? "NO BLANK LINE AFTER" : "BLANK LINE AFTER")} {file}:{line}");
    }

    if (!dryRun) {
        byte[] outBytes = Encoding.UTF8.GetBytes(newText);
        File.WriteAllBytes(file, bom ? [0xEF, 0xBB, 0xBF, .. outBytes] : outBytes);
    }
}

string summary = $"{files.Count} files scanned, {unwrappedCalls} calls to wrap and {missingLines} blank lines missing in {changedFiles} files";

if (check) {
    Console.WriteLine($"\n{summary}, {errors} errors");

    if (changedFiles > 0) {
        Console.WriteLine("Fix with: dotnet run eng/tools/wrap-calls.cs -- <file-or-directory>");
        Console.WriteLine("then realign with: dotnet run eng/tools/align-columns.cs -- <file-or-directory>");
    }

    return changedFiles > 0 || errors > 0 ? 1 : 0;
}

Console.WriteLine($"\n{summary}{(dryRun ? " (dry run)" : ", fixed")}, {errors} errors");
return errors > 0 ? 1 : 0;

static SyntaxTree Parse(string text, string[] symbols) =>
    CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: symbols));

static string WithoutWhitespace(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

sealed class Findings
{
    public SortedSet<int> After     { get; } = [];
    public SortedSet<int> Before    { get; } = [];
    public SortedSet<int> Problems  { get; } = [];
    public SortedSet<int> Unwrapped { get; } = [];
}

sealed class Wrapper(SourceText text)
{
    private const int Indent       = 4;
    private const int MinArguments = 4;

    private IEnumerable<BaseArgumentListSyntax> Calls(SyntaxNode root) =>
        root.DescendantNodes()
            .OfType<BaseArgumentListSyntax>()
            .Where(list => list.Arguments.Count >= MinArguments && IsCall(list.Parent));

    private int Column(int position) => position - text.Lines.GetLineFromPosition(position).Start;

    public void Find(SyntaxNode root, Findings findings)
    {
        foreach (BaseArgumentListSyntax list in Calls(root)) {
            int line = Line(list.SpanStart) + 1;

            if (!IsWrapped(list)) {
                if (HasProblem(list)) {
                    findings.Problems.Add(line);
                }
                else {
                    findings.Unwrapped.Add(line);
                }
            }

            if (StatementOf(list) is { } statement) {
                if (MissingBefore(statement) is { }) {
                    findings.Before.Add(Line(statement.SpanStart) + 1);
                }

                if (MissingAfter(statement) is { }) {
                    findings.After.Add(Line(statement.Span.End) + 1);
                }
            }
        }
    }

    private bool HasProblem(BaseArgumentListSyntax list)
    {
        int open  = list.GetFirstToken().Span.End;
        int close = list.GetLastToken().SpanStart;

        bool between = list.DescendantTrivia()
            .Where(t => t.SpanStart >= open && t.Span.End <= close)
            .Where(t => !list.Arguments.Any(a => a.Span.Contains(t.Span)))
            .Any(t => !t.IsKind(SyntaxKind.WhitespaceTrivia) && !t.IsKind(SyntaxKind.EndOfLineTrivia));

        bool directive = list.DescendantTrivia(descendIntoTrivia: true).Any(t => t.IsDirective || t.IsKind(SyntaxKind.DisabledTextTrivia));

        bool multiLineString = list.Arguments
            .Where(a => Line(a.SpanStart) != Line(a.Span.End))
            .Any(a => a.DescendantTokens().Any(t => t.Text.Contains('\n')));

        return between || directive || multiLineString;
    }

    private static bool IsCall(SyntaxNode? node) =>
        node is InvocationExpressionSyntax
            or BaseObjectCreationExpressionSyntax
            or ConstructorInitializerSyntax
            or PrimaryConstructorBaseTypeSyntax;

    private bool IsComment(int line) => text.Lines[line].ToString().TrimStart().StartsWith("//");

    private bool IsWrapped(BaseArgumentListSyntax list)
    {
        int indent       = LeadingSpaces(Line(list.SpanStart)) + Indent;
        int previousLine = Line(list.GetFirstToken().Span.End);

        foreach (ArgumentSyntax argument in list.Arguments) {
            int line = Line(argument.SpanStart);

            if (line <= previousLine || LeadingSpaces(line) != Column(argument.SpanStart) || Column(argument.SpanStart) != indent) {
                return false;
            }

            previousLine = Line(argument.Span.End);
        }

        return Line(list.GetLastToken().SpanStart) == previousLine;
    }

    private int LeadingSpaces(int line)
    {
        TextLine textLine = text.Lines[line];
        int      count    = 0;

        while (textLine.Start + count < textLine.End && text[textLine.Start + count] == ' ') {
            count++;
        }

        return count;
    }

    private int Line(int position) => text.Lines.GetLineFromPosition(position).LineNumber;

    // The position to put a blank line after the statement, or null if it already has one.
    private int? MissingAfter(StatementSyntax statement)
    {
        int line = Line(statement.Span.End) + 1;

        if (line >= text.Lines.Count) {
            return null;
        }

        string below = text.Lines[line].ToString().Trim();

        return below.Length == 0 || below.StartsWith('}') || below.StartsWith('#') || below == "{"
            ? null
            : text.Lines[line].Start;
    }

    // The position to put a blank line before the statement and the comments above it, or null if
    // it already has one.
    private int? MissingBefore(StatementSyntax statement)
    {
        // A case label opens its section the way '{' opens a block.
        if (statement.Parent is SwitchSectionSyntax section && section.Statements[0] == statement) {
            return null;
        }

        int line = Line(statement.SpanStart) - 1;

        while (line >= 0 && IsComment(line)) {
            line--;
        }

        if (line < 0) {
            return null;
        }

        string above = text.Lines[line].ToString().Trim();

        return above.Length == 0 || above.EndsWith('{') || above.StartsWith('}') || above.StartsWith('#')
            ? null
            : text.Lines[line + 1].Start;
    }

    private string NewLine(int line)
    {
        TextLine textLine = text.Lines[line];

        return textLine.EndIncludingLineBreak > textLine.End
            ? text.ToString(TextSpan.FromBounds(textLine.End, textLine.EndIncludingLineBreak))
            : "\n";
    }

    // Moves every line after an argument's first by the distance its first line moves, so a lambda
    // body keeps its place relative to the lambda.
    private string Reindent(ArgumentSyntax argument, int delta)
    {
        string[] lines = text.ToString(argument.Span).Split('\n');

        for (int i = 1; i < lines.Length; i++) {
            if (string.IsNullOrWhiteSpace(lines[i])) {
                continue;
            }

            int leading = lines[i].TakeWhile(c => c == ' ').Count();
            lines[i] = new string(' ', Math.Max(0, leading + delta)) + lines[i][leading..];
        }

        return string.Join('\n', lines);
    }

    public List<TextChange> Space(SyntaxNode root)
    {
        SortedSet<int> positions = [];

        foreach (BaseArgumentListSyntax list in Calls(root)) {
            if (StatementOf(list) is not { } statement) {
                continue;
            }

            if (MissingBefore(statement) is { } before) {
                positions.Add(before);
            }

            if (MissingAfter(statement) is { } after) {
                positions.Add(after);
            }
        }

        return positions.Select(p => new TextChange(new TextSpan(p, 0), NewLine(Line(p)))).ToList();
    }

    // The statement that holds the call, as one step of its block.
    private static StatementSyntax? StatementOf(SyntaxNode node) =>
        node.Ancestors()
            .OfType<StatementSyntax>()
            .FirstOrDefault(s => s.Parent is BlockSyntax or SwitchSectionSyntax or GlobalStatementSyntax);

    public List<TextChange> Wrap(SyntaxNode root)
    {
        List<BaseArgumentListSyntax> lists   = Calls(root).Where(list => !IsWrapped(list) && !HasProblem(list)).ToList();
        List<TextChange>             changes = [];

        foreach (BaseArgumentListSyntax list in lists) {
            if (lists.Any(other => other != list && other.Span.Contains(list.Span))) {
                continue;
            }

            int           line    = Line(list.SpanStart);
            int           indent  = LeadingSpaces(line) + Indent;
            string        newLine = NewLine(line);
            StringBuilder wrapped = new();

            for (int i = 0; i < list.Arguments.Count; i++) {
                ArgumentSyntax argument = list.Arguments[i];
                int            delta    = indent - LeadingSpaces(Line(argument.SpanStart));

                wrapped.Append(newLine).Append(' ', indent).Append(Reindent(argument, delta));

                if (i < list.Arguments.Count - 1) {
                    wrapped.Append(',');
                }
            }

            changes.Add(new TextChange(TextSpan.FromBounds(list.GetFirstToken().Span.End, list.GetLastToken().SpanStart), wrapped.ToString()));
        }

        return changes;
    }
}
