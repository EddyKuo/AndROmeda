// The revive step of status_damage after a player's pc_dead: SC_KAIZEL (SL_KAIZEL) and SC_ULTIMATE_S
// (IG_ULTIMATE_SACRIFICE). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/status.cpp:1716-1750 (the Kaizel and Ultimate Sacrifice checks after pc_dead, both off on GvG maps:
//     map_flag_gvg2), 11801-11803 (SC_KAIZEL val2 = 10 * val1, the % of HP to revive with), 1983-2023 status_revive;
//   src/map/skills/taekwon/kaizel.cpp, kaite.cpp (SL_KAIZEL / SL_KAITE: a StatusSkillImpl that only works on a Soul
//     Linker, the caster, the partner or the child unless the caster has the Soul Linker spirit; otherwise the caster is
//     stunned 500 ms and the skill fails).
// Order here: Combat.StatusDamage runs StatusChange.OnDead (status_change_clear and the units) before pc_dead, so the
// Kaizel / Ultimate Sacrifice entries are read before OnDead (Pending) and used after PcDead (Apply). rathena clears the
// statuses after the revive instead; either way the statuses are gone and the Kyrie Eleison of Kaizel comes after.
// What the revive skips, as in rathena: clif_clearunit_area(CLR_DEAD), the battleground die event and NPCE_DIE.
// Monsters (status.cpp:1720-1757, mob.cpp:3544-3651, 3660-3680 mob_revive): Kaizel and Ultimate Sacrifice (not on GvG maps)
// and SC_REBIRTH (val2 = 20 * lv % HP, status.cpp:11818-11820; only once, md->state.rebirth) keep the monster on the map.
// mob_dead still hands out the experience and, unless the monster already came back once, the drops; the final-kill
// part (quests, achievements, mercenary kills, the NPC event) waits for the last death. mob_revive clears the damage
// log and logs the HP the monster came back without as its own (MDLF_SELF) damage. MonsterRevived then shows the
// monster again (clif_resurrection, clif_spawn, the name) and ALL_RESURRECTION; Kaizel adds Kyrie Eleison.
// kaizel.cpp / kaite.cpp also let a caster with the Soul Linker spirit (SC_SPIRIT, SL_SOULLINKER) buff anyone.
// Not ported: skill_unit_move. mobskill_use(MSC_SPAWN) runs after the statuses are cleared and ALL_RESURRECTION is shown.
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Battle;

public static class DeathRevive
{
    public const int ScKaizel = 147; // status.hpp sc_type
    public const int SL_KAIZEL = 462, SL_KAITE = 465;

    public const int ScRebirth = 284; // SC_REBIRTH (status.hpp sc_type)

    /// <summary>What saved the unit: Kaizel with its level, Ultimate Sacrifice, or a monster's SC_REBIRTH (Rebirth).</summary>
    public readonly record struct Revive(bool Kaizel, int Level, int Percent, bool Rebirth = false);

    private sealed class MobState { public bool Reborn; public long SelfDamage; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Mob, MobState> MobStates = new();

    /// <summary>md->state.rebirth: the monster already came back once.</summary>
    public static bool Reborn(Mob md) => MobStates.TryGetValue(md, out var st) && st.Reborn;

    /// <summary>The MDLF_SELF entry mob_revive logged (mob.cpp:3669-3670).</summary>
    public static long SelfDamage(Mob md) => MobStates.TryGetValue(md, out var st) ? st.SelfDamage : 0;

    /// <summary>A final death: the next spawn starts clean (mob_spawn's memset of md->state, mob.cpp:1171).</summary>
    public static void Forget(Mob md) => MobStates.Remove(md);

    /// <summary>
    /// The angel of the Super Novice: who dies with 99 % of the experience for the next level stands up at once with full HP and
    /// SP, invincible for a moment and under Steel Body; once until the next level.
    /// </summary>
    // Ported from rathena src/map/pc.cpp:9777-9793 (commit 1c33058), GPL-3.0; without the GvG respawn timer (9789-9790)
    public static bool GuardianAngel(MapInstance map, Player sd)
    {
        if (sd.AngelUsed || map.Data is not { } data || !DieCounter.IsSuperNovice(data.Jobs, sd)) return false;
        var next = Experience.NextBaseExp(sd, data);
        if (next == 0 || (int)(sd.Character.BaseExp * 100.0 / next) < 99) return false; // get_percentage_exp
        sd.AngelUsed = true;
        sd.Character.Hp = 1;
        Experience.PercentHealFull(sd);
        Combat.Resurrection(map, sd);
        WarpInvincibility.Set(map, sd);
        StatusChange.ScStart1(map, sd, sd, MonkSc.SteelBody, 100, 5, UnitSkill.Time(map, SkillIds.MO_STEELBODY, 5));
        return true;
    }

