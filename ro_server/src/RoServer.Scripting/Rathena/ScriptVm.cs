// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0:
//   2665-2677 script_rid2sd_ (and 109-128 script_charid2sd_)
//   2685-2835 get_val_
//   2844-2883 get_val2_str, get_val2_num
//   3036-3077 script_array_src (StoreOf)
//   3140-3324 set_reg_str, set_reg_num, clear_reg
//   3340-3432 conv_str_, conv_num_
//   3523-3588 pop_stack
//   3764-3998 op_3, op_2str, op_2num, op_2, op_1
//   4005-4085 script_check_buildin_argtype
//   4090-4181 run_func
//   492-519 script_reportsrc (NPC sources only: name and map from Game API Npc.Get; nd->path left out)
//   4224-4250 run_script_timer (Resume)
//   4376-4524 run_script_main
//
// Differences on purpose:
// - Buildin commands are looked up in a CommandRegistry by name (cached by the C_FUNC id,
//   CommandRegistry.Resolve). A command without
//   an adapter is "not adapted": the script ends with an error, as rAthena does for
//   a str_data entry without a C function (script.cpp:4158).
// - The end of run_script_main does not add a timer or touch the player: Run returns
//   what the script waits for (RunResult) and keeps the state; the caller resumes it
//   (Resume after a sleep, Run after a dialog answer) on the map queue (§6.2).
// - Player, server and instance variables come from IScriptHost.Variables (§5.4);
//   .@ lives in the stack and . in ScriptCode.Local, as in rAthena.
// - Errors and warnings go to IScriptHost.Log and ScriptState.LastError.
using System.Globalization;
using System.Text;

namespace RoServer.Scripting.Rathena;

public enum RunStatus
{
    /// <summary>The script ended; its state is freed.</summary>
    Ended,
    /// <summary>sleep/sleep2: call Resume after SleepMs.</summary>
    Sleeping,
    /// <summary>Waiting for the attached player (dialog); call Run again later.</summary>
    Paused,
}

public readonly record struct RunResult(RunStatus Status, int SleepMs = 0);

public sealed class ScriptVm(ScriptEnvironment env, IScriptHost host, CommandRegistry commands)
{
    /// <summary>script_config.check_cmdcount, check_gotocount, warn_func_mismatch_argtypes (conf/script_athena.conf).</summary>
    public int CheckCmdCount { get; set; } = env.Config.CheckCmdCount;
    public int CheckGotoCount { get; set; } = env.Config.CheckGotoCount;
    public bool WarnFuncMismatchArgTypes { get; set; } = env.Config.WarnFuncMismatchArgTypes;

    public ScriptEnvironment Env => env;
    public IScriptHost Host => host;
    public CommandRegistry Commands => commands;

    private static readonly byte[] Empty = [];

    // ------------------------------------------------------------------ entry points

    /// <summary>script_alloc_state: a state to run later with Run (the caller can register it first).</summary>
    public ScriptState Alloc(ScriptCode code, int pos, int rid = 0, int oid = 0) => new(this, code, pos, rid, oid);

    /// <summary>script_alloc_state + run_script_main.</summary>
    public (ScriptState State, RunResult Result) RunScript(ScriptCode code, int pos, int rid = 0, int oid = 0)
    {
        var st = new ScriptState(this, code, pos, rid, oid);
        return (st, Run(st));
    }

    /// <summary>run_script_timer: the sleep is over.</summary>
    public RunResult Resume(ScriptState st)
    {
        // run_script_timer only checks a player (id != 0: the sleep timer of an attached player, script.cpp:4229)
        if (st.Rid != 0 && !st.RidIsUnit && !host.IsAttached(st.Rid))
        {
            // Attached player is offline(logout)
            st.Rid = 0;
            st.State = ScriptRunState.End;
        }
        if (st.State != ScriptRunState.RerunLine) st.SleepTick = 0;
        return Run(st);
    }

