// Sitting and standing of players. Ported from rathena src/map/clif.cpp:11696-11800 (clif_parse_ActionRequest_sub, the
// DMG_SIT_DOWN / DMG_STAND_UP cases), 5326-5360 (clif_sitting, clif_standing), src/map/pc.hpp:1149-1151 (pc_setsit,
// pc_issit), src/map/pc.cpp:13099-13119 (pc_setstand), 9692-9695 (pc_damage stands the player up), 9874-9876 (pc_dead
// drops the sit icon), src/map/skill.cpp:10821-10865 (skill_sit: the EFST_SIT icon and the area counts) (commit 1c33058),
// GPL-3.0.
// The sit state is vd.dead_sit 2: it shows in the unit packets (Player.AppearPacket), stops walking (unit_can_move,
// MapInstance.WalkTo), halves the natural regen interval and turns on the sitting skill regen (Status/NaturalHeal.cs),
// counts for Gangster's Paradise (Skills/RogueSkills.SkillSit) and rules out an ensemble partner (Skills/BardSkills.cs).
// SC_SITDOWN_FORCE / SC_BANANA_BOMB_SITDOWN keep the player down (pc.cpp:13104-13105, status.cpp:12098-12105 and
// 13891-13895: ForceDown / ForceUp), a self SC_GRAVITATION blocks sitting (clif.cpp:11754-11758; db/re/status.yml has no
// SC_GRAVITATION, so in Renewal it never starts and the check never applies), the Taekwon rest
// counts in skill_sit (Skills/RogueSkills.cs).
// IDLE_SIT updates the idle time (clif.cpp:11765-11766, 11792-11793; Units/PlayerIdle.cs).
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Units;

public static class Sitting
{
    public const int EfstSit = 622; // status.hpp EFST_SIT
    private const int OptStoneWait = 6, OptBurning = 7;

    /// <summary>pc_issit.</summary>
    public static bool IsSitting(Player p) => p.SkillState.Sitting;

    /// <summary>pc_setsit: stop walking and attacking, dead_sit 2.</summary>
    public static void SetSit(MapInstance map, Player p)
    {
        Combat.StopWalking(map, p, StopFlag.FixPos | StopFlag.MoveFullCell);
        Combat.StopAttack(map, p);
        p.SkillState.Sitting = true;
    }

    /// <summary>pc_setstand: false when SC_SITDOWN_FORCE / SC_BANANA_BOMB_SITDOWN keeps the player down.</summary>
    public static bool SetStand(MapInstance map, Player p, bool force)
    {
        if (!force && map.Data?.StatusChanges is { } scdb && (Has(p, scdb, "SITDOWN_FORCE") || Has(p, scdb, "BANANA_BOMB_SITDOWN")))
            return false; // Cannot stand yet
        if (map.Data?.StatusChanges.IdOf("TENSIONRELAX") is >= 0 and var relax) StatusChange.End(map, p, relax);
        StatusChange.Icon(map, p, EfstSit, false, 0, 0, 0, 0);
        Standing(map, p); // Inform area PC is standing
        // Reset sitting tick.
        var r = RegenState.Of(p);
        r.SitTickHp = r.SitTickSp = 0;
        p.SkillState.Sitting = false; // dead_sit = 0 (a dead player stays dead: IsDead is kept apart)
        return true;
    }

    /// <summary>clif_sitting: ZC_NOTIFY_ACT type 2 to the area, then a disguise's copy to the player (clif.cpp:5337-5345).</summary>
    public static void NotifySit(MapInstance map, Player p)
    {
        map.SendArea(p.X, p.Y, new ZcNotifyAct { SrcId = p.Id, Type = (byte)DamageType.SitDown });
        if (p.Disguise != 0) p.Send(new ZcNotifyAct { SrcId = (int)Disguise.SelfId(p), Type = (byte)DamageType.SitDown });
    }

    /// <summary>clif_standing: ZC_NOTIFY_ACT type 3 to the area, then a disguise's copy to the player (clif.cpp:5351-5359).</summary>
    public static void Standing(MapInstance map, Player p)
    {
        map.SendArea(p.X, p.Y, new ZcNotifyAct { SrcId = p.Id, Type = (byte)DamageType.StandUp });
        if (p.Disguise != 0) p.Send(new ZcNotifyAct { SrcId = (int)Disguise.SelfId(p), Type = (byte)DamageType.StandUp });
    }

