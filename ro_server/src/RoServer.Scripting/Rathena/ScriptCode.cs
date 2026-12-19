// Ported from rathena src/map/script.hpp:295-300 (struct script_code) and
// src/map/npc.cpp:4263-4307 (npc_convertlabel_db: the label list) (commit 1c33058), GPL-3.0.
// Additions: the source file/line and a bytecode -> source line table, which
// rAthena does not keep; they are used for reports and error messages only.
namespace RoServer.Scripting.Rathena;

/// <summary>A label the NPC exports (OnInit, OnTimer1000, ...): raw name bytes and bytecode position.</summary>
public sealed record ScriptLabel(byte[] Name, int Pos)
{
    public string NameText => CType.Latin1(Name);
}

public sealed class ScriptCode
{
    public required byte[] Code { get; init; }
    public required string File { get; init; }
    /// <summary>Line of the opening brace in <see cref="File"/>.</summary>
    public required int Line { get; init; }
    public IReadOnlyList<ScriptLabel> Labels { get; init; } = [];

    /// <summary>Bytecode position where each source line starts (parallel to <see cref="LineNumbers"/>).</summary>
    public required int[] LinePositions { get; init; }
    public required int[] LineNumbers { get; init; }

    /// <summary>script_code.local: NPC variables (.name), shared by duplicates of this NPC.</summary>
    public RegDb Local { get; } = new();

    public int Size => Code.Length;

    /// <summary>Source line of the statement that produced bytecode at <paramref name="pos"/>.</summary>
    public int LineAt(int pos)
    {
        var i = Array.BinarySearch(LinePositions, pos);
        if (i < 0) i = ~i - 1;
        // several statements can start at the same position (labels); take the last one
        while (i + 1 < LinePositions.Length && LinePositions[i + 1] == pos) i++;
        return i >= 0 ? LineNumbers[i] : Line;
    }

    public ScriptLabel? FindLabel(string name) => Labels.FirstOrDefault(l => l.NameText == name);
}

/// <summary>A file read as raw bytes with a trailing 0, the way npc_parsesrcfile buffers it.</summary>
public sealed class SourceText
{
    private readonly int[] _lineStarts;

    public SourceText(string path, byte[] content)
    {
        Path = path;
        Bytes = new byte[content.Length + 1];
        content.CopyTo(Bytes, 0);
        Length = content.Length;
        var starts = new List<int> { 0 };
        for (var i = 0; i < content.Length; i++)
            if (content[i] == '\n') starts.Add(i + 1);
        _lineStarts = [.. starts];
    }

    public static SourceText FromFile(string path, string displayPath) => new(displayPath, File.ReadAllBytes(path));

    public static SourceText FromString(string latin1, string path = "<test>") => new(path, CType.Bytes(latin1));

    public string Path { get; }
    /// <summary>Content plus a terminating 0.</summary>
    public byte[] Bytes { get; }
    public int Length { get; }

    /// <summary>strline: 1-based line of a byte offset.</summary>
    public int LineAt(int pos)
    {
        var i = Array.BinarySearch(_lineStarts, pos);
        return (i < 0 ? ~i - 1 : i) + 1;
    }

    public string LineText(int line)
    {
        if (line < 1 || line > _lineStarts.Length) return "";
        var s = _lineStarts[line - 1];
        var e = s;
        while (e < Length && Bytes[e] != '\n' && Bytes[e] != '\r') e++;
        return CType.Latin1(Bytes.AsSpan(s, e - s));
    }
}