    /// <summary>run_script_main.</summary>
    public RunResult Run(ScriptState st)
    {
        var cmdcount = CheckCmdCount;
        var gotocount = CheckGotoCount;
        var stack = st.Stack;

        if (st.State == ScriptRunState.RerunLine)
        {
            RunFunc(st);
            if (st.State == ScriptRunState.Goto) st.State = ScriptRunState.Run;
        }
        else if (st.State != ScriptRunState.End)
            st.State = ScriptRunState.Run;

        var coverage = ScriptCoverage.On; // PRD §9.4 V4: not in rathena
        while (st.State == ScriptRunState.Run)
        {
            if (coverage) ScriptCoverage.At(st.Script, st.Pos);
            var buf = st.Script.Code;
            var c = Disassembler.GetCom(buf, ref st.Pos);
            switch (c)
            {
                case COp.C_EOL:
                    if (stack.DefSp > stack.Sp)
                        Error(st, $"script:run_script_main: unexpected stack position (defsp={stack.DefSp} sp={stack.Sp}). please report this!!!");
                    else
                        PopStack(st, stack.DefSp, stack.Sp); // pop unused stack data. (unused return value)
                    break;
                case COp.C_INT:
                    stack.Push(COp.C_INT, Disassembler.GetNum(buf, ref st.Pos));
                    break;
                case COp.C_POS:
                case COp.C_NAME:
                    stack.Push(c, Disassembler.GetValue(buf, st.Pos));
                    st.Pos += 3;
                    break;
                case COp.C_ARG:
                    stack.Push(c, 0);
                    break;
                case COp.C_STR:
                    {
                        var end = Array.IndexOf(buf, (byte)0, st.Pos);
                        stack.PushStr(COp.C_CONSTSTR, buf.AsSpan(st.Pos, end - st.Pos).ToArray());
                        st.Pos = end + 1;
                        break;
                    }
                case COp.C_FUNC:
                    RunFunc(st);
                    if (st.State == ScriptRunState.Goto)
                    {
                        st.State = ScriptRunState.Run;
                        if (!st.FreeLoop && gotocount > 0 && --gotocount <= 0)
                        {
                            Error(st, "script:run_script_main: infinity loop !");
                            st.State = ScriptRunState.End;
                        }
                    }
                    break;
                case COp.C_REF:
                    st.Op2Ref = true;
                    break;
                case COp.C_NEG:
                case COp.C_NOT:
                case COp.C_LNOT:
                    Op1(st, c);
                    break;
                case COp.C_ADD:
                case COp.C_SUB:
                case COp.C_MUL:
                case COp.C_DIV:
                case COp.C_MOD:
                case COp.C_EQ:
                case COp.C_NE:
                case COp.C_GT:
                case COp.C_GE:
                case COp.C_LT:
                case COp.C_LE:
                case COp.C_AND:
                case COp.C_OR:
                case COp.C_XOR:
                case COp.C_LAND:
                case COp.C_LOR:
                case COp.C_R_SHIFT:
                case COp.C_L_SHIFT:
                    Op2(st, c);
                    break;
                case COp.C_OP3:
                    Op3(st);
                    break;
                case COp.C_NOP:
                    st.State = ScriptRunState.End;
                    break;
                default:
                    Error(st, $"script:run_script_main:unknown command : {(int)c} @ {st.Pos}");
                    st.State = ScriptRunState.End;
                    break;
            }
            if (!st.FreeLoop && cmdcount > 0 && --cmdcount <= 0)
            {
                Error(st, "script:run_script_main: infinity loop !");
                st.State = ScriptRunState.End;
            }
        }

        if (st.Waiting && st.State != ScriptRunState.End) return new RunResult(RunStatus.Paused); // an API answer (PRD §5.12)
        if (st.SleepTick > 0) return new RunResult(RunStatus.Sleeping, st.SleepTick); // delay execution
        if (st.State != ScriptRunState.End && st.Rid != 0) return new RunResult(RunStatus.Paused); // resume later

        // Dispose of script: restore the original script of a function that ended without return
        if (stack.DefSp >= 1 && stack.Data[stack.DefSp - 1].Type == COp.C_RETINFO)
        {
            for (var i = 0; i < stack.Sp; i++)
                if (stack.Data[i].Type == COp.C_RETINFO)
                {
                    st.Script = stack.Data[i].Ri!.Script;
                    break;
                }
        }
        PopStack(st, 0, stack.Sp);
        st.State = ScriptRunState.End;
        return new RunResult(RunStatus.Ended);
    }