    /// <summary>sc.cant.interact: a status with the NoInteract state (statuses that don't let the player sit / stand).</summary>
    public static bool CantInteract(MapInstance map, Player p) =>
        map.Data is { } data && p.Sc.All.Any(e => data.StatusChanges.Get(e.Type)?.States.Contains("NoInteract") == true);

    /// <summary>DMG_SIT_DOWN from CZ_REQUEST_ACT (the block_action check is done by the caller).</summary>
    public static void SitDown(MapInstance map, Player p)
    {
        var data = map.Data!;
        if (data.Battle.Get("basic_skill_check", 1) != 0 && SkillTree.Check(p, NvBasic) < 3 && SkillTree.Check(p, SuBasicSkill) < 1)
        {
            UnitSkill.Fail(p, NvBasic, SkillFail.Level, 2);
            return;
        }
        if (IsSitting(p))
        {
            NotifySit(map, p); // Bugged client? Just refresh them.
            return;
        }
        if (p.Cast.Casting || (p.Sc.Opt1 != 0 && p.Sc.Opt1 != OptStoneWait && p.Sc.Opt1 != OptBurning)) return;
        if (data.StatusChanges.IdOf("DANCING") is >= 0 and var dancing && p.Sc.Has(dancing)) return; // No sitting during these states either.
        if (data.StatusChanges.IdOf("GRAVITATION") is >= 0 and var grav && p.Sc.Get(grav) is { Val3: BctSelf }) return; // clif.cpp:11756
        PlayerIdle.Touch(p, PlayerIdle.Sit, data.Battle);
        SetSit(map, p);
        SkillSit(map, p, true);
        NotifySit(map, p);
    }

    /// <summary>DMG_STAND_UP from CZ_REQUEST_ACT.</summary>
    public static void StandUp(MapInstance map, Player p)
    {
        if (!IsSitting(p))
        {
            Standing(map, p); // Bugged client? Just refresh them.
            return;
        }
        if (p.Sc.Opt1 != 0 && p.Sc.Opt1 != OptStoneWait && p.Sc.Opt1 != OptBurning) return;
        if (SetStand(map, p, false))
        {
            PlayerIdle.Touch(p, PlayerIdle.Sit, map.Data?.Battle);
            SkillSit(map, p, false);
            Standing(map, p);
        }
    }

    /// <summary>pc_damage: a sitting player that loses HP to someone stands up.</summary>
    public static void Hit(MapInstance map, Player p)
    {
        if (!IsSitting(p)) return;
        SetStand(map, p, true);
        SkillSit(map, p, false);
    }

    /// <summary>pc_dead: the sit icon goes and dead_sit becomes 1.</summary>
    public static void Died(MapInstance map, Player p)
    {
        if (!IsSitting(p)) return;
        StatusChange.Icon(map, p, EfstSit, false, 0, 0, 0, 0);
        p.SkillState.Sitting = false; // pc_setdead; skill_sit is not run (gangsterparadise stays as in rathena)
    }

    private static bool Has(Player p, Data.StatusDb db, string name) => db.IdOf(name) is >= 0 and var id && p.Sc.Has(id);

    /// <summary>SC_SITDOWN_FORCE / SC_BANANA_BOMB_SITDOWN start: a standing player sits (status.cpp:12098-12105).</summary>
    public static void ForceDown(MapInstance map, Player p)
    {
        if (IsSitting(p)) return;
        SetSit(map, p);
        SkillSit(map, p, true);
        NotifySit(map, p);
    }

    /// <summary>SC_SITDOWN_FORCE / SC_BANANA_BOMB_SITDOWN end: the player stands (status.cpp:13891-13895).</summary>
    public static void ForceUp(MapInstance map, Player p)
    {
        if (IsSitting(p) && SetStand(map, p, false)) SkillSit(map, p, false);
    }

    /// <summary>skill_sit: the EFST_SIT icon, then Gangster's Paradise counts.</summary>
    public static void SkillSit(MapInstance map, Player p, bool sitting) => RogueSkills.SkillSit(map, p, sitting);
}
