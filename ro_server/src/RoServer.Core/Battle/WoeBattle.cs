// War of Emperium battle rules: which maps count as versus / siege maps, the guardian and Emperium target rules and
// the party / guild rivalry of battle_check_target, and battle_calc_gvg_damage.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/map.hpp:932-1029 mapdata_flag_vs / _vs2 / _gvg / _gvg2 / _gvg2_te / _gvg2_no_te
//  - src/map/battle.cpp:8018-8028 (target master: guild guardians off siege time), 8030-8042 (pets),
//    8063-8066 (mercenaries and the Emperium), 8089-8090 (no guild, no Emperium), 8096-8099 (guild guardians as
//    source), 8130-8133 (self), 8135-8178 (versus rivalry), 8179-8193 (party / guild outside versus maps),
//    8195-8201 (neutral, alliance beats enemy)
//  - src/map/battle.cpp:2137-2172 battle_can_hit_gvg_target, 2183-2209 battle_calc_gvg_damage,
//    4981-4997 (battle_calc_attack_plant: the Emperium)
//  - src/map/status.cpp:9160-9185 status_get_party_id / status_get_guild_id (pets, homunculi and mercenaries:
//    their master's)
// Combat.IsEnemy keeps its own unit-type rules (players and monsters, companions against monsters, immunity);
// IsEnemy here adds what changes them: guardians, the Emperium and the rivalry on versus maps.
//  - src/map/battle.cpp:8081-8086 (a dueling player only targets the players of its duel), 8143-8169 (battleground
//    teams: bg_team_get_id in the party / guild rivalry), 5129-5153, 6270-6271, 6690-6691 (battle_calc_bg_damage on
//    MF_BATTLEGROUND maps, Battle/Battlegrounds.cs)
//  - src/map/battle.cpp:8014-8017 (a killable player, sd->state.killable: enemy of everyone, the party / guild
//    alliance does not take it back on versus maps either)
// Left out: karma / killer, pk_mode,
// AI_GUILD and clone monsters, traps and Ice Wall as targets.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Battle;

public static class WoeBattle
{
    /// <summary>GD_APPROVAL (mmo.hpp e_guild_skill).</summary>
    public const int GdApproval = 10000;

    // ---- map flags ---------------------------------------------------------------------------------

    private static bool Agit(GameWorld w, WoeType t) => w.Guilds.AgitActive(t);

    /// <summary>mapdata_flag_vs: PvP, GvG dungeons, GvG, castles while their WoE runs, WoE:TE, battlegrounds.</summary>
    public static bool FlagVs(GameWorld w, string map)
    {
        var f = w.MapFlags;
        return f.On(map, MapFlags.Pvp) || f.On(map, MapFlags.GvgDungeon) || f.On(map, MapFlags.Gvg)
            || ((Agit(w, WoeType.FirstEdition) || Agit(w, WoeType.SecondEdition)) && f.On(map, MapFlags.GvgCastle))
            || f.On(map, MapFlags.GvgTe) || (Agit(w, WoeType.ThirdEdition) && f.On(map, MapFlags.GvgTeCastle))
            || f.On(map, MapFlags.Battleground);
    }

    /// <summary>mapdata_flag_vs2: versus maps regardless of agit_flag.</summary>
    public static bool FlagVs2(GameWorld w, string map)
    {
        var f = w.MapFlags;
        return f.On(map, MapFlags.Pvp) || f.On(map, MapFlags.GvgDungeon) || f.On(map, MapFlags.Gvg) || f.On(map, MapFlags.GvgCastle)
            || f.On(map, MapFlags.GvgTe) || f.On(map, MapFlags.GvgTeCastle) || f.On(map, MapFlags.Battleground);
    }

    /// <summary>mapdata_flag_gvg: GvG maps, and castles while their WoE runs.</summary>
    public static bool FlagGvg(GameWorld w, string map)
    {
        var f = w.MapFlags;
        return f.On(map, MapFlags.Gvg)
            || ((Agit(w, WoeType.FirstEdition) || Agit(w, WoeType.SecondEdition)) && f.On(map, MapFlags.GvgCastle))
            || f.On(map, MapFlags.GvgTe) || (Agit(w, WoeType.ThirdEdition) && f.On(map, MapFlags.GvgTeCastle));
    }