    // ------------------------------------------------------------------ run_func

    /// <summary>run_func: Stack: C_NAME(&lt;command&gt;) C_ARG &lt;arg0&gt; ... &lt;argN&gt;.</summary>
    private void RunFunc(ScriptState st)
    {
        var stack = st.Stack;
        var endSp = stack.Sp; // position after the last argument
        int i;
        for (i = endSp - 1; i > 0; --i)
            if (stack.Data[i].Type == COp.C_ARG) break;
        if (i == 0)
        {
            Error(st, "script:run_func: C_ARG not found. please report this!!!");
            st.State = ScriptRunState.End;
            return;
        }
        st.Start = i - 1; // C_NAME of the command
        st.End = endSp;

        var data = stack.Data[st.Start];
        int func;
        CommandRegistry.ResolvedFunc resolved;
        if (data.Type == COp.C_NAME && env.Str[data.RefId].Type == COp.C_FUNC)
        {
            func = data.RefId;
            resolved = commands.Resolve(env.Str, func); // name and adapter cached by func id
            st.FuncName = resolved.Name;
        }
        else
        {
            Error(st, "script:run_func: not a buildin command.");
            st.State = ScriptRunState.End;
            return;
        }

        if (WarnFuncMismatchArgTypes) CheckBuildinArgTypes(st, func);

        var adapter = resolved.Command;
        if (adapter is not null)
        {
            if (!adapter.Run(st))
            {
                host.Log($"Script command '{st.FuncName}' returned failure.");
                ReportSrc(st);
            }
        }
        else
        {
            Error(st, $"script:run_func: '{st.FuncName}' is not adapted (no command adapter in RoServer.Scripting.Commands)");
            st.State = ScriptRunState.End;
        }

        // Stack's datum are used when re-running functions [Eoe]
        if (st.State == ScriptRunState.RerunLine) return;

        PopStack(st, st.Start, st.End);
        if (st.State == ScriptRunState.RetFunc)
        {
            // return from a user-defined function
            var olddefsp = stack.DefSp;
            PopStack(st, stack.DefSp, st.Start); // pop distractions from the stack
            if (stack.DefSp < 1 || stack.Data[stack.DefSp - 1].Type != COp.C_RETINFO)
            {
                host.Log("script:run_func: return without callfunc or callsub!");
                st.State = ScriptRunState.End;
                return;
            }
            var ri = stack.Data[stack.DefSp - 1].Ri!;
            var nargs = ri.NArgs;
            st.Pos = ri.Pos;
            st.Script = ri.Script;
            stack.Scope = ri.Scope ?? new RegDb();
            stack.DefSp = ri.DefSp;
            ri.Scope = null;

            PopStack(st, olddefsp - nargs - 1, olddefsp); // pop arguments and retinfo

            st.State = ScriptRunState.Goto;
        }
    }

    /// <summary>script_check_buildin_argtype: warnings only.</summary>
    private void CheckBuildinArgTypes(ScriptState st, int func)
    {
        var args = env.Buildins[(int)env.Str[func].Val].Args;
        var invalid = 0;
        for (var idx = 2; st.HasData(idx); idx++)
        {
            var data = st.GetData(idx);
            var type = idx - 2 < args.Length ? args[idx - 2] : '\0';
            if (type is '?' or '*') break;
            if (type == '\0') { invalid++; break; }
            var name = data.IsReference ? env.Str.GetStr(data.RefId) : null;
            var ok = type switch
            {
                'v' => data.IsString || data.IsInt || data.IsReference,
                's' => data.IsString || (data.IsReference && IsStringVariable(name!)),
                'i' => data.IsInt || (data.IsReference && (env.Str[data.RefId].Type is COp.C_PARAM or COp.C_INT || !IsStringVariable(name!))),
                'r' => data.IsReference,
                'l' => data.IsLabel || data.IsFuncLabel,
                _ => true,
            };
            if (!ok) invalid++;
        }
        if (invalid > 0) host.Log($"Unexpected argument types for {st.FuncName} ({invalid})");
    }

