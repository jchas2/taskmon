namespace Task.Monitor.Cli.Utils;

public static class ConsoleEx 
{
    // Simple static class until C# supports static extension methods.
    private static bool isAltBufferActive = false;

    public static void RestoreScreenBuffer()
    {
        if (!isAltBufferActive) {
            return;
        }

        isAltBufferActive = false;

        // For the current console buffer, null the handle so nothing 
        // else can overwrite the original buffer.
        TextWriter stdout = Console.Out;
        Console.SetOut(TextWriter.Null);

        stdout.Write("\x1b[2J\x1b[?1049l\x1b[?25h");
        stdout.Flush();
    }

    public static void SetAlternateScreenBuffer()
    {
        Console.Write("\x1b[?1049h\x1b[2J\x1b[H");
        Console.Out.Flush();
        
        isAltBufferActive = true;
    }
}
