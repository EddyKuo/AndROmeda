// The second-job cases of status_change_start's value setup, status_change_end and status_change_timer. Ported from
// rathena src/map/status.cpp (commit 1c33058), GPL-3.0; each case names its lines. StatusChange.cs calls these for the
// types it does not handle itself, so the job files keep their statuses next to their skills.
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class SkillStatusHooks
{
    /// <summary>status_change_start's val setup (status.cpp:10840-11680) for the second-job statuses.</summary>
    public static void Start(MapInstance map, Unit? src, Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case MonkSc.ExplosionSpirits: // status.cpp:11127-11129
                val2 = 75 + 25 * val1; // CRI bonus
                break;
            case SageSc.MagicRod or SageSc.AutoSpell or SageSc.Volcano or SageSc.Deluge or SageSc.ViolentGale:
                SageSkills.StartValues(type, ref val1, ref val2, ref val3, ref val4);
                break;
            case StripSc.StripWeapon or StripSc.StripShield or StripSc.StripArmor or StripSc.StripHelm: // status.cpp:10968-10983
                EquipBreak.StartValues(bl, type, ref val2);
                break;
            case RogueSc.CloseConfine2 or RogueSc.CloseConfine:
                RogueSkills.StartValues(map, src, bl, type, ref val1, ref val2, ref val3, tick);
                break;
            case Devotion.Sc: // status.cpp:11460-11480
                Devotion.Started(map, bl, val1);
                break;
            case var song when BardSkills.HasStartValues(song):
                BardSkills.StartValues(map, type, ref val1, ref val2, ref val3);
                break;
        }
        ClassicGapSkills.StartValues(type, ref val4, ref tick, ref tickTime); // SC_AUTOBERSERK, SC_HELPANGEL
        LordKnightSkills.Start(map, src, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // Lord Knight statuses
        PaladinSkills.Start(map, bl, type, ref val2, ref val4, ref tick, ref tickTime); // SC_SACRIFICE, SC_GOSPEL
        ThirdJobHooks.Start(map, src, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // third-job statuses
        ClownSkills.StartValues(map, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // Marionette, SC_DANCING
        ThirdJobGapSkills.StartValues(map, bl, type, val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // Full Throttle, Illusion Doping
        HighWizardSkills.StartValues(type, val1, ref val3); // SC_MAGICPOWER (status.cpp:10923-10924)
        HomunSkills.StartValues(bl, type, ref val2, ref val3, ref val4); // SC_ASH (status.cpp:12443-12454)
        HomunBasicSkills.StartValues(bl, type, val1, ref val2, ref val3, ref val4); // SC_AVOID .. SC_CHANGE (status.cpp:11672-11732)
        HomunSSkills.StartValues(src, bl, type, val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // MH_* (status.cpp:12379-12441)
        ProfessorSkills.StartValues(type, val1, ref val2, ref val3, ref tick); // SC_MEMORIZE, SC_MINDBREAKER, SC_DOUBLECAST
        WhitesmithSkills.StartValues(type, val1, ref val2, ref val3); // SC_MELTDOWN (status.cpp:11626-11629)
        if (!SniperSkills.StartValues(type, val1, ref val2, ref val3) // SC_TRUESIGHT, SC_WINDWALK (status.cpp:11347-11349, 11630-11633)
            && !AssassinCrossSkills.StartValues(bl, type, val1, ref val2, val3, ref tick)) // SC_EDP, SC_SUB_WEAPONPROPERTY of ASC_EDP
            StalkerSkills.StartValues(map, bl, type, val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // SC_CHASEWALK, SC_REJECTSWORD
        if (map.Data is { } data && type == data.StatusChanges.IdOf("SC_ELEMENTALCHANGE")) // status.cpp:10937-10948
            SageSkills.ElementalChangeValues(map, ref val1, ref val2, ref val3);
        NpcStatusSkills.StartValues(map, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // monster statuses (Skills/NpcStatusSkills.cs)
        if (bl is Player fsd && IsSitdownForce(map, type)) Sitting.ForceDown(map, fsd); // status.cpp:12098-12105
    }

    /// <summary>SC_SITDOWN_FORCE or SC_BANANA_BOMB_SITDOWN.</summary>
    private static bool IsSitdownForce(MapInstance map, int type) =>
        map.Data is { } d && type >= 0 && (type == d.StatusChanges.IdOf("SITDOWN_FORCE") || type == d.StatusChanges.IdOf("BANANA_BOMB_SITDOWN"));

    /// <summary>
    /// status_change_start's per-status checks before the cures (status.cpp:10300-10430) for the second-job statuses:
    /// null = go on, false = the status fails, true = done without starting it.
    /// </summary>
    public static bool? Check(MapInstance map, Unit? src, Unit bl, int type, ref int val2, long tick, ScStart flag)
    {
        if (EquipBreak.CheckStart(map, bl, type, ref val2, tick, flag) is { } strip) return strip;
        if (type == RogueSc.CloseConfine2) return RogueSkills.CheckCloseConfine(map, bl, val2);
        if (LordKnightSkills.Check(bl, type, ref val2) is { } lk) return lk; // SC_JOINTBEAT stacking (status.cpp:10795-10799)
        if (PaladinSkills.Check(map, bl, type) is { } pa) return pa; // SC_GOSPEL (status.cpp:10727-10771)
        if (ClownSkills.Check(map, bl, type, val2) is { } coma) return coma; // SC_COMA (status.cpp:11483-11486)
        return ThirdJobHooks.Check(map, src, bl, type, ref val2, tick, flag);
    }

    /// <summary>status_change_end's per-status cases (status.cpp:13470-13760).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case MonkSc.BladeStop: // status.cpp:13618-13630
                MonkSkills.BladeStopEnded(map, bl, e);
                break;
            case MonkSc.Combo: // status.cpp:13697-13699
                Combo.ToggleInf(map, bl, e.Val1, 0);
                break;
            case RogueSc.CloseConfine2 or RogueSc.CloseConfine: // status.cpp:13675-13700
                RogueSkills.CloseConfineEnded(map, bl, e);
                break;
            case Devotion.Sc or Sc.Defender or Sc.ReflectShield or Sc.AutoGuard: // status.cpp:13566-13597
                Devotion.Ended(map, bl, e);
                break;
        }
        ClassicGapSkills.Ended(map, bl, e); // SC_AUTOBERSERK ends its SC_PROVOKE (status.cpp:13560-13563)
        LordKnightSkills.Ended(map, bl, e); // status.cpp:13714-13729
        PaladinSkills.Ended(map, bl, e); // status.cpp:13730-13737
        ThirdJobHooks.Ended(map, bl, e);
        ClownSkills.Ended(map, bl, e); // Marionette, SC_DANCING
        ThirdJobGapSkills.Ended(map, bl, e); // SC_FULL_THROTTLE -> SC_REBOUND
        Units.HomunTime.Ended(map, bl, e); // status.cpp:13999-14002 (SC_HOMUN_TIME)
        HomunSSkills.Ended(map, bl, e); // SC_GRANITIC_ARMOR, SC_OVERED_BOOST, a homunculus's SC_COMBO
        GuildActiveSkills.Ended(map, e); // the master's guild aura status takes its unit (status.cpp:13758-13767)
        NpcStatusSkills.Ended(map, bl, e); // SC_KEEPING / SC_BARRIER, SC_STOP (status.cpp:13520-13527, 13790-13804)
        if (bl is Player fsd && IsSitdownForce(map, e.Type)) Sitting.ForceUp(map, fsd); // status.cpp:13891-13895
    }

    /// <summary>The per-status switch run after the calc (status.cpp:13247-13253): SC_BERSERK's heal.</summary>
    public static void AfterStart(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        LordKnightSkills.AfterStart(map, bl, e);
        TaekwonHooks.AfterStart(map, bl, e); // SC_SPIRIT rebuilds the skill tree (status.cpp:3769)
    }

    /// <summary>status_change_timer for the second-job interval statuses: the next interval in ms, 0 to end, null = not handled.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now) =>
        ProfessorSkills.Tick(bl, e) ?? ClassicGapSkills.Tick(map, bl, e, now) ?? StalkerSkills.Tick(map, bl, e) ?? LordKnightSkills.Tick(map, bl, e) ?? PaladinSkills.Tick(map, bl, e) ?? ClownSkills.Tick(map, bl, e) ?? ThirdJobGapSkills.Tick(map, bl, e) ?? ThirdJobHooks.Tick(map, bl, e, now) ?? NpcStatusSkills.Tick(map, bl, e) ?? HomunSSkills.Tick(map, bl, e); // SC_AUTOBERSERK, SC_HELPANGEL first
}