    // ------------------------------------------------------------------ stack

    /// <summary>pop_stack: removes [start,end) and adjusts start/end/defsp.</summary>
    public void PopStack(ScriptState st, int start, int end)
    {
        var stack = st.Stack;
        if (start < 0) start = 0;
        if (end > stack.Sp) end = stack.Sp;
        if (start >= end) return; // nothing to pop

        for (var i = start; i < end; i++) stack.Data[i] = default; // C_RETINFO scopes are dropped with the object

        // move the rest of the elements
        if (stack.Sp > end)
        {
            Array.Copy(stack.Data, end, stack.Data, start, stack.Sp - end);
            for (var i = start + stack.Sp - end; i < stack.Sp; ++i) stack.Data[i] = default;
        }

        // adjust stack pointers
        if (st.Start > end) st.Start -= end - start;
        else if (st.Start > start) st.Start = start;

        if (st.End > end) st.End -= end - start;
        else if (st.End > start) st.End = start;

        if (stack.DefSp > end) stack.DefSp -= end - start;
        else if (stack.DefSp > start) stack.DefSp = start;

        stack.Sp -= end - start;
    }

    // ------------------------------------------------------------------ variables

    public static bool IsStringVariable(ReadOnlySpan<byte> name) => name.Length > 0 && name[^1] == '$';
    private static bool NotServerVariable(byte prefix) => prefix != '$' && prefix != '.' && prefix != '\'';

    /// <summary>
    /// The store a variable lives in (get_val_/set_reg_*/script_array_src); null when its owner
    /// does not exist. <paramref name="rid"/> is the player, 0 for the attached one.
    /// </summary>
    public RegDb? StoreOf(ScriptState st, ReadOnlySpan<byte> name, RegDb? reference, int rid = 0)
    {
        if (rid == 0) rid = st.Rid;
        var second = name.Length > 1 ? name[1] : (byte)0;
        switch (name[0])
        {
            case (byte)'@': return host.Variables.Get(VarScope.CharacterTemp, rid, 0);
            case (byte)'$': return host.Variables.Get(second == '@' ? VarScope.GlobalTemp : VarScope.Global, rid, 0);
            case (byte)'#': return host.Variables.Get(second == '#' ? VarScope.AccountGlobal : VarScope.Account, rid, 0);
            case (byte)'.': return reference ?? (second == '@' ? st.Stack.Scope : st.Script.Local);
            case (byte)'\'':
                {
                    if (reference is not null) return reference;
                    var inst = host.InstanceOf(st);
                    return inst == 0 ? null : host.Variables.Get(VarScope.Instance, rid, inst);
                }
            default: return host.Variables.Get(VarScope.Character, rid, 0);
        }
    }

    /// <summary>get_val_: replaces a variable/constant on the stack with its value.</summary>
    public void GetVal(ScriptState st, int index, int rid = 0)
    {
        ref var data = ref st.Stack.Data[index];
        if (!data.IsReference) return; // not a variable/constant

        var name = env.Str.GetStr(data.RefId);
        var prefix = name[0];
        var isString = IsStringVariable(name);
        var entry = env.Str[data.RefId];

        if (entry.Type != COp.C_INT && NotServerVariable(prefix) && !host.IsAttached(rid != 0 ? rid : st.Rid))
        {
            // needs player attached (script_rid2sd ends the script)
            Error(st, $"script:get_val: cannot access player variable '{CType.Latin1(name)}', defaulting to {(isString ? "\"\"" : "0")}");
            st.State = ScriptRunState.End;
            if (isString) { data.Type = COp.C_CONSTSTR; data.Str = Empty; }
            else { data.Type = COp.C_INT; data.Num = 0; }
            data.Ref = null;
            return;
        }

