// Ported from rathena src/map/script.hpp:275-348 (script_retinfo, script_data,
// script_stack, script_state, e_script_state) and the stack/argument macros at
// script.hpp:36-127, plus src/map/script.cpp:3449-3519 (stack_expand, push_val2,
// push_str, push_retinfo, push_copy) and 3625-3662 (script_alloc_state)
// (commit 1c33058), GPL-3.0.
//
// Differences on purpose:
// - Strings on the stack are byte[] (C_STR and C_CONSTSTR alike); a C_CONSTSTR
//   from the bytecode is copied out instead of pointing into it.
// - A reg_db* ref becomes a RegDb reference; callfunc's ref[2] pair becomes two.
// - The state is a plain object: it holds no thread and can be kept while the
//   script waits (sleep, dialog) and run again later (§6.2).
namespace RoServer.Scripting.Rathena;

/// <summary>e_script_state.</summary>
public enum ScriptRunState { Run, Stop, End, RerunLine, Goto, RetFunc, Close }

/// <summary>struct script_retinfo.</summary>
public sealed class RetInfo
{
    public RegDb? Scope;
    public ScriptCode Script = null!;
    public int Pos;
    public int NArgs;
    public int DefSp;
}

/// <summary>struct script_data.</summary>
public struct ScriptData
{
    public COp Type;
    public long Num;
    public byte[]? Str;
    public RetInfo? Ri;
    public RegDb? Ref;

    public readonly bool IsString => Type is COp.C_STR or COp.C_CONSTSTR; // data_isstring
    public readonly bool IsInt => Type == COp.C_INT; // data_isint
    public readonly bool IsReference => Type == COp.C_NAME; // data_isreference
    public readonly bool IsLabel => Type == COp.C_POS; // data_islabel
    public readonly bool IsFuncLabel => Type == COp.C_USERFUNC_POS; // data_isfunclabel
    public readonly int RefId => (int)(Num & 0xffffffff); // reference_getid
    public readonly uint RefIndex => (uint)((ulong)Num >> 32); // reference_getindex
}

/// <summary>struct script_stack.</summary>
public sealed class ScriptStack
{
    public ScriptData[] Data = new ScriptData[64];
    public int Sp;
    public int DefSp;
    /// <summary>scope: the .@ variables of the running function.</summary>
    public RegDb Scope = new();

    private void Expand() => Array.Resize(ref Data, Data.Length + 64);

    public ref ScriptData Push(COp type, long num, RegDb? reference = null)
    {
        if (Sp >= Data.Length) Expand();
        ref var d = ref Data[Sp++];
        d = new ScriptData { Type = type, Num = num, Ref = reference };
        return ref d;
    }

    public ref ScriptData PushStr(COp type, byte[] str)
    {
        if (Sp >= Data.Length) Expand();
        ref var d = ref Data[Sp++];
        d = new ScriptData { Type = type, Str = str };
        return ref d;
    }

    public ref ScriptData PushRetInfo(RetInfo ri, RegDb? reference)
    {
        if (Sp >= Data.Length) Expand();
        ref var d = ref Data[Sp++];
        d = new ScriptData { Type = COp.C_RETINFO, Ri = ri, Ref = reference };
        return ref d;
    }

    /// <summary>push_copy.</summary>
    public ref ScriptData PushCopy(int pos)
    {
        var src = Data[pos];
        if (src.Type is COp.C_CONSTSTR or COp.C_STR) return ref PushStr(src.Type, src.Str!);
        if (src.Type == COp.C_RETINFO) throw new InvalidOperationException("script:push_copy: can't create copies of C_RETINFO.");
        return ref Push(src.Type, src.Num, src.Ref);
    }
}

/// <summary>struct script_state.</summary>
public sealed class ScriptState
{
    internal ScriptState(ScriptVm vm, ScriptCode script, int pos, int rid, int oid)
    {
        Vm = vm;
        Script = script;
        Pos = pos;
        Rid = rid;
        Oid = oid;
    }

