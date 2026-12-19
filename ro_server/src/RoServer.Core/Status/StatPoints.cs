// Spending status points. Ported from rathena src/map/pc.cpp (commit 1c33058),
// GPL-3.0: pc_statusup (8880-8925), pc_need_status_point (8809),
// pc_maxparameterincrease (8841), pc_getstat/pc_setstat.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Status;

public static class StatPoints
{
    public static int Get(CharacterRow c, int sp) => sp switch
    {
        Sp.Str => c.Str, Sp.Agi => c.Agi, Sp.Vit => c.Vit, Sp.Int => c.Int, Sp.Dex => c.Dex, Sp.Luk => c.Luk, _ => -1,
    };

    /// <summary>pc_setstat: returns the value stored (clamped to 1..short.MaxValue).</summary>
    public static int Set(CharacterRow c, int sp, int value)
    {
        var v = (short)Math.Clamp(value, 1, short.MaxValue);
        switch (sp)
        {
            case Sp.Str: c.Str = v; break;
            case Sp.Agi: c.Agi = v; break;
            case Sp.Vit: c.Vit = v; break;
            case Sp.Int: c.Int = v; break;
            case Sp.Dex: c.Dex = v; break;
            case Sp.Luk: c.Luk = v; break;
            default: return 0;
        }
        return v;
    }

    public static int MaxParameter(Player p, GameData data, int sp) =>
        data.Jobs.Get(p.Character.Class) is { } job ? data.Jobs.MaxParameter(job, (Param)(sp - Sp.Str), data.Battle) : 0;

    /// <summary>pc_need_status_point.</summary>
    public static int NeedPoints(Player p, GameData data, int sp, int val)
    {
        if (val == 0) return 0;
        var low = Get(p.Character, sp);
        var max = MaxParameter(p, data, sp);
        if (low >= max && val > 0) return 0; // official servers show 0 once the max is reached
        var high = low + val;
        if (val < 0) (low, high) = (high, low);
        var cost = 0;
        for (; low < high; low++) cost += StatusCalcPort.RaiseCost(low);
        return cost;
    }

    /// <summary>pc_maxparameterincrease.</summary>
    public static int MaxIncrease(Player p, GameData data, int sp)
    {
        var b = Get(p.Character, sp);
        var final = b;
        var points = p.Character.StatusPoint;
        var max = MaxParameter(p, data, sp);
        while (final <= max && points >= 0) { points -= StatusCalcPort.RaiseCost(final); final++; }
        final--;
        return final > b ? final - b : 0;
    }

    /// <summary>pc_statusup (client CZ_STATUS_CHANGE).</summary>
    public static bool Raise(Player p, GameData data, int sp, int increase)
    {
        void Ack(bool ok, int val = 0) => p.Send(new ZcStatusChangeAck { StatusId = (ushort)sp, Ok = (byte)(ok ? 1 : 0), Value = (byte)Math.Clamp(val, 0, 255) });
        if (sp < Sp.Str || sp > Sp.Luk || increase <= 0) { Ack(false); return false; }
        var current = Get(p.Character, sp);
        increase = Math.Clamp(increase, 0, MaxIncrease(p, data, sp));
        if (increase <= 0 || current + increase > MaxParameter(p, data, sp)) { Ack(false); return false; }
        var need = NeedPoints(p, data, sp, increase);
        if (need < 0 || need > p.Character.StatusPoint) { Ack(false); return false; }
        var final = Set(p.Character, sp, current + increase);
        p.Character.StatusPoint -= need;
        StatusNotify.Recalc(p, data);
        p.Send(new ZcStatusChange { StatusId = (ushort)(Sp.UStr + sp - Sp.Str), Value = (byte)NeedPoints(p, data, sp, 1) });
        EnterSequence.Par(p, Sp.StatusPoint, p.Character.StatusPoint);
        Ack(true, final);
        Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.GoalStatus, final); // pc.cpp:8917
        return true;
    }
}
