// Guild skills a guild master casts: GD_EMERGENCYCALL and GD_ITEMEMERGENCYCALL. Ported from rathena src/map/pc.cpp:7341-7345
// (pc_checkskill: guild skills come from the guild), src/map/skill.cpp:956-966 (skill_isNotOk: battle_config.emergency_call),
// 8643-8661 (skill_check_condition_castbegin: guild master only) and 4488-4529 (skill_castend_nodamage_id) (commit 1c33058), GPL-3.0.
// sd->status.disable_call (skill.cpp:4512-4513) is CharacterRow.DisableCall, set by CZ_CONFIG.
// Left out: GD_BATTLEORDER / GD_REGENERATION / GD_RESTORE and the
// charge-shout skills; the renewal skill_blockpc_start is the cooldown UnitSkill already starts after every cast.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class GuildActiveSkills
{
    public const int GD_EMERGENCYCALL = 10013, GD_ITEMEMERGENCYCALL = 10015;

    public static void Register(Action<SkillImpl> add)
    {
        add(new EmergencyCall(GD_EMERGENCYCALL));
        add(new EmergencyCall(GD_ITEMEMERGENCYCALL));
    }

    /// <summary>SKILL_CHK_GUILD: GD_SKILLBASE up to MAX_GUILDSKILL.</summary>
    public static bool IsGuildSkill(int skillId) =>
        skillId >= Data.GuildDb.SkillBase && skillId < Data.GuildDb.SkillBase + Data.GuildDb.MaxGuildSkill;

    /// <summary>pc_checkskill for a guild skill: guild_checkskill of the player's guild, 0 without one.</summary>
    public static int Level(Player p, int skillId)
    {
        if (p.Character.GuildId is not > 0 || p.GuildState.Guild is not { } g || p.Map?.World is not { } w) return 0;
        return w.Guilds.Read(() => g.SkillLevel(skillId));
    }

    public sealed class EmergencyCall(int skillId) : SkillImpl(skillId)
    {
        // the 3x3 ring the members land on, then the caster's own cell
        private static readonly int[] Dx = [-1, 1, 0, 0, -1, 1, -1, 1, 0];
        private static readonly int[] Dy = [0, 0, 1, -1, 1, -1, -1, 1, 0];

        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (map.World is not { } w) return false;
            var st = p.SkillState;
            var fromItem = st.SkillItem == SkillId && !st.SkillItemKeepRequirement; // item skills skip skill_isNotOk's map rules
            if (!fromItem && !UnitSkill.SkillUnconditional(map, p))
            {
                // skill_isNotOk: emergency_call 1/2 = outside/during WoE, 4/8 = off/on GvG maps, 16 = not on nowarpto maps but castles
                var cfg = map.Data!.Battle.Get("emergency_call", 11);
                var agit = w.Guilds.AgitActive(Data.WoeType.FirstEdition) || w.Guilds.AgitActive(Data.WoeType.SecondEdition)
                    || w.Guilds.AgitActive(Data.WoeType.ThirdEdition);
                if ((cfg & (agit ? 2 : 1)) == 0 || (cfg & (WoeBattle.FlagGvg2(w, map.Name) ? 8 : 4)) == 0
                    || ((cfg & 16) != 0 && w.MapFlags.On(map.Name, MapFlags.NoWarpTo)
                        && !(w.MapFlags.On(map.Name, MapFlags.GvgCastle) || w.MapFlags.On(map.Name, MapFlags.GvgTeCastle))))
                {
                    UnitSkill.Fail(p, SkillId);
                    return false;
                }
            }
            // other checks were already done in skill_isNotOk()
            return p.Character.GuildId is > 0 && p.GuildState.MasterFlag;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            if (map.World is not { } w) return;
            var sd = src as Player;
            var gid = sd?.Character.GuildId ?? 0;
            if (gid is not > 0 || w.Guilds.Find(gid) is not { } g) return;
            var calls = SkillId == GD_ITEMEMERGENCYCALL ? lv switch { 1 => 7, 2 => 12, 3 => 20, _ => 0 } : 0;
            UnitSkill.NoDamage(map, src, bl, SkillId, lv);
            var members = w.Guilds.Read(() => g.Members.Take(g.MaxMember).Select(m => m.Sd).ToList());
            var dx = (int[])Dx.Clone();
            var dy = (int[])Dy.Clone();
            var groups = map.Data!.Groups;
            int j = 0, called = 0;
            for (var i = 0; i < members.Count && (calls == 0 || called < calls); i++, j++)
            {
                if (j > 8) j = 0;
                if (members[i] is not { } dst || dst == sd || Items.Autotrade.IsOn(dst) || dst.IsDead) continue;
                if (dst.Character.DisableCall) continue; // /call off (skill.cpp:4512-4513)
                var at = dst.Map?.Name;
                if (at is null) continue;
                if (w.MapFlags.On(at, MapFlags.NoWarp) && !WoeBattle.FlagGvg2(w, at)) continue;
                if (!Api.GameApiFacade.JobCanEnterMap(w, map.Name, dst.Character.Class, groups.Level(dst.GroupId))) continue;
                if (!map.Cells.Walkable(src.X + dx[j], src.Y + dy[j])) dx[j] = dy[j] = 0; // CELL_CHKNOREACH
                int tx = src.X + dx[j], ty = src.Y + dy[j];
                // pc_setpos CLR_RESPAWN. A member on another map is moved by that map's actor (a map actor never
                // Asks another one, review I1), so it is posted there and runs if the member is still on it.
                if (dst.Map == map) _ = w.WarpAsync(dst, map.Name, tx, ty, map.Random);
                else if (dst.Map is { } there) there.Actor.Post(() => { if (dst.Map == there) _ = w.WarpAsync(dst, map.Name, tx, ty, there.Random); });
                called++;
            }
        }
    }

    // ---- Guild auras: GD_LEADERSHIP, GD_GLORYWOUNDS, GD_SOULCOLD, GD_HAWKEYES. Ported from rathena (commit 1c33058),
    //  GPL-3.0: guild.cpp guild_guildaura_refresh 1786-1803 (battle_config.guild_aura, the unit on the master, the master's
    //  status with val4 = the group), guild_skillupack 1767-1775 and clif.cpp:11119-11124 / pc.cpp:10157-10162 (refreshed
    //  on a skill level up, on each map load and on revive); skill.cpp skill_unitsetting 6052-6056 and 6174 (state.guildaura:
    //  the unit never expires, skill_unit_timer_sub 12218), skill_unit_onplace 6695-6700 (a guild mate in it gets the status,
    //  val4 0), skill_unit_onleft 7790-7795 (and loses it when out); clif.cpp:5439-5440 (aura units are not shown);
    //  map.cpp:618-627 (the unit moves with the master); status.cpp:10788-10794 (a member's copy cannot replace the
    //  master's), 13758-13767 (the master's status ending removes the unit), 14913-14918 (no time limit),
    //  status_calc_str 6767-6768, agi 6840-6841, vit 6913-6914, dex 7054-7055 (+val1).
    // The cells follow the master in his map_moveblock (MoveWithMaster, from MapInstance.MoveCell; order46), not on the
    // unit timer.
    // Left out: guild.cpp:2335-2350 (a new guild master: the old master's auras go when the map reloads, not at once).
    public const int GD_LEADERSHIP = 10006, GD_GLORYWOUNDS = 10007, GD_SOULCOLD = 10008, GD_HAWKEYES = 10009;
    public const int UntGdLeadership = 0xc1, UntGdGlorywounds = 0xc2, UntGdSoulcold = 0xc3, UntGdHawkeyes = 0xc4;
    /// <summary>sc_type SC_LEADERSHIP .. SC_HAWKEYES (status.hpp).</summary>
    public const int ScLeadership = 508, ScGlorywounds = 509, ScSoulcold = 510, ScHawkeyes = 511;
    private static readonly int[] Auras = [GD_LEADERSHIP, GD_GLORYWOUNDS, GD_SOULCOLD, GD_HAWKEYES];

    internal static bool IsAura(SkillUnitGroup g) => g.SkillId is >= GD_LEADERSHIP and <= GD_HAWKEYES;
    internal static bool IsAuraSc(int type) => type is >= ScLeadership and <= ScHawkeyes;

    /// <summary>The four guild_guildaura_refresh calls of a guild master (map load, revive).</summary>
    public static void RefreshAuras(MapInstance map, Player sd)
    {
        if (!sd.GuildState.MasterFlag || sd.Character.GuildId is not > 0) return;
        foreach (var id in Auras) RefreshAura(map, sd, id, Level(sd, id));
    }

    /// <summary>guild_guildaura_refresh (guild.cpp:1786-1803).</summary>
    public static void RefreshAura(MapInstance map, Player sd, int skillId, int lv)
    {
        if (map.World is not { } w) return;
        var cfg = map.Data!.Battle.Get("guild_aura", 31);
        var agit = w.Guilds.AgitActive(Data.WoeType.FirstEdition) || w.Guilds.AgitActive(Data.WoeType.SecondEdition)
            || w.Guilds.AgitActive(Data.WoeType.ThirdEdition);
        if ((cfg & (agit ? 2 : 1)) == 0 && (cfg & (WoeBattle.FlagGvg2(w, map.Name) ? 8 : 4)) == 0) return;
        if (lv == 0) return;
        if (map.Data.Skills.Get(skillId) is not { Sc: >= 0 } sk) return;
        Status.StatusChange.End(map, sd, sk.Sc);
        if (SkillUnits.Place(map, sd, skillId, lv, sd.X, sd.Y, map.Now) is not { } g) return;
        g.Limit = long.MaxValue; // state.guildaura: never expires
        // skill_unitsetting (skill.cpp:6320-6322): range-0 cells run onplace on whoever stands on them as they are laid,
        // the master included, before guild.cpp:1803 replaces the master's copy (val1 0 with guild_aura&16). So the
        // master's stats go up and back down (two ZC_COUPLESTATUS rounds) like rAthena. Missing before live batch 22.
        foreach (var u in g.Units.Where(c => c.Alive).ToList())
            foreach (var bl in map.Units.Where(b => b is Player && b.X == u.X && b.Y == u.Y && !b.IsDead).ToList())
                AuraOnPlace(map, g, sd, bl);
        Status.StatusChange.Start(map, null, sd, sk.Sc, 10000, (cfg & 16) != 0 ? 0 : lv, 0, 0, g.GroupId, Status.StatusChange.Infinite);
    }

    /// <summary>
    /// map_moveblock's "Guild Aura Moving" (map.cpp:618-627): a guild master who moved a cell takes each aura he keeps
    /// (the SC_LEADERSHIP .. SC_HAWKEYES entry's val4 is its group) with him, in that order, at once
    /// (skill_unit_move_unit_group, SkillUnits.MoveWithCaster).
    /// </summary>
    // Ported from rathena src/map/map.cpp:618-627 (commit 1c33058), GPL-3.0
    internal static void MoveWithMaster(MapInstance map, Player sd, int dx, int dy)
    {
        if (!sd.GuildState.MasterFlag || sd.Sc.Empty) return;
        for (var type = ScLeadership; type <= ScHawkeyes; type++)
            if (sd.Sc.Get(type) is { Val4: not 0 } sce && SkillUnits.Group(map, sce.Val4) is { } g)
                SkillUnits.MoveWithCaster(map, g, dx, dy);
    }

    /// <summary>skill_unit_effect(flag 4) on a cell the aura leaves: skill_unit_onout does nothing for the auras, then
    /// skill_unit_onleft ends a member's copy (val4 0) on whoever stands there (skill.cpp:7790-7795, 7809-7846).</summary>
    internal static void AuraOnLeft(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl)
    {
        if (map.Data!.Skills.Get(g.SkillId) is not { Sc: >= 0 } sk) return;
        if (bl is not Player t || ss is not Player m || t.Character.GuildId is not > 0 || t.Character.GuildId != m.Character.GuildId) return; // isTarget
        if (t.Sc.Get(sk.Sc) is not { Val4: not 0 }) Status.StatusChange.End(map, t, sk.Sc);
    }

    /// <summary>
    /// guild_member_withdraw (guild.cpp:1302-1306) and guild_broken (guild.cpp:2166-2170): the member loses the aura
    /// statuses and SC_EMERGENCY_MOVE; the master's take their aura cells with them (status.cpp:13758-13767, so
    /// ZC_SKILL_DISAPPEAR for each cell). Runs on the member's map queue. Missing before live batch 22.
    /// </summary>
    public static void EndOnLeave(Player sd)
    {
        if (sd.Map is not { } map) return;
        map.Actor.Post(() =>
        {
            if (sd.Map != map || !sd.OnMap) return;
            for (var type = ScLeadership; type <= ScHawkeyes; type++) Status.StatusChange.End(map, sd, type);
            if (map.Data?.StatusChanges.IdOf("SC_EMERGENCY_MOVE") is int em and > 0) Status.StatusChange.End(map, sd, em);
        });
    }

    /// <summary>skill_unit_onplace's guild aura case (skill.cpp:6695-6700); false for other units.</summary>
    internal static bool AuraOnPlace(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl)
    {
        if (g.UnitId is not (UntGdLeadership or UntGdGlorywounds or UntGdSoulcold or UntGdHawkeyes)) return false;
        if (map.Data!.Skills.Get(g.SkillId) is not { Sc: >= 0 } sk || bl.Sc.Has(sk.Sc)) return true;
        // Target: SameGuild with NoMob: guild mates of the master
        if (bl is Player t && ss is Player m && t.Character.GuildId is > 0 && t.Character.GuildId == m.Character.GuildId)
            Status.StatusChange.Start(map, ss, t, sk.Sc, 10000, g.SkillLv, 0, 0, 0, Status.StatusChange.Infinite);
        return true;
    }

    /// <summary>skill_unit_onleft (skill.cpp:7790-7795): a member's aura status ends off the aura; the master's stays.</summary>
    public static void OnOut(MapInstance map, Unit bl)
    {
        if (bl.Sc.Empty) return;
        for (var i = 0; i < Auras.Length; i++)
        {
            var type = ScLeadership + i;
            if (bl.Sc.Get(type) is not { } sce || sce.Val4 != 0) continue;
            var skillId = Auras[i];
            if (!SkillUnits.Groups(map).Any(g => g.SkillId == skillId && g.Units.Any(u => u.Alive && u.Covers(bl.X, bl.Y))))
                Status.StatusChange.End(map, bl, type);
        }
    }

    /// <summary>status_change_start (status.cpp:10788-10794): a member's copy (val4 0) cannot replace the master's.</summary>
    public static bool CanStart(Unit bl, int type, int val4) =>
        !IsAuraSc(type) || val4 != 0 || bl.Sc.Get(type) is not { Val4: not 0 };

    /// <summary>status_change_end (status.cpp:13758-13767): the master's status takes the aura with it.</summary>
    public static void Ended(MapInstance map, Status.StatusChangeEntry e)
    {
        if (IsAuraSc(e.Type) && e.Val4 != 0 && SkillUnits.Group(map, e.Val4) is { } g) SkillUnits.DelGroup(map, g);
    }

    /// <summary>status_calc_str / agi / vit / dex (status.cpp:6767-6768, 6840-6841, 6913-6914, 7054-7055).</summary>
    public static void Stats(Status.StatusChanges sc, Data.StatusData s)
    {
        if (sc.Get(ScLeadership) is { } a) s.Str += a.Val1;
        if (sc.Get(ScSoulcold) is { } b) s.Agi += b.Val1;
        if (sc.Get(ScGlorywounds) is { } c) s.Vit += c.Val1;
        if (sc.Get(ScHawkeyes) is { } d) s.Dex += d.Val1;
    }
}