    public ScriptVm Vm { get; }
    public ScriptStack Stack { get; } = new();
    public int Start, End;
    public int Pos;
    public ScriptRunState State = ScriptRunState.Run;
    public int Oid;
    private int _rid;
    /// <summary>st->rid: the attached player's char id (0 none). Setting it clears RidIsUnit.</summary>
    public int Rid
    {
        get => _rid;
        set { _rid = value; RidIsUnit = false; }
    }
    /// <summary>
    /// Rid is the game id of a unit that is not a player (a monster for OnTouchNPC, npc.cpp:2052), not a char id: the
    /// script_rid2sd commands find no player, script_rid2bl and getattachedrid use the id as it is.
    /// </summary>
    public bool RidIsUnit;
    public ScriptCode Script;
    /// <summary>sleep.tick: milliseconds still to sleep (sleep/sleep2).</summary>
    public int SleepTick;
    /// <summary>
    /// The script waits for a Game API answer from another actor (PRD §5.12); Run returns Paused even without a
    /// player, and the host resumes it when the answer comes (NpcCommand.Wait).
    /// </summary>
    public bool Waiting;
    public bool FreeLoop;
    public bool Op2Ref;
    /// <summary>The command being run (script_getfuncname).</summary>
    public string FuncName = "";
    /// <summary>The last executor error, for reports and tests.</summary>
    public string? LastError;

    // ---- script.hpp argument macros: index 0 is the command, 1 is C_ARG, arguments start at 2

    /// <summary>script_getdata.</summary>
    public ref ScriptData GetData(int i) => ref Stack.Data[Start + i];
    /// <summary>script_hasdata.</summary>
    public bool HasData(int i) => End > Start + i;
    /// <summary>script_lastdata.</summary>
    public int LastData => End - Start - 1;
    /// <summary>script_getnum.</summary>
    public int GetNum(int i) => (int)Vm.ConvNum(this, Start + i);
    /// <summary>script_getnum64.</summary>
    public long GetNum64(int i) => Vm.ConvNum(this, Start + i);
    /// <summary>script_getstr.</summary>
    public byte[] GetStr(int i) => Vm.ConvStr(this, Start + i);

    /// <summary>script_hasdata(st, i) ? script_getnum(st, i) : def (an optional number argument).</summary>
    public int GetOptNum(int i, int def = 0) => HasData(i) ? GetNum(i) : def;

    /// <summary>script_getstr as a Latin-1 string (names, map names, event labels).</summary>
    public string GetLatin1(int i) => CType.Latin1(GetStr(i));

    /// <summary>script_hasdata(st, i) ? script_getstr(st, i) : def, as a Latin-1 string.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(def))]
    public string? GetOptLatin1(int i, string? def = null) => HasData(i) ? GetLatin1(i) : def;
    /// <summary>script_getref.</summary>
    public RegDb? GetRef(int i) => Stack.Data[Start + i].Ref;
    /// <summary>script_isstring.</summary>
    public bool IsString(int i) { Vm.GetVal(this, Start + i); return Stack.Data[Start + i].IsString; }
    /// <summary>script_isint.</summary>
    public bool IsInt(int i) { Vm.GetVal(this, Start + i); return Stack.Data[Start + i].IsInt; }

    public void PushInt(long v) => Stack.Push(COp.C_INT, v);
    public void PushStr(byte[] s) => Stack.PushStr(COp.C_STR, s);
    public void PushConstStr(byte[] s) => Stack.PushStr(COp.C_CONSTSTR, s);
    public void PushNil() => Stack.Push(COp.C_NOP, 0);
    public void PushCopy(int i) => Stack.PushCopy(Start + i);
    /// <summary>script_getdatatop.</summary>
    public ref ScriptData GetDataTop(int i) => ref Stack.Data[Stack.Sp + i];
    /// <summary>script_removetop.</summary>
    public void RemoveTop(int start, int end) => Vm.PopStack(this, Stack.Sp + start, Stack.Sp + end);

    /// <summary>reference_getname.</summary>
    public byte[] RefName(in ScriptData d) => Vm.Env.Str.GetStr(d.RefId);
}
