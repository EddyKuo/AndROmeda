// The third-job cases of status_change_start's checks and value setup, status_change_end and status_change_timer.
// Ported from rathena src/map/status.cpp (commit 1c33058), GPL-3.0; each job file names its lines. SkillStatusHooks.cs
// calls these, so the third-job files keep their statuses next to their skills.
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class ThirdJobHooks
{
    /// <summary>status_change_start's per-status checks: null = go on, false = the status fails, true = done.</summary>
    public static bool? Check(MapInstance map, Unit? src, Unit bl, int type, ref int val2, long tick, ScStart flag)
    {
        if (RangerSkills.Check(map, bl, type) is { } r) return r;
        if (ArchBishopSkills.Check(map, src, bl, type) is { } ab) return ab;
        if (WarlockSkills.Check(bl, type) is { } wl) return wl;
        if (RuneKnightSkills.Check(map, bl, type) is { } rk) return rk;
        if (ShadowChaserSkills.Check(map, bl, type, flag) is { } sch) return sch;
        if (GuillotineCrossSkills.Check(map, bl, type) is { } gc) return gc;
        if (ThirdJobHooks2.Check(map, src, bl, type, ref val2, tick, flag) is { } b) return b;
        if (TaekwonHooks.Check(map, bl, type, val2) is { } tk) return tk; // SC_SPIRIT's class check
        if (NinjaGunHooks.Check(map, src, bl, type) is { } ng) return ng; // SC_MADNESSCANCEL toggle, SC_C_MARKER
        return null;
    }

    /// <summary>status_change_start's val setup for the third-job statuses.</summary>
    public static void Start(MapInstance map, Unit? src, Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        RangerSkills.StartValues(type, ref val3, ref val4, ref tick, ref tickTime);
        ArchBishopSkills.StartValues(bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
        WarlockSkills.StartValues(src, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
        RuneKnightSkills.StartValues(map, src, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
        GuillotineCrossSkills.StartValues(bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
        SuraSkills.StartValues(bl, type, ref val1, ref val2, ref val3, ref val4);
        ShadowChaserSkills.StartValues(map, src, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
        ThirdJobHooks2.Start(map, src, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
        WindhawkSkills.StartValues(map, bl, type, val1, ref val2, ref val3); // SC_UNLIMIT, SC_WINDSIGN, SC_CALAMITYGALE, SC_WILD_WALK
        ThirdJobExtras.StartValues(map, src, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // fourth jobs
        ExpandedJobHooks.Start(type, val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // expanded jobs
        TaekwonHooks.Start(map, src, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // Taekwon family, Doram
        NinjaGunHooks.Start(map, src, bl, type, val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // Gunslinger / Ninja lines
    }

    /// <summary>status_change_end's third-job cases.</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        RangerSkills.Ended(map, bl, e);
        RuneKnightSkills.Ended(map, bl, e);
        GuillotineCrossSkills.Ended(map, bl, e);
        SuraSkills.Ended(map, bl, e);
        ShadowChaserSkills.Ended(bl, e);
        ThirdJobHooks2.Ended(map, bl, e);
        ThirdJobExtras.Ended(map, bl, e); // fourth jobs
        TaekwonHooks.Ended(map, bl, e); // Taekwon family, Doram
        ExpandedJobHooks.Ended(map, bl, e); // SC_BLESSING_OF_M_CREATURES
        NinjaGunHooks.Ended(map, bl, e); // SC_C_MARKER
    }

    /// <summary>status_change_end's third-job cases that only run when the duration runs out (tid != INVALID_TIMER).</summary>
    public static void TimedOut(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        WarlockSkills.TimedOut(map, bl, e, now);
        MinstrelSkills.TimedOut(map, bl, e, now); // SC_SOUNDBLEND hits again
        TroubadourSkills.TimedOut(map, bl, e, now); // SC_ROSEBLOSSOM blooms
        RebellionSkills.TimedOut(map, bl, e); // SC_H_MINE drops its mine
    }

    /// <summary>status_change_timer: the next interval in ms, 0 to end it, null when no third-job status handles it.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        if (RangerSkills.Tick(map, bl, e) is { } r) return r;
        if (ArchBishopSkills.Tick(map, bl, e) is { } ab) return ab;
        if (WarlockSkills.Tick(map, bl, e, now) is { } wl) return wl;
        if (RuneKnightSkills.Tick(map, bl, e) is { } rk) return rk;
        if (GuillotineCrossSkills.Tick(map, bl, e) is { } gc) return gc;
        if (ShadowChaserSkills.Tick(map, bl, e) is { } sch) return sch;
        if (ThirdJobHooks2.Tick(map, bl, e, now) is { } b) return b;
        if (ThirdJobExtras.Tick(map, bl, e, now) is { } fourth) return fourth;
        if (ExpandedJobHooks.Tick(map, bl, e, now) is { } expanded) return expanded;
        if (TaekwonHooks.Tick(map, bl, e, now) is { } tk) return tk; // Taekwon family, Doram
        if (NinjaGunHooks.Tick(map, bl, e) is { } ng) return ng; // SC_MEIKYOUSISUI, SC_KAGEMUSYA, SC_C_MARKER
        return null;
    }
}