    /// <summary>mapdata_flag_gvg2: tagged GvG / WoE regardless of agit_flag.</summary>
    public static bool FlagGvg2(GameWorld w, string map)
    {
        var f = w.MapFlags;
        return f.On(map, MapFlags.Gvg) || f.On(map, MapFlags.GvgTe) || f.On(map, MapFlags.GvgCastle) || f.On(map, MapFlags.GvgTeCastle);
    }

    /// <summary>mapdata_flag_gvg2_te: WoE:TE maps.</summary>
    public static bool FlagGvg2Te(GameWorld w, string map) => w.MapFlags.On(map, MapFlags.GvgTe) || w.MapFlags.On(map, MapFlags.GvgTeCastle);

    /// <summary>mapdata_flag_gvg2_no_te: GvG maps and castles that are not WoE:TE.</summary>
    public static bool FlagGvg2NoTe(GameWorld w, string map) => w.MapFlags.On(map, MapFlags.Gvg) || w.MapFlags.On(map, MapFlags.GvgCastle);

    // ---- battle_check_target ------------------------------------------------------------------------

    /// <summary>battle_get_master: pets, homunculi and mercenaries answer for their master. A player's summon (ABR, bionic, Flora,
    /// Marine Sphere, ...) answers for its master too (BL_MOB master_id, battle.cpp:7808-7811), so the master's party and guild
    /// skills see it as an ally. Monster slaves keep themselves: normal monsters are friends anyway.</summary>
    internal static Unit Master(Unit u) => u switch
    {
        Companion c => c.Owner,
        Pet p => p.Master,
        Mob m when MobSummons.IsSummon(m) && m.Map?.Find(m.MasterId) is { } master && master != m => Master(master),
        _ => u,
    };

    /// <summary>status_get_guild_id.</summary>
    public static int GuildOf(Unit u) => Master(u) switch
    {
        Player p => p.Character.GuildId ?? 0,
        Mob m => m.Guardian?.GuildId ?? 0, // guardian's guild
        Npc n => n.GuildId,
        _ => 0,
    };

    /// <summary>status_get_party_id.</summary>
    public static int PartyOf(Unit u) => Master(u) is Player p ? p.Character.PartyId ?? 0 : 0;

    /// <summary>
    /// battle_check_target's state bits other than BCT_ENEMY (battle.cpp:8147-8221): SELF|PARTY|GUILD for oneself and
    /// one's own slaves, PARTY for party members (and for a normal monster towards another normal monster), GUILD
    /// (SAMEGUILD|GUILDALLY) for guild mates and allies, with the versus-map party / guild flags. BCT_NEUTRAL is left
    /// to the caller (no state at all).
    /// </summary>
    // Ported from rathena src/map/battle.cpp:8101-8110, 8157-8221 (commit 1c33058), GPL-3.0
    public static int FriendState(Unit src, Unit target)
    {
        const int sameGuild = 0x200000, guildAlly = 0x080000;
        var s = Master(src);
        var t = Master(target);
        if (s == t) return BctSelf | BctParty | sameGuild | guildAlly;
        var state = 0;
        if (s is Mob { Guardian: null } && t is Mob { Guardian: null } && target is Mob) state |= BctParty; // normal mobs are friends
        var map = target.Map;
        var w = map?.World;
        var vs = w is not null && FlagVs(w, map!.Name);
        var f = w?.MapFlags;
        var name = map?.Name ?? "";
        var bg = vs && f!.On(name, MapFlags.Battleground);
        int sBg = bg ? Battlegrounds.TeamOf(s) : 0, tBg = bg ? Battlegrounds.TeamOf(t) : 0;
        var sParty = PartyOf(s);
        if (sParty != 0 && sParty == PartyOf(t)
            && (!vs || (!(f!.On(name, MapFlags.Pvp) && f.On(name, MapFlags.PvpNoParty)) && !(FlagGvg(w!, name) && f.On(name, MapFlags.GvgNoParty)) && (!bg || sBg == tBg))))
            state |= BctParty;
        int sGuild = GuildOf(s), tGuild = GuildOf(t);
        if (sGuild != 0 && tGuild != 0 && (!vs || (!(f!.On(name, MapFlags.Pvp) && f.On(name, MapFlags.PvpNoGuild)) && (!bg || sBg == tBg))))
        {
            if (sGuild == tGuild) state |= sameGuild | guildAlly;
            else if (w?.Guilds.IsAllied(sGuild, tGuild) == true) state |= guildAlly;
        }
        return state;
    }

