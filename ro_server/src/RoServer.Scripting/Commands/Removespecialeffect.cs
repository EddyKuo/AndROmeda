// Ported from rathena src/map/script.cpp BUILDIN_FUNC(removespecialeffect) (removespecialeffect and
// removespecialeffect2), BUILDIN_FUNC(isnpccloaked), BUILDIN_FUNC(enableitemuse) / BUILDIN_FUNC(disableitemuse) and
// 16722-16764 (BUILDIN_FUNC(isequippedcnt)) (commit 1c33058), GPL-3.0.
// Left out: the EF_MAX upper bound of the effect id.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>removespecialeffect &lt;effect&gt;{,&lt;send_target&gt;{,"&lt;NPC Name&gt;"}}; removespecialeffect2 &lt;effect&gt;{,&lt;send_target&gt;{,"&lt;Player Name&gt;"}};</summary>
public sealed class Removespecialeffect : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["removespecialeffect", "removespecialeffect2"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var command = st.FuncName;
        var effect = st.GetNum(2);
        if (effect <= Specialeffect.EfNone)
        {
            h.Log($"buildin_{command}: unsupported effect id {effect}.");
            return false;
        }
        var target = Specialeffect.Target(st.GetOptNum(3, 2));
        int src;
        CallContext ctx;
        if (command == "removespecialeffect")
        {
            src = st.Oid;
            if (st.HasData(4))
            {
                var name = st.GetLatin1(4);
                src = NpcCommand.NpcByName(st, h, name);
                if (src == 0)
                {
                    h.Log($"buildin_{command}: unknown npc {name}.");
                    return false;
                }
            }
            if (target == NpcTalkTarget.Self && !st.Vm.Rid2Sd(st, "buildin_" + command)) return false;
            ctx = NpcCommand.Ctx(st);
        }
        else
        {
            var cid = NpcCommand.Nick2Sd(st, h, 4);
            if (cid == 0) return false;
            ctx = UnitCommand.For(st, cid);
            src = h.Api!.Player.Get(ctx, cid) is { Ok: true } p ? p.Value!.AccountId : 0;
            if (target == NpcTalkTarget.Self) ctx = UnitCommand.For(st, cid);
        }
        h.Api!.Unit.RemoveEffect(ctx, src, effect, target);
        return true;
    }
}

/// <summary>isnpccloaked({"&lt;npc name&gt;"{,&lt;char id&gt;}})</summary>
public sealed class Isnpccloaked : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["isnpccloaked"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var npc = st.Oid;
        if (st.HasData(2))
        {
            var name = st.GetLatin1(2);
            npc = NpcCommand.NpcByName(st, h, name);
            if (npc == 0)
            {
                h.Log($"buildin_isnpccloaked: {name} is a non-existing NPC.");
                return false;
            }
        }
        if (!st.Vm.CharId2Sd(st, 3, "buildin_isnpccloaked", out var cid)) return false;
        st.PushInt(h.Api!.Unit.IsNpcCloaked(UnitCommand.For(st, cid), npc) is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}

/// <summary>enable_items; / disable_items;</summary>
public sealed class Enable_items : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["enable_items", "disable_items"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (st.Rid != 0 && st.Vm.Host.IsAttached(st.Rid)) h.Api!.Unit.SetItemUse(NpcCommand.Ctx(st), st.FuncName == "enable_items");
        return true;
    }
}

/// <summary>isequippedcnt(&lt;item id&gt;{,&lt;item id&gt;{,...}})</summary>
public sealed class Isequippedcnt : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["isequippedcnt"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid))
        {
            st.PushInt(0);
            return true;
        }
        var ids = new List<int>();
        for (var i = 2; st.HasData(i); i++)
        {
            var id = st.GetNum(i);
            if (id <= 0 || ids.Contains(id)) continue;
            ids.Add(id);
        }
        st.PushInt(h.Api!.Unit.EquippedCount(NpcCommand.Ctx(st), ids) is { Ok: true } r ? r.Value : 0);
        return true;
    }
}
