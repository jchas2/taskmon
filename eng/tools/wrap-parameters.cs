#:package Microsoft.CodeAnalysis.CSharp@4.14.0

// Puts each parameter of a declaration with four or more parameters on its own line, per
// "Wrapping" in docs/CODING_STYLE.md:
//
//   private static List<string> AddedKeyLines(
//       Template? template,
//       string    sectionName,
//       string    key,
//       string    value,
//       string    newLine)
//
// The '(' ends the line it is on, each parameter starts a line of its own four spaces in from that
// line, and the ')' follows the last parameter. Shorter lists may be wrapped the same way but don't
// have to be. Methods, constructors, operators, indexers, local functions, delegates and primary
// constructors are checked; lambdas and calls are not. A list with a comment or #if inside it is
// reported to be wrapped by hand. Run align-columns.cs afterwards to line the parameter names up.
//
// Code under #if is only parsed when its symbol is defined, so each file is read once per symbol
// combination. Every rewritten file is checked to differ from the original only in whitespace.
//
// Usage (from the repo root):
//   dotnet run eng/tools/wrap-parameters.cs -- [--dry-run | --check] <file-or-directory>...
//
// --dry-run reports the declarations it would wrap without writing.
// --check   writes nothing and exits 1 if any declaration needs wrapping (used by style.sh / style.ps1).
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
    Console.Error.WriteLine("Usage: dotnet run eng/tools/wrap-parameters.cs -- [--dry-run | --check] <file-or-directory>...");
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

int changedFiles = 0, changedLists = 0, errors = 0;

foreach (string file in files) {
    byte[] bytes = File.ReadAllBytes(file);
    bool   bom   = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
    string text  = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));

    SourceText                       source   = SourceText.From(text);
    Dictionary<TextSpan, TextChange> changes  = [];
    SortedSet<int>                   lines    = [];
    SortedSet<int>                   problems = [];

    // Every pass reads the original text, so the line numbers reported are the file's own. A list
    // seen by more than one pass yields the same change each time.
    foreach (string[] symbols in symbolSets) {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: symbols));

        foreach (TextChange change in new Wrapper(source).Wrap(tree.GetRoot(), lines, problems)) {
            changes[change.Span] = change;
        }
    }

    string newText = changes.Count == 0 ? text : source.WithChanges(changes.Values.OrderBy(c => c.Span.Start)).ToString();

    foreach (int line in problems) {
        errors++;
        Console.WriteLine($"ERROR {file}:{line}: the parameter list holds a comment or #if, wrap it by hand");
    }

    if (newText == text) {
        continue;
    }

    if (WithoutWhitespace(text) != WithoutWhitespace(newText)) {
        errors++;
        Console.WriteLine($"ERROR {file}: wrapping changed more than whitespace, not written");
        continue;
    }

    changedFiles++;
    changedLists += lines.Count;

    foreach (int line in lines) {
        Console.WriteLine($"{(check ? "UNWRAPPED" : "WRAPPED")} {file}:{line}");
    }

    if (!dryRun) {
        byte[] outBytes = Encoding.UTF8.GetBytes(newText);
        File.WriteAllBytes(file, bom ? [0xEF, 0xBB, 0xBF, .. outBytes] : outBytes);
    }
}

string summary = $"{files.Count} files scanned, {changedLists} declarations in {changedFiles} files";

if (check) {
    Console.WriteLine($"\n{summary} need wrapping, {errors} errors");

    if (changedLists > 0) {
        Console.WriteLine("Fix with: dotnet run eng/tools/wrap-parameters.cs -- <file-or-directory>");
        Console.WriteLine("then align the parameters with: dotnet run eng/tools/align-columns.cs -- <file-or-directory>");
    }

    return changedLists > 0 || errors > 0 ? 1 : 0;
}

Console.WriteLine($"\n{summary} {(dryRun ? "to wrap (dry run)" : "wrapped")}, {errors} errors");
return errors > 0 ? 1 : 0;

static string WithoutWhitespace(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

sealed class Wrapper(SourceText text)
{
    private const int Indent        = 4;
    private const int MinParameters = 4;

    private int Column(int position) => position - text.Lines.GetLineFromPosition(position).Start;

    private static bool IsFunction(SyntaxNode? node) =>
        node is BaseMethodDeclarationSyntax
            or LocalFunctionStatementSyntax
            or DelegateDeclarationSyntax
            or IndexerDeclarationSyntax
            or TypeDeclarationSyntax;

    private bool IsWrapped(BaseParameterListSyntax list, int indent)
    {
        int previousLine = Line(list.GetFirstToken().Span.End);

        foreach (ParameterSyntax parameter in list.Parameters) {
            int line = Line(parameter.SpanStart);

            if (line <= previousLine || !StartsLine(parameter.SpanStart) || Column(parameter.SpanStart) != indent) {
                return false;
            }

            previousLine = Line(parameter.Span.End);
        }

        return Line(list.GetLastToken().SpanStart) == previousLine;
    }

    private int Line(int position) => text.Lines.GetLineFromPosition(position).LineNumber;

    private bool StartsLine(int position)
    {
        for (int i = text.Lines.GetLineFromPosition(position).Start; i < position; i++) {
            if (text[i] != ' ') {
                return false;
            }
        }

        return true;
    }

    public List<TextChange> Wrap(SyntaxNode root, SortedSet<int> lines, SortedSet<int> problems)
    {
        List<TextChange> changes = [];

        foreach (BaseParameterListSyntax list in root.DescendantNodes().OfType<BaseParameterListSyntax>()) {
            if (list.Parameters.Count < MinParameters || !IsFunction(list.Parent)) {
                continue;
            }

            SyntaxToken open   = list.GetFirstToken();
            SyntaxToken close  = list.GetLastToken();
            TextLine    first  = text.Lines[Line(open.SpanStart)];
            int         indent = first.ToString().TakeWhile(c => c == ' ').Count() + Indent;

            if (IsWrapped(list, indent)) {
                continue;
            }

            bool hasComment = list.DescendantTrivia()
                .Where(t => t.SpanStart >= open.Span.End && t.Span.End <= close.SpanStart)
                .Any(t => !t.IsKind(SyntaxKind.WhitespaceTrivia) && !t.IsKind(SyntaxKind.EndOfLineTrivia));

            if (hasComment) {
                problems.Add(first.LineNumber + 1);
                continue;
            }

            string        newLine = first.EndIncludingLineBreak > first.End ? text.ToString(TextSpan.FromBounds(first.End, first.EndIncludingLineBreak)) : "\n";
            StringBuilder wrapped = new();

            for (int i = 0; i < list.Parameters.Count; i++) {
                wrapped.Append(newLine).Append(' ', indent).Append(list.Parameters[i].ToString());

                if (i < list.Parameters.Count - 1) {
                    wrapped.Append(',');
                }
            }

            changes.Add(new TextChange(TextSpan.FromBounds(open.Span.End, close.SpanStart), wrapped.ToString()));
            lines.Add(first.LineNumber + 1);
        }

        return changes;
    }
}
