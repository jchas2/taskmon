using System.Globalization;
using System.Text;

namespace Task.Monitor.Cli.Utils;

public static class StringExtensions
{
    public static string CentreWithLength(this string str, int length)
    {
        int taken    = str.TruncateToTerminalWidth(length, out int width);
        int padding  = length - width;
        int padLeft  = padding / 2;
        int padRight = padding - padLeft;

        return new string(' ', padLeft) + str[..taken] + new string(' ', padRight);
    }

    // The emoji outside the pictograph blocks that terminals draw in colour, two columns wide.
    private static bool IsWideEmoji(int codePoint) => codePoint is
        0x231A                          // Watch
        or 0x231B                       // Hourglass
        or (>= 0x23E9 and <= 0x23EC)    // Fast-forward, rewind, fast up and fast down buttons
        or 0x23F0                       // Alarm clock
        or 0x23F3                       // Hourglass with flowing sand
        or 0x25FD                       // White medium small square
        or 0x25FE                       // Black medium small square
        or 0x2614                       // Umbrella with rain drops
        or 0x2615                       // Hot beverage
        or (>= 0x2648 and <= 0x2653)    // Zodiac signs, Aries to Pisces
        or 0x267F                       // Wheelchair symbol
        or 0x2693                       // Anchor
        or 0x26A1                       // High voltage sign
        or 0x26AA                       // Medium white circle
        or 0x26AB                       // Medium black circle
        or 0x26BD                       // Soccer ball
        or 0x26BE                       // Baseball
        or 0x26C4                       // Snowman without snow
        or 0x26C5                       // Sun behind cloud
        or 0x26CE                       // Ophiuchus
        or 0x26D4                       // No entry
        or 0x26EA                       // Church
        or 0x26F2                       // Fountain
        or 0x26F3                       // Flag in hole
        or 0x26F5                       // Sailboat
        or 0x26FA                       // Tent
        or 0x26FD                       // Fuel pump
        or 0x2705                       // White heavy check mark
        or 0x270A                       // Raised fist
        or 0x270B                       // Raised hand
        or 0x2728                       // Sparkles
        or 0x274C                       // Cross mark
        or 0x274E                       // Negative squared cross mark
        or (>= 0x2753 and <= 0x2755)    // Question marks and white exclamation mark
        or 0x2757                       // Heavy exclamation mark symbol
        or (>= 0x2795 and <= 0x2797)    // Heavy plus, minus and division signs
        or 0x27B0                       // Curly loop
        or 0x27BF                       // Double curly loop
        or 0x2B1B                       // Black large square
        or 0x2B1C                       // White large square
        or 0x2B50                       // White medium star
        or 0x2B55                       // Heavy large circle
        or 0x1F004                      // Mahjong tile red dragon
        or 0x1F0CF                      // Playing card black joker
        or 0x1F18E                      // Negative squared AB
        or (>= 0x1F191 and <= 0x1F19A)  // Squared CL to squared VS
        or (>= 0x1F7E0 and <= 0x1F7EB)  // Large coloured circles and squares
        or 0x1F7F0;                     // Heavy equals sign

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
        (codePoint >= 0x1F200 && codePoint <= 0x1F265) ||  // Enclosed Ideographic Supplement
        (codePoint >= 0x1F300 && codePoint <= 0x1F64F) ||  // Pictographs, Emoticons
        (codePoint >= 0x1F680 && codePoint <= 0x1F6FF) ||  // Transport and Map Symbols
        (codePoint >= 0x1F900 && codePoint <= 0x1F9FF) ||  // Supplemental Symbols and Pictographs
        (codePoint >= 0x1FA70 && codePoint <= 0x1FAFF) ||  // Symbols and Pictographs Extended-A
        (codePoint >= 0x20000 && codePoint <= 0x3FFFD) ||  // CJK Ext B and beyond
        IsWideEmoji(codePoint);

    public static string PadOrTruncate(this string str, char c, int maxWidth)
    {
        ArgumentNullException.ThrowIfNull(str);

        if (maxWidth <= 0) {
            return string.Empty;
        }

        int taken   = str.TruncateToTerminalWidth(maxWidth, out int width);
        int padding = maxWidth - width;

        return str[..taken].PadRight(taken + padding, c);
    }

    private static int RuneWidth(Rune rune)
    {
        // Latin text.
        if (rune.Value < 0x300) {
            return 1;
        }

        // Accents and vowels that join the character before them. macOS permits these in file names.
        bool joins = rune.Value is >= 0x1160 and <= 0x11FF || Rune.GetUnicodeCategory(rune) is
            UnicodeCategory.NonSpacingMark or 
            UnicodeCategory.EnclosingMark  or 
            UnicodeCategory.Format;

        if (joins) {
            return 0;
        }

        return IsWideRune(rune.Value) 
            ? 2 
            : 1;
    }

    public static int TerminalWidth(this string text) => TerminalWidth(text.AsSpan());

    public static int TerminalWidth(this ReadOnlySpan<char> text)
    {
        int width = 0;

        foreach (Rune rune in text.EnumerateRunes()) {
            width += RuneWidth(rune);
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
            int runeWidth = RuneWidth(rune);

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