    private static bool IsEmperium(Unit u) => u is Mob m && m.Data.Id == Social.GuardianData.EmperiumId;

    private const int BctGuild = 0x080000;

    /// <summary>
    /// battle_check_target(src, target, BCT_ENEMY) &gt; 0 on top of Combat's unit-type rules (baseEnemy): guild guardians
    /// only fight while their map is a siege map, nobody without a guild targets the Emperium there, pets leave
    /// guardians alone, mercenaries the Emperium; on versus maps everyone outside the party, guild and allied guilds
    /// is an enemy (unless the map says otherwise).
    /// </summary>
    public static bool IsEnemy(Unit src, Unit target, bool baseEnemy)
    {
        if (target.Map is not { World: { } w } map) return baseEnemy;
        var name = map.Name;
        var s = Master(src);
        var t = Master(target);
        if (t is Mob { Guardian.GuildId: not 0 } && !FlagGvg(w, name)) return false; // disable guardians/emperiums owned by guilds on non-woe times
        if (src is Pet && target is Mob { Guardian: not null }) return false;            // pet may not attack guardians/emperium
        if (src is Mercenary && IsEmperium(target)) return false;                         // mercenary may not attack emperium
        if (s is Player sp && (sp.Character.GuildId ?? 0) == 0 && IsEmperium(t) && FlagGvg(w, name)) return false; // no guild, no emperium
        if (s is Mob { Guardian.GuildId: not 0 } && !FlagGvg(w, name)) return false;
        if (s is Player dsd && s != t && PvpState.Of(dsd).DuelGroup is var dg && dg != 0
            && !((w.Data.Battle.Get("duel_allow_pvp", 0) == 0 && w.MapFlags.On(name, MapFlags.Pvp)) || (w.Data.Battle.Get("duel_allow_gvg", 0) == 0 && FlagGvg(w, name))))
            return t is Player dtp && PvpState.Of(dtp).DuelGroup == dg; // Duel targets can ONLY be your enemy, nothing else; nothing out of your duel
        if (!FlagVs(w, name)) return baseEnemy; // outside versus maps only guardians have a guild, handled above
        if (s is not (Player or Mob) || t is not (Player or Mob) || target is Npc) return baseEnemy;
        if (target.ImmuneAttack) return false;
        if (target is Player tp && (ScriptUnits.BlockOf(tp) & ScriptUnits.PcBlockImmune) != 0) return false;
        if (s == t) return false; // BCT_SELF|BCT_PARTY|BCT_GUILD
        var state = 0;
        // sd->state.killable: "Everything can kill it" and strip_enemy = 0 (battle.cpp:8014-8017)
        var stripEnemy = true;
        if (t is Player { Killable: true })
        {
            state |= BctEnemy;
            stripEnemy = false;
        }
        // natural enemies: players and everything that is not a player; normal monsters are friends of monsters
        if (s is Player) { if (t is not Player) state |= BctEnemy; }
        else state |= t is Mob && target is Mob ? BctParty : BctEnemy;
        // check rivalry settings
        var f = w.MapFlags;
        var bg = f.On(name, MapFlags.Battleground);
        int sBg = bg ? Battlegrounds.TeamOf(s) : 0, tBg = bg ? Battlegrounds.TeamOf(t) : 0;
        var sParty = PartyOf(s);
        if (sParty != 0 && sParty == PartyOf(t) && !(f.On(name, MapFlags.Pvp) && f.On(name, MapFlags.PvpNoParty))
            && !(FlagGvg(w, name) && f.On(name, MapFlags.GvgNoParty)) && (!bg || sBg == tBg))
            state |= BctParty;
        else
            state |= BctEnemy;
        int sGuild = GuildOf(s), tGuild = GuildOf(t);
        if (!(f.On(name, MapFlags.Pvp) && f.On(name, MapFlags.PvpNoGuild)) && sGuild != 0 && tGuild != 0
            && (sGuild == tGuild || w.Guilds.IsAllied(sGuild, tGuild)) && (!bg || sBg == tBg))
            state |= BctGuild;
        else
            state |= BctEnemy;
        if ((state & BctEnemy) != 0 && bg && sBg != 0 && sBg == tBg) state &= ~BctEnemy;
        // alliance state takes precedence over enemy one
        if ((state & BctEnemy) != 0 && stripEnemy && (state & (BctSelf | BctParty | BctGuild)) != 0) state &= ~BctEnemy;
        return (state & BctEnemy) != 0;
    }