        if (isString)
        {
            var db = StoreOf(st, name, data.Ref, rid);
            if (db is null && prefix == '\'') host.Log($"script:get_val: cannot access instance variable '{CType.Latin1(name)}', defaulting to \"\"");
            var s = db?.GetStr(data.Num);
            if (s is null || s.Length == 0) { data.Type = COp.C_CONSTSTR; data.Str = Empty; }
            else { data.Type = COp.C_STR; data.Str = s; }
        }
        else
        {
            long v;
            if (entry.Type == COp.C_INT) v = entry.Val;
            else if (entry.Type == COp.C_PARAM)
            {
                var p = host.ReadParam(rid != 0 ? rid : st.Rid, (int)entry.Val);
                if (p is null) host.Log($"script:get_val: parameter '{CType.Latin1(name)}' is not adapted, defaulting to 0");
                v = p ?? 0;
            }
            else
            {
                var db = StoreOf(st, name, data.Ref, rid);
                if (db is null && prefix == '\'') host.Log($"script:get_val: cannot access instance variable '{CType.Latin1(name)}', defaulting to 0");
                v = db?.GetNum(data.Num) ?? 0;
            }
            data.Type = COp.C_INT;
            data.Num = v;
        }
        data.Ref = null;
    }

    /// <summary>get_val2_num: the value of a uid without leaving it on the stack.</summary>
    public long GetVal2Num(ScriptState st, long uid, RegDb? reference)
    {
        st.Stack.Push(COp.C_NAME, uid, reference);
        var top = st.Stack.Sp - 1;
        GetVal(st, top);
        var d = st.Stack.Data[top];
        var value = d.IsInt ? d.Num : 0;
        st.RemoveTop(-1, 0);
        return value;
    }

    /// <summary>get_val2_str (the stack entry is removed here, callers in rAthena remove it themselves).</summary>
    public byte[] GetVal2Str(ScriptState st, long uid, RegDb? reference)
    {
        st.Stack.Push(COp.C_NAME, uid, reference);
        var top = st.Stack.Sp - 1;
        GetVal(st, top);
        var d = st.Stack.Data[top];
        var value = d.IsString ? d.Str! : Empty;
        st.RemoveTop(-1, 0);
        return value;
    }

    /// <summary>set_reg_str.</summary>
    public bool SetRegStr(ScriptState st, int rid, long num, ReadOnlySpan<byte> name, ReadOnlySpan<byte> value, RegDb? reference)
    {
        if (name.Length >= 33)
        {
            host.Log($"set_reg: Variable name length is too long: '{CType.Latin1(name)}' sz={name.Length}");
            return false;
        }
        if (!IsStringVariable(name)) return false; // integer variable
        var db = StoreOf(st, name, reference, rid);
        if (db is null)
        {
            if (name[0] == '\'') host.Log($"script_set_reg: cannot write instance variable '{CType.Latin1(name)}', NPC not in a instance!");
            return name[0] is (byte)'\'' or (byte)'.';
        }
        db.SetStr(num, value);
        return true;
    }

    /// <summary>set_reg_num.</summary>
    public bool SetRegNum(ScriptState st, int rid, long num, ReadOnlySpan<byte> name, long value, RegDb? reference)
    {
        if (name.Length >= 33)
        {
            host.Log($"set_reg: Variable name length is too long: '{CType.Latin1(name)}' sz={name.Length}");
            return false;
        }
        if (IsStringVariable(name)) return false; // string variable

        var entry = env.Str[RegDb.VarId(num)];
        if (entry.Type == COp.C_PARAM)
        {
            if (!host.WriteParam(rid != 0 ? rid : st.Rid, (int)entry.Val, value))
            {
                Error(st, $"script_set_reg: failed to set param '{CType.Latin1(name)}' to {value} (not adapted).");
                st.State = ScriptRunState.End;
                return false;
            }
            return true;
        }
        var db = StoreOf(st, name, reference, rid);
        if (db is null)
        {
            if (name[0] == '\'') host.Log($"script_set_reg: cannot write instance variable '{CType.Latin1(name)}', NPC not in a instance!");
            return name[0] is (byte)'\'' or (byte)'.';
        }
        db.SetNum(num, value);
        return true;
    }

    /// <summary>clear_reg.</summary>
    public bool ClearReg(ScriptState st, int rid, long num, ReadOnlySpan<byte> name, RegDb? reference) =>
        IsStringVariable(name) ? SetRegStr(st, rid, num, name, [], reference) : SetRegNum(st, rid, num, name, 0, reference);

    /// <summary>conv_str_: the value as a string.</summary>
    public byte[] ConvStr(ScriptState st, int index)
    {
        GetVal(st, index);
        ref var data = ref st.Stack.Data[index];
        if (data.IsString) { }
        else if (data.IsInt)
        {
            data.Type = COp.C_STR;
            data.Str = Encoding.ASCII.GetBytes(data.Num.ToString(CultureInfo.InvariantCulture));
        }
        else if (data.IsReference)
        {
            data.Type = COp.C_CONSTSTR;
            data.Str = env.Str.GetStr(data.RefId);
        }
        else
        {
            host.Log("script:conv_str: cannot convert to string, defaulting to \"\"");
            data.Type = COp.C_CONSTSTR;
            data.Str = Empty;
        }
        return data.Str!;
    }

    /// <summary>conv_num_: the value as a number (labels keep their position).</summary>
    public long ConvNum(ScriptState st, int index)
    {
        GetVal(st, index);
        ref var data = ref st.Stack.Data[index];
        if (data.IsString)
        {
            // the result does not overflow or underflow, it is capped instead
            var num = StrToLL10(data.Str!, out var range);
            if (range) host.Log($"script:conv_num: {(num < 0 ? "underflow" : "overflow")} detected, capping value to {num}");
            data.Type = COp.C_INT;
            data.Num = num;
            data.Str = null;
        }
        return data.Num;
    }

    /// <summary>strtoll(s, nullptr, 10).</summary>
    internal static long StrToLL10(byte[] s, out bool range)
    {
        range = false;
        var i = 0;
        while (i < s.Length && CType.IsSpace(s[i])) i++;
        var neg = false;
        if (i < s.Length && s[i] is (byte)'+' or (byte)'-') { neg = s[i] == '-'; i++; }
        ulong acc = 0;
        var limit = neg ? (ulong)long.MaxValue + 1 : long.MaxValue;
        for (; i < s.Length && CType.IsDigit(s[i]); i++)
        {
            var digit = (ulong)(s[i] - '0');
            if (range) continue;
            if (acc > (limit - digit) / 10) { range = true; continue; }
            acc = acc * 10 + digit;
        }
        if (range) return neg ? long.MinValue : long.MaxValue;
        return neg ? unchecked(-(long)acc) : (long)acc;
    }

    // ------------------------------------------------------------------ operators

    /// <summary>op_3: test ? if_true : if_false.</summary>
    private void Op3(ScriptState st)
    {
        var top = st.Stack.Sp;
        GetVal(st, top - 3);
        var data = st.Stack.Data[top - 3];
        bool flag;
        if (data.IsString) flag = data.Str!.Length > 0 && data.Str[0] != 0; // "" -> false
        else if (data.IsInt) flag = data.Num != 0; // 0 -> false
        else
        {
            host.Log("script:op_3: invalid data for the ternary operator test");
            st.RemoveTop(-3, 0);
            st.PushNil();
            return;
        }
        st.Stack.PushCopy(st.Stack.Sp + (flag ? -2 : -1));
        st.RemoveTop(-4, -1);
    }

    /// <summary>op_2str: string comparisons and concatenation.</summary>
    private void Op2Str(ScriptState st, COp op, byte[] s1, byte[] s2)
    {
        int a;
        var cmp = s1.AsSpan().SequenceCompareTo(s2); // strcmp on bytes
        switch (op)
        {
            case COp.C_EQ: a = cmp == 0 ? 1 : 0; break;
            case COp.C_NE: a = cmp != 0 ? 1 : 0; break;
            case COp.C_GT: a = cmp > 0 ? 1 : 0; break;
            case COp.C_GE: a = cmp >= 0 ? 1 : 0; break;
            case COp.C_LT: a = cmp < 0 ? 1 : 0; break;
            case COp.C_LE: a = cmp <= 0 ? 1 : 0; break;
            case COp.C_ADD:
                st.PushStr([.. s1, .. s2]);
                return;
            default:
                Error(st, $"script:op2_str: unexpected string operator {op}");
                st.PushNil();
                st.State = ScriptRunState.End;
                return;
        }
        st.PushInt(a);
    }

    /// <summary>op_2num: number operators.</summary>
    private void Op2Num(ScriptState st, COp op, long i1, long i2)
    {
        long ret;
        switch (op)
        {
            case COp.C_AND: ret = i1 & i2; break;
            case COp.C_OR: ret = i1 | i2; break;
            case COp.C_XOR: ret = i1 ^ i2; break;
            case COp.C_LAND: ret = i1 != 0 && i2 != 0 ? 1 : 0; break;
            case COp.C_LOR: ret = i1 != 0 || i2 != 0 ? 1 : 0; break;
            case COp.C_EQ: ret = i1 == i2 ? 1 : 0; break;
            case COp.C_NE: ret = i1 != i2 ? 1 : 0; break;
            case COp.C_GT: ret = i1 > i2 ? 1 : 0; break;
            case COp.C_GE: ret = i1 >= i2 ? 1 : 0; break;
            case COp.C_LT: ret = i1 < i2 ? 1 : 0; break;
            case COp.C_LE: ret = i1 <= i2 ? 1 : 0; break;
            case COp.C_R_SHIFT: ret = i1 >> (int)i2; break; // C: undefined for i2 >= 64; C# masks the count
            case COp.C_L_SHIFT: ret = i1 << (int)i2; break;
            case COp.C_DIV:
            case COp.C_MOD:
                if (i2 == 0)
                {
                    Error(st, $"script:op_2num: division by zero detected op={op} i1={i1} i2={i2}");
                    st.PushNil();
                    st.State = ScriptRunState.End;
                    return;
                }
                ret = op == COp.C_DIV ? (i2 == -1 ? unchecked(-i1) : i1 / i2) : (i2 == -1 ? 0 : i1 % i2);
                break;
            default:
                bool overflow;
                try
                {
                    ret = op switch
                    {
                        COp.C_ADD => checked(i1 + i2),
                        COp.C_SUB => checked(i1 - i2),
                        COp.C_MUL => checked(i1 * i2),
                        _ => throw new InvalidOperationException(),
                    };
                    overflow = false;
                }
                catch (OverflowException)
                {
                    ret = 0;
                    overflow = true;
                }
                catch (InvalidOperationException)
                {
                    Error(st, $"script:op_2num: unexpected number operator {op} i1={i1} i2={i2}");
                    st.PushNil();
                    return;
                }
                if (overflow)
                {
                    Error(st, $"script:op_2num: overflow detected op={op} i1={i1} i2={i2}");
                    st.PushNil();
                    st.State = ScriptRunState.End;
                    return;
                }
                break;
        }
        st.PushInt(ret);
    }

    /// <summary>op_2: binary operators with int/string conversion for +.</summary>
    private void Op2(ScriptState st, COp op)
    {
        var sp = st.Stack.Sp;
        var leftIndex = sp - 2;
        var rightIndex = sp - 1;
        ScriptData leftref = default;
        leftref.Type = COp.C_NOP;

        if (st.Op2Ref)
        {
            if (st.Stack.Data[leftIndex].IsReference) leftref = st.Stack.Data[leftIndex];
            st.Op2Ref = false;
        }

        GetVal(st, leftIndex);
        GetVal(st, rightIndex);

        // automatic conversions
        if (op == COp.C_ADD)
        {
            var l = st.Stack.Data[leftIndex];
            var r = st.Stack.Data[rightIndex];
            if (l.IsInt && r.IsString) ConvStr(st, leftIndex); // convert int-string to string-string
            else if (l.IsString && r.IsInt) ConvStr(st, rightIndex); // convert string-int32 to string-string
        }

        var left = st.Stack.Data[leftIndex];
        var right = st.Stack.Data[rightIndex];
        if (left.IsString && right.IsString)
        {
            // ss => op_2str
            Op2Str(st, op, left.Str!, right.Str!);
            st.RemoveTop(leftref.Type == COp.C_NOP ? -3 : -2, -1); // pop the two values before the top one
            if (leftref.Type != COp.C_NOP) st.Stack.Data[leftIndex] = leftref;
        }
        else if (left.IsInt && right.IsInt)
        {
            // ii => op_2num
            st.RemoveTop(leftref.Type == COp.C_NOP ? -2 : -1, 0);
            Op2Num(st, op, left.Num, right.Num);
            if (leftref.Type != COp.C_NOP) st.Stack.Data[leftIndex] = leftref;
        }
        else
        {
            // invalid argument
            Error(st, $"script:op_2: invalid data for operator {op}");
            st.RemoveTop(-2, 0);
            st.PushNil();
            st.State = ScriptRunState.End;
        }
    }

    /// <summary>op_1: NEG, NOT, LNOT.</summary>
    private void Op1(ScriptState st, COp op)
    {
        var top = st.Stack.Sp - 1;
        GetVal(st, top);
        var data = st.Stack.Data[top];
        if (!data.IsInt)
        {
            // not a number
            Error(st, $"script:op_1: argument is not a number (op={op})");
            st.PushNil();
            st.State = ScriptRunState.End;
            return;
        }
        var i1 = data.Num;
        st.RemoveTop(-1, 0);
        i1 = op switch
        {
            COp.C_NEG => unchecked(-i1),
            COp.C_NOT => ~i1,
            _ => i1 == 0 ? 1 : 0,
        };
        st.PushInt(i1);
    }

    /// <summary>script_reportsrc: where the failing script lives (the NPC by st->oid).</summary>
    internal void ReportSrc(ScriptState st)
    {
        if (st.Oid == 0 || host is not Runtime.INpcScriptHost { Api: { } api }) return; // Can't report source.
        var r = api.Npc.Get(new RoServer.GameApi.CallContext(RoServer.GameApi.Caller.Npc(st.Oid)), st.Oid);
        if (!r.Ok || r.Value is not { } nd) return;
        var name = Encoding.Latin1.GetString(nd.Name.Bytes);
        host.Log(nd.Map is { } map
            ? $"Source (NPC): {name} at {map} ({nd.X},{nd.Y})"
            : $"Source (NPC): {name} (invisible/not on a map)");
    }

    private void Error(ScriptState st, string message)
    {
        st.LastError = message;
        host.Log(message);
    }

    /// <summary>script_rid2sd_: whether the attached player is online; ends the script when not.</summary>
    public bool Rid2Sd(ScriptState st, string func)
    {
        if (st.Rid != 0 && host.IsAttached(st.Rid)) return true;
        Fail(st, $"{func}: fatal error ! player not attached!");
        return false;
    }

    /// <summary>
    /// script_charid2sd_: the player given by the char id argument at <paramref name="loc"/>, or the
    /// attached one. The in-memory host knows players by one id, used for both (see IScriptHost.IsAttached).
    /// </summary>
    public bool CharId2Sd(ScriptState st, int loc, string func, out int rid)
    {
        if (st.HasData(loc))
        {
            rid = st.GetNum(loc);
            if (host.IsAttached(rid)) return true;
            Error(st, $"{func}: Player with char id '{rid}' is not found.");
            return false;
        }
        rid = st.Rid;
        return Rid2Sd(st, func);
    }

    /// <summary>For commands: an error that ends the script (ShowError + st->state = END).</summary>
    public void Fail(ScriptState st, string message)
    {
        Error(st, message);
        st.State = ScriptRunState.End;
    }
}