    /// <summary>The checks at status.cpp:1722 / 1740 / 1751, made before the statuses are cleared: null = a normal death.</summary>
    public static Revive? Pending(MapInstance map, Unit target)
    {
        if (target is not (Player or Mob) || target.Sc.Empty) return null;
        var gvg = map.World is { } w && WoeBattle.FlagGvg2(w, map.Name); // Kaizel and Ultimate Sacrifice are off on GvG maps
        if (!gvg && target.Sc.Get(ScKaizel) is { } k) return new Revive(true, k.Val1, k.Val2);
        if (!gvg && target.Sc.Has(ImperialGuardSc.UltimateS)) return new Revive(false, 0, 100);
        if (target is Mob md && target.Sc.Get(ScRebirth) is { } rb && !Reborn(md)) return new Revive(false, rb.Val1, rb.Val2, Rebirth: true);
        return null;
    }

    /// <summary>status.cpp:1720-1757 for a monster after mob_dead: status_revive -> mob_revive, then ALL_RESURRECTION and
    /// Kaizel's Kyrie Eleison; md->state.rebirth is set.</summary>
    public static void MonsterRevived(MapInstance map, Mob md, Unit? src, Revive r)
    {
        // status_revive (status.cpp:1983-2023): per_hp % of Max HP, at least 1
        var hp = (int)Math.Clamp((long)md.MaxHp * r.Percent / 100, r.Percent > 0 ? 1 : 0, md.MaxHp);
        md.Hp = hp;
        md.IsDead = false;
        map.SendArea(md.X, md.Y, new Protocol.ZcResurrection { Gid = (uint)md.Id, Type = 0 }); // clif_resurrection
        // mob_revive (mob.cpp:3660-3680)
        md.SetState(MobSkillState.Idle);
        md.DamageLog.Clear();
        var st = MobStates.GetOrCreateValue(md);
        st.SelfDamage = md.MaxHp - hp; // mob_log_damage(md, md, max_hp - hp): MDLF_SELF
        if (md.Map != map) map.Add(md);
        else map.SendArea(md.X, md.Y, md.AppearPacket(map.Now, true), md); // clif_spawn
        MobName.SendArea(map, md); // show_mob_info: clif_name_area
        StatusChange.ClearOnDeath(map, md); // status_change_clear(target, 0)
        if (!r.Rebirth) UnitSkill.NoDamage(map, md, md, SkillIds.ALL_RESURRECTION, 1);
        if (r.Kaizel) StatusChange.ScStart1(map, src, md, Sc.Kyrie, 100, 10, UnitSkill.Time2(map, SL_KAIZEL, r.Level));
        st.Reborn = true; // md->state.rebirth = 1
        MobSkills.Use(map, md, map.Now, (int)Data.MobSkillCond.Spawn); // mob_revive: mobskill_use(MSC_SPAWN) (mob.cpp:3677)
    }

    /// <summary>status.cpp:1722-1750 after pc_dead: revive, show ALL_RESURRECTION, and Kaizel's Kyrie Eleison.</summary>
    public static void Apply(MapInstance map, Player p, Unit? src, Revive r)
    {
        if (r.Kaizel)
        {
            // Osiris Card's bRestartFullRecover revives with full HP and SP
            if (p.Status.Bonus.RestartFullRecover) PlayerCommands.Revive(map, p, 100, 100);
            else PlayerCommands.Revive(map, p, r.Percent, 0); // val2 = 10 * val1
        }
        else PlayerCommands.Revive(map, p, 100, 100);
        StatusChange.ClearOnDeath(map, p); // status_change_clear(target, 0)
        UnitSkill.NoDamage(map, p, p, SkillIds.ALL_RESURRECTION, 1);
        if (r.Kaizel)
            StatusChange.ScStart1(map, src, p, Sc.Kyrie, 100, 10, UnitSkill.Time2(map, SL_KAIZEL, r.Level));
    }

    /// <summary>SL_KAIZEL / SL_KAITE (kaizel.cpp, kaite.cpp): the status on a Soul Linker, oneself, the partner or the child.</summary>
    public sealed class SoulLinkerBuff(int skillId) : StatusSkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd)
            {
                var jobs = map.Data!.Jobs;
                var ok = target is Player dst && (
                    SoulLinkerSkills.HasSpirit(sd, SoulLinkerSkills.SL_SOULLINKER) // kaizel.cpp:19, kaite.cpp: the Soul Linker spirit
                    || (jobs.Get(dst.Character.Class) is { } job && jobs.IsJob(job.MapId, Data.JobDb.SecondMask, "SOUL_LINKER"))
                    || dst.CharId == sd.CharId
                    || (sd.Character.PartnerId ?? 0) != 0 && dst.CharId == sd.Character.PartnerId
                    || (sd.Character.Child ?? 0) != 0 && dst.CharId == sd.Character.Child);
                if (!ok)
                {
                    StatusChange.Start(map, src, src, Sc.Stun, 10000, lv, 500, ScStart.NoRateDef);
                    UnitSkill.Fail(sd, SkillId);
                    return;
                }
            }
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
        }
    }
}