    // ---- battle_calc_gvg_damage -------------------------------------------------------------------

    /// <summary>
    /// battle_can_hit_gvg_target: guardians and the Emperium are immune to skills (the Emperium to those without
    /// TargetEmperium); the Emperium needs a guild with GD_APPROVAL; guild_max_castles caps the castles a guild attacks.
    /// </summary>
    public static bool CanHitGvgTarget(Unit src, Unit target, int skillId, int flag, GameData data)
    {
        if (target.ImmuneAttack) return false;
        if (target is not Mob { Guardian: not null } md) return true;
        var emperium = md.Data.Id == Social.GuardianData.EmperiumId;
        if ((flag & BfSkill) != 0
            && ((md.Mode & MobMode.SkillImmune) != 0 || (emperium && !(data.Skills.Get(skillId)?.Inf2.Contains("TargetEmperium") ?? false))))
            return false; // skill immunity
        if (src is Mob { Data.IsClone: false }) return true; // a clone checks its guild like a player (battle.cpp:2156)
        if (target.Map?.World is not { } w) return true;
        var gid = GuildOf(src);
        var g = gid != 0 ? w.Guilds.Find(gid) : null;
        if (emperium && (g is null || w.Guilds.Read(() => g.SkillLevel(GdApproval)) <= 0)) return false;
        var maxCastles = data.Battle.Get("guild_max_castles", 0);
        if (g is not null && maxCastles != 0 && w.Guilds.CheckCastles(gid) >= maxCastles) return false;
        return true;
    }

    /// <summary>battle_calc_gvg_damage, applied where rathena calls it: on maps tagged GvG / WoE (mapdata_flag_gvg2).</summary>
    /// <summary>... else on MF_BATTLEGROUND maps battle_calc_bg_damage (Battle/Battlegrounds.cs).</summary>
    public static long GvgDamage(Unit? src, Unit? target, long damage, int skillId, int flag, GameData data) =>
        src is null || target?.Map is not { World: { } w } map ? damage
        : FlagGvg2(w, map.Name) ? CalcGvgDamage(src, target, damage, skillId, flag, data)
        : w.MapFlags.On(map.Name, MapFlags.Battleground) ? Battlegrounds.CalcBgDamage(src, target, damage, skillId, flag, data)
        : damage;

    /// <summary>battle_calc_gvg_damage itself (any map).</summary>
    public static long CalcGvgDamage(Unit src, Unit target, long damage, int skillId, int flag, GameData data)
    {
        if (damage == 0) return 0; // no reductions to make
        if (!CanHitGvgTarget(src, target, skillId, flag, data)) return 0;
        if (skillId != 0 && (data.Skills.Get(skillId)?.Inf2.Contains("IgnoreGvgReduction") ?? false)) return damage;
        var bc = data.Battle;
        if ((flag & BfSkill) != 0)
        {
            // skills get a different reduction than non-skills
            if ((flag & BfWeapon) != 0) damage = damage * bc.Get("gvg_weapon_attack_damage_rate", 60) / 100;
            if ((flag & BfMagic) != 0) damage = damage * bc.Get("gvg_magic_attack_damage_rate", 60) / 100;
            if ((flag & BfMisc) != 0) damage = damage * bc.Get("gvg_misc_attack_damage_rate", 60) / 100;
        }
        else
        {
            // normal attacks get reductions based on range
            if ((flag & BfShort) != 0) damage = damage * bc.Get("gvg_short_attack_damage_rate", 80) / 100;
            if ((flag & BfLong) != 0) damage = damage * bc.Get("gvg_long_attack_damage_rate", 80) / 100;
        }
        return Math.Max(damage, 1);
    }

    /// <summary>status_get_class(target) == MOBID_EMPERIUM (battle_calc_attack_plant's Emperium branch).</summary>
    public static bool IsEmperiumTarget(Unit target) => IsEmperium(target);
}
