// Text the client sends and shows is bytes in its code page; ro_server keeps it as one Latin-1 char per byte (PRD §5.9,
// CharServer.OnMake: Encoding.Latin1.GetString of CH_MAKE_CHAR's name), so a UTF-8 name "測試" is stored as the six
// chars of its UTF-8 bytes. Text that comes from elsewhere as .NET text (the --add-char command line, MCP arguments)
// is turned into that form on the way in, and stored text back into readable text on the way out (R6-5).
using System.Text;

namespace RoServer.Core.Primitives;

public static class ClientText
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>.NET text as the client's bytes (UTF-8), one Latin-1 char per byte. ASCII stays as it is.</summary>
    public static string FromText(string text)
    {
        foreach (var c in text)
            if (c > 0x7F) return Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(text));
        return text;
    }

    /// <summary>
    /// Stored client bytes as .NET text when they are UTF-8; anything else (ASCII, other code pages, text that is not a
    /// byte string) comes back unchanged.
    /// </summary>
    public static string ToText(string stored)
    {
        var high = false;
        foreach (var c in stored)
        {
            if (c > 0xFF) return stored; // already .NET text
            high |= c > 0x7F;
        }
        if (!high) return stored;
        try { return StrictUtf8.GetString(Encoding.Latin1.GetBytes(stored)); }
        catch (DecoderFallbackException) { return stored; }
    }

    /// <summary>The first <paramref name="max"/> chars at most, never ending in half a surrogate pair.</summary>
    public static string Cut(string s, int max)
    {
        if (s.Length <= max) return s;
        return max > 0 && char.IsHighSurrogate(s[max - 1]) ? s[..(max - 1)] : s[..max];
    }
}
