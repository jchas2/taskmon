using System.Text;

namespace Task.Monitor.Cli.Utils;

public static class StringExtensions
{
    public static string CentreWithLength(this string str, int length)
    {
        if (str.Length >= length) {
            return str.Substring(0, length);
        }
    
        int padding  = length - str.Length;
        int padLeft  = padding / 2;
        int padRight = padding - padLeft;
    
        return string.Create(length, (str, padLeft, padRight), static (span, state) =>
        {
            span.Slice(0, state.padLeft)
                .Fill(' ');
        
            state.str
                .AsSpan()
                .CopyTo(span.Slice(state.padLeft));
        
            span.Slice(state.padLeft + state.str.Length, state.padRight)
                .Fill(' ');
        });
    }    

    // Generally Covers what shows up in real-world strings like file version-resource metadata.
    private static bool IsWideRune(int codePoint) =>
        (codePoint >= 0x1100  && codePoint <= 0x115F)  ||  // Hangul Jamo
         codePoint == 0x2329  || codePoint == 0x232A   ||
        (codePoint >= 0x2E80  && codePoint <= 0x303E)  ||  // CJK Radicals, CJK Symbols/Punctuation
        (codePoint >= 0x3041  && codePoint <= 0x33FF)  ||  // Hiragana, CJK Compatibility
        (codePoint >= 0x3400  && codePoint <= 0x4DBF)  ||  // CJK Unified Ideographs Extension A
        (codePoint >= 0x4E00  && codePoint <= 0x9FFF)  ||  // CJK Unified Ideographs
        (codePoint >= 0xA000  && codePoint <= 0xA4CF)  ||  // Yi Syllables / Radicals
        (codePoint >= 0xAC00  && codePoint <= 0xD7A3)  ||  // Hangul Syllables
        (codePoint >= 0xF900  && codePoint <= 0xFAFF)  ||  // CJK Compatibility Ideographs
        (codePoint >= 0xFE30  && codePoint <= 0xFE4F)  ||  // CJK Compatibility Forms
        (codePoint >= 0xFF00  && codePoint <= 0xFF60)  ||  // Fullwidth Forms
        (codePoint >= 0xFFE0  && codePoint <= 0xFFE6)  ||  // Fullwidth Signs
        (codePoint >= 0x20000 && codePoint <= 0x3FFFD);    // CJK Ext B and beyond

    public static string PadOrTruncate(this string str, char c, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(str);

        if (maxLength <= 0) {
            return string.Empty;
        }

        if (str.Length >= maxLength) {
            return str.Length == maxLength ? str : str[..maxLength];
        }

        int charsToAdd = maxLength - str.Length;

        return string.Create(maxLength, (source: str, c, charsToAdd), (span, state) => {
            state.source.AsSpan().CopyTo(span);
            
            span.Slice(state.source.Length, state.charsToAdd)
                .Fill(state.c);
        });
    }

    public static int TerminalWidth(this string text) => TerminalWidth(text.AsSpan());

    public static int TerminalWidth(this ReadOnlySpan<char> text)
    {
        int width = 0;

        foreach (Rune rune in text.EnumerateRunes()) {
            width += IsWideRune(rune.Value) ? 2 : 1;
        }

        return width;
    }

    // The number of UTF-16 chars, from the start of text, that fit within maxWidth terminal columns
    // without splitting a rune. actualWidth is the columns those chars occupy (always <= maxWidth).
    public static int TruncateToTerminalWidth(this string text, int maxWidth, out int actualWidth) =>
        TruncateToTerminalWidth(text.AsSpan(), maxWidth, out actualWidth);

    public static int TruncateToTerminalWidth(this ReadOnlySpan<char> text, int maxWidth, out int actualWidth)
    {
        int width      = 0;
        int charLength = 0;

        foreach (Rune rune in text.EnumerateRunes()) {
            int runeWidth = IsWideRune(rune.Value) ? 2 : 1;

            if (width + runeWidth > maxWidth) {
                break;
            }

            width      += runeWidth;
            charLength += rune.Utf16SequenceLength;
        }

        actualWidth = width;
        return charLength;
    }

    public static List<string> WrapToTerminalWidth(this string text, int width, int maxLines)
    {
        List<string> lines = new();

        int pos = 0;
        int len = text.Length;

        while (pos < len && lines.Count < maxLines) {
            ReadOnlySpan<char> remaining = text.AsSpan(pos);

            bool isLastAllowedLine = lines.Count == maxLines - 1;
            int  charsToTake       = remaining.TruncateToTerminalWidth(width, out _);

            if (charsToTake >= remaining.Length) {
                lines.Add(text[pos..]);
                pos = len;
                continue;
            }

            if (isLastAllowedLine) {
                lines.Add(text[pos..(pos + charsToTake)]);
                pos = len;
                continue;
            }

            int windowStart = pos;
            int windowEnd   = pos + charsToTake;

            // A word that ends right at the width fits, with the break at the space after it.
            int lastSpace = text[windowEnd] == ' ' ? windowEnd : text.LastIndexOf(' ', windowEnd - 1, charsToTake);

            if (lastSpace > windowStart) {
                lines.Add(text[windowStart..lastSpace]);
                pos = lastSpace;

                while (pos < len && text[pos] == ' ') {
                    pos++;
                }
            }
            else {
                int take = Math.Max(1, charsToTake);
                lines.Add(text[windowStart..(windowStart + take)]);
                pos = windowStart + take;

                while (pos < len && text[pos] == ' ') {
                    pos++;
                }
            }
        }

        return lines;
    }
}
