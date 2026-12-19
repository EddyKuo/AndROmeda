// The script stat commands: statusup2 / traitstatusup / traitstatusup2 and needed_trait_point.
// Ported from rathena src/map/pc.cpp:8934-8965 (pc_statusup2), 8967-8997 (pc_need_trait_point),
// 8999-9020 (pc_maxtraitparameterincrease), 9034-9095 (pc_traitstatusup), 9097-9125 (pc_traitstatusup2) and
// clif.cpp:3833-3840 (clif_updatestatus SP_UPOW..SP_UCRT) (commit 1c33058), GPL-3.0.
// statusup and needed_status_point are Status/StatPoints.cs (Raise, NeedPoints).
// Left out: nothing of these functions (traitstatusup's achievement update is commented out in rathena too).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Status;

public static class ScriptStats
{
    /// <summary>SP_POW..SP_CRT, SP_UPOW, SP_TRAITPOINT (map.hpp:530-533).</summary>
    public const int Pow = 219, Crt = 224, UPow = 247, TraitPointSp = 231;

    public static bool IsTrait(int sp) => sp is >= Pow and <= Crt;

    /// <summary>pc_getstat for SP_POW..SP_CRT.</summary>
    public static int GetTrait(CharacterRow c, int sp) => sp switch
    {
        219 => c.Pow, 220 => c.Sta, 221 => c.Wis, 222 => c.Spl, 223 => c.Con, 224 => c.Crt, _ => -1,
    };

    /// <summary>pc_setstat for SP_POW..SP_CRT (no limits; the caller clamps).</summary>
    public static int SetTraitValue(CharacterRow c, int sp, int val) => SetTrait(c, sp, val);

    private static int SetTrait(CharacterRow c, int sp, int val)
    {
        var v = (short)Math.Clamp(val, short.MinValue, short.MaxValue);
        switch (sp)
        {
            case 219: c.Pow = v; break;
            case 220: c.Sta = v; break;
            case 221: c.Wis = v; break;
            case 222: c.Spl = v; break;
            case 223: c.Con = v; break;
            case 224: c.Crt = v; break;
            default: return -1;
        }
        return v;
    }

    private static int MaxTrait(Player p, GameData data, int sp) =>
        data.Jobs.Get(p.Character.Class) is { } job ? data.Jobs.MaxParameter(job, (Param)((int)Param.Pow + sp - Pow), data.Battle) : 0;

    /// <summary>pc_need_trait_point: one trait point per stat point.</summary>
    public static int NeedTraitPoints(Player p, GameData data, int sp, int val)
    {
        if (val == 0 || !IsTrait(sp)) return 0;
        var low = GetTrait(p.Character, sp);
        var max = MaxTrait(p, data, sp);
        if (low >= max && val > 0) return 0; // Official servers show '0' when max is reached
        var high = low + val;
        if (val < 0) (low, high) = (high, low);
        return Math.Max(0, high - low);
    }

    private static int MaxTraitIncrease(Player p, GameData data, int sp)
    {
        if (!IsTrait(sp)) return 0;
        var final = GetTrait(p.Character, sp);
        var b = final;
        var points = p.Character.TraitPoint;
        var max = MaxTrait(p, data, sp);
        while (final <= max && points >= 0) { points -= 1; final++; }
        final--;
        return final > b ? final - b : 0;
    }

    private static void Ack(Player p, int sp, bool ok, int val = 0) =>
        p.Send(new ZcStatusChangeAck { StatusId = (ushort)sp, Ok = (byte)(ok ? 1 : 0), Value = (byte)Math.Clamp(val, 0, 255) });

    private static void UpdateCost(Player p, GameData data, int sp)
    {
        if (IsTrait(sp))
            p.Send(new ZcStatusChange { StatusId = (ushort)(UPow + sp - Pow), Value = (byte)NeedTraitPoints(p, data, sp, 1) });
        else
            p.Send(new ZcStatusChange { StatusId = (ushort)(Sp.UStr + sp - Sp.Str), Value = (byte)StatPoints.NeedPoints(p, data, sp, 1) });
    }

    /// <summary>clif_updatestatus(SP_STR..SP_LUK / SP_POW..SP_CRT): the stat with its bonus.</summary>
    private static void UpdateValue(Player p, int sp)
    {
        if (IsTrait(sp)) EnterSequence.SendTraitStats(p);
        else EnterSequence.SendCoupleStats(p, p.Status);
    }

    /// <summary>pc_statusup2: the stat changes by val without spending points, capped to 1..max. Value = new stat.</summary>
    public static int StatusUp2(Player p, GameData data, int sp, int val)
    {
        if (sp < Sp.Str || sp > Sp.Luk)
        {
            Ack(p, sp, false);
            return 0;
        }
        var need = StatPoints.NeedPoints(p, data, sp, 1);
        var max = StatPoints.MaxParameter(p, data, sp); // set new value
        val = StatPoints.Set(p.Character, sp, Math.Clamp(StatPoints.Get(p.Character, sp) + val, 1, Math.Max(1, max)));
        StatusNotify.Recalc(p, data);
        // update increase cost indicator
        if (need != StatPoints.NeedPoints(p, data, sp, 1)) UpdateCost(p, data, sp);
        // update stat value
        Ack(p, sp, true, val);
        if (val > 255) UpdateValue(p, sp); // send after the 'ack' to override the truncated value
        return val;
    }

    /// <summary>pc_traitstatusup: spends trait points. Value = raised.</summary>
    public static bool TraitStatusUp(Player p, GameData data, int sp, int increase)
    {
        // check conditions
        if (!IsTrait(sp) || increase <= 0)
        {
            Ack(p, sp, false);
            return false;
        }
        // check limits
        var current = GetTrait(p.Character, sp);
        increase = Math.Clamp(increase, 0, MaxTraitIncrease(p, data, sp)); // cap to the maximum status points available
        if (increase <= 0 || current + increase > MaxTrait(p, data, sp))
        {
            Ack(p, sp, false);
            return false;
        }
        // check status points
        var needed = NeedTraitPoints(p, data, sp, increase);
        if (needed < 0 || needed > p.Character.TraitPoint) // Sanity check
        {
            Ack(p, sp, false);
            return false;
        }
        // set new values
        var final = SetTrait(p.Character, sp, current + increase);
        p.Character.TraitPoint -= needed;
        StatusNotify.Recalc(p, data);
        UpdateCost(p, data, sp); // update increase cost indicator
        EnterSequence.Par(p, TraitPointSp, p.Character.TraitPoint); // update statpoint count
        Ack(p, sp, true, final); // update stat value
        if (final > 255) UpdateValue(p, sp);
        return true;
    }

    /// <summary>pc_traitstatusup2: the trait changes by val without spending points, capped to 0..max. Value = new trait.</summary>
    public static int TraitStatusUp2(Player p, GameData data, int sp, int val)
    {
        if (!IsTrait(sp))
        {
            Ack(p, sp, false);
            return 0;
        }
        var need = NeedTraitPoints(p, data, sp, 1);
        var max = MaxTrait(p, data, sp); // set new value
        val = SetTrait(p.Character, sp, Math.Clamp(GetTrait(p.Character, sp) + val, 0, Math.Max(0, max)));
        StatusNotify.Recalc(p, data);
        // update increase cost indicator
        if (need != NeedTraitPoints(p, data, sp, 1)) UpdateCost(p, data, sp);
        // update stat value
        Ack(p, sp, true, val);
        if (val > 255) UpdateValue(p, sp); // send after the 'ack' to override the truncated value
        return val;
    }
}
