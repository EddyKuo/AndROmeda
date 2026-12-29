// Arch Bishop skills. Ported from rathena src/map/skills/acolyte/judex.cpp, adoramus.cpp, ancilla.cpp, crementia.cpp,
// cantocandidus.cpp, coluceoheal.cpp, epiclesis.cpp, praefatio.cpp, oratio.cpp, laudaagnus.cpp, laudaramus.cpp,
// renovatio.cpp, highnessheal.cpp, clearance.cpp, duplelight.cpp, silentium.cpp, vituperatum.cpp, convenio.cpp and
// skill_factory_acolyte.cpp:116-161 (AB_DUPLELIGHT, AB_EXPIATIO, AB_OFFERTORIUM, AB_SECRAMENT are StatusSkillImpl)
// (commit 1c33058), GPL-3.0, with:
//   UNT_EPICLESIS: skill.cpp:7329-7365 (skill_unit_onplace_timer: HP / SP every 3 s, reveal every 5 s) and 7634-7638
//   (skill_unit_onout); skill_castend_nodamage_id's undead check for AB_HIGHNESSHEAL (skill.cpp:4415-4430);
//   skill_calc_heal 545-553 (AB_HIGHNESSHEAL, RENEWAL), 655-660 (SC_OFFERTORIUM), 677-680 (SC_ANCILLA);
//   status.cpp: SC_ADORAMUS 10847-10855 and 6860-6861 (AGI), SC_KYRIE with Praefatio's val4 10914-10918,
//   SC_RENOVATIO 11868-11871 / 14607-14615, SC_SECRAMENT 11872-11874, SC_OFFERTORIUM 12475-12478, SC_EPICLESIS
//   12521-12523, SC_ANCILLA 12696-12699, the max HP rates 3210-3211 / 3234-3235;
//   battle.cpp: SC_ORATIO 628-633 (holy damage on the target), SC_EXPIATIO 4750-4756 (DEF) and 6077-6078 (MDEF),
//   SC_DUPLELIGHT 7388-7396 (after a melee normal attack); skill.cpp:9807-9808 (Offertorium SP cost),
//   10343-10344 (Sacrament fixed cast time).
// Coverage: every AB_ skill (AB_EUCHARISTICA is a passive: Status/StatusCalcPort.WeaponPassives).
// Adoramus' modifyElement (neutral under SC_ANCILLA, adoramus.cpp:32-37) is CardinalSkills.Element.
// Lauda Ramus' crit_atk_rate (status.cpp:4861-4862) is in ThirdJobExtras.PcBonus, Ancilla's SP regen (5317-5319) in
// NaturalHeal.Values.
// Convenio skips members with /call off (CharacterRow.DisableCall, convenio.cpp:42-45).
// Left out: Renovatio on undead (it is a support skill here),
// heal_exp (battle/exp.conf heal_exp: 0). Highness Heal's status_isimmune and SC_KAITE bounce are AcolyteSkills.HealTarget.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.RaceType;

namespace RoServer.Core.Skills;

/// <summary>The Arch Bishop sc_type values (status.hpp).</summary>
public static class ArchBishopSc
{
    public const int Adoramus = 324, Epiclesis = 325, Oratio = 326, LaudaAgnus = 327, LaudaRamus = 328, Renovatio = 329, Expiatio = 330,
        DupleLight = 331, Secrament = 332, Crystalize = 388, DeepSleep = 400, Mandragora = 426, Offertorium = 564, Ancilla = 698;
}

public static class ArchBishopSkills
{
    public const int AB_JUDEX = 2038, AB_ANCILLA = 2039, AB_ADORAMUS = 2040, AB_CLEMENTIA = 2041, AB_CANTO = 2042, AB_CHEAL = 2043,
        AB_EPICLESIS = 2044, AB_PRAEFATIO = 2045, AB_ORATIO = 2046, AB_LAUDAAGNUS = 2047, AB_LAUDARAMUS = 2048, AB_RENOVATIO = 2050,
        AB_HIGHNESSHEAL = 2051, AB_CLEARANCE = 2052, AB_EXPIATIO = 2053, AB_DUPLELIGHT = 2054, AB_DUPLELIGHT_MELEE = 2055,
        AB_DUPLELIGHT_MAGIC = 2056, AB_SILENTIUM = 2057, AB_SECRAMENT = 2515, AB_OFFERTORIUM = 5011, AB_VITUPERATUM = 5072,
        AB_CONVENIO = 5073;
    public const int UntEpiclesis = 0xca; // skill.hpp e_skill_unit_id
    private const int ItemIdAncilla = 12333;

    public static void Register(Action<SkillImpl> add)
    {
        add(new Clearance());
        add(new Judex());
        add(new Adoramus());
        add(new Ancilla());
        add(new PartyLevelStatus(AB_CLEMENTIA, SkillIds.AL_BLESSING));
        add(new PartyLevelStatus(AB_CANTO, SkillIds.AL_INCAGI));
        add(new ColuceoHeal());
        add(new Epiclesis());
        add(new Praefatio());
        add(new Oratio());
        add(new Lauda(AB_LAUDAAGNUS, [Sc.Freeze, Sc.Stone, Sc.Blind, RangerSc.Burning, RangerSc.Freezing, ArchBishopSc.Crystalize]));
        add(new Lauda(AB_LAUDARAMUS, [Sc.Sleep, Sc.Stun, ArchBishopSc.Mandragora, Sc.Silence, ArchBishopSc.DeepSleep]));
        add(new Renovatio());
        add(new HighnessHeal());
        add(new StatusSkillImpl(AB_EXPIATIO));
        add(new StatusSkillImpl(AB_DUPLELIGHT));
        add(new DupleLightMelee());
        add(new DupleLightMagic());
        add(new Silentium());
        add(new StatusSkillImpl(AB_SECRAMENT));
        add(new StatusSkillImpl(AB_OFFERTORIUM));
        add(new Vituperatum());
        add(new Convenio());
    }

    private static int JobLevel(Unit u) => u is Player p ? p.Character.JobLevel : 50;
    private static int PartyId(Unit u) => u is Player p ? p.Character.PartyId ?? 0 : 0;
    private static int SkillLv(Unit u, MapInstance map, int skillId) =>
        u is Player p ? SkillTree.Check(p, skillId) : map.Data!.Skills.Get(skillId)?.MaxLevel ?? 0;

    /// <summary>The party_foreachsamemap(skill_area_sub, ..., BCT_PARTY|1, skill_castend_nodamage_id) branch.</summary>
    private static void OnParty(MapInstance map, Player sd, Unit src, int skillId, int lv, long tick, int flag) =>
        PriestSkills.ForEachPartyMember(map, sd, map.Data!.Skills.Get(skillId)!.GetSplash(lv),
            m => UnitSkill.CastEndNoDamageId(map, src, m, skillId, lv, tick, flag | SkillFlag.BctParty | 1));

    /// <summary>map_foreachinallrange(skill_area_sub, center, splash, BL_CHAR, ..., BCT_ENEMY|1, skill_castend_nodamage_id).</summary>
    private static void OnEnemies(MapInstance map, Unit src, Unit center, int skillId, int castSkill, int lv, long tick, int flag)
    {
        var f = flag | SkillFlag.BctEnemy | 1;
        SkillAttack.ForEachInRange(map, center, map.Data!.Skills.Get(skillId)!.GetSplash(lv), src, f,
            t => UnitSkill.CastEndNoDamageId(map, src, t, castSkill, lv, tick, f));
    }

    public sealed class Judex() : SplashSkillImpl(AB_JUDEX)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 300 + 70 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class Adoramus() : SplashSkillImpl(AB_ADORAMUS)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 300 + 250 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, ArchBishopSc.Adoramus, lv * 4 + JobLevel(src) / 2, lv, UnitSkill.Time2(map, SkillId, lv));

        protected override long SplashDamage(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            map.Cells.HasCell(target.X, target.Y, MapCells.CellLandProtector) ? 0 // no damage on Land Protector
                : base.SplashDamage(map, src, target, lv, tick, flag);
    }

    /// <summary>AB_ANCILLA: skill_produce_mix of one Ancilla.</summary>
    public sealed class Ancilla() : SkillImpl(AB_ANCILLA)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var data = map.Data!;
            if (data.Items.Get(ItemIdAncilla) is not null
                && InventoryOps.Add(sd, data, new InventoryItem { NameId = ItemIdAncilla, Identify = true }, 1) != AddItemResult.Success)
                UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>AB_CLEMENTIA / AB_CANTO: Blessing / Increase AGI on the party at the learned level + job level / 10.</summary>
    public sealed class PartyLevelStatus(int skillId, int baseSkill) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            var buffLv = SkillLv(src, map, baseSkill) + JobLevel(src) / 10;
            if (sd is null || PartyId(sd) == 0 || (flag & 1) != 0)
            {
                var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
                if (type >= 0)
                    UnitSkill.NoDamage(map, target, target, SkillId, lv,
                        StatusChange.ScStart1(map, src, target, type, 100, buffLv, UnitSkill.Time(map, SkillId, lv)));
                return;
            }
            OnParty(map, sd, src, SkillId, lv, tick, flag);
        }
    }

    /// <summary>AB_CHEAL: Heal at the learned AL_HEAL level on the party, 2.5 % more per member on the map.</summary>
    public sealed class ColuceoHeal() : SkillImpl(AB_CHEAL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            if (sd is null || PartyId(sd) == 0 || (flag & 1) != 0)
            {
                var ts = Combat.StatusOf(target);
                if (sd is null || StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle) || target.Sc.Has(ScBerserk)) return;
                var partyCount = PartyId(sd) != 0 ? PriestSkills.ForEachPartyMember(map, sd, 0, _ => { }) : 0;
                var i = MagicAttack.Heal(Combat.Side(src), Combat.Side(target), map.Data, new MapBattleRandom(map.Random), SkillIds.AL_HEAL,
                    SkillTree.Check(sd, SkillIds.AL_HEAL), true);
                if (partyCount > 1) i += i / 100 * (partyCount * 10) / 4;
                UnitSkill.NoDamage(map, src, target, SkillId, i);
                SkillHelpers.Heal(map, target, NinjaGunHooks.HealOrDamage(target, i), 0); // SC_AKAITSUKI (coluceoheal.cpp:31-32)
                return;
            }
            OnParty(map, sd, src, SkillId, lv, tick, flag);
        }
    }

    /// <summary>AB_EPICLESIS: the unit, and Resurrection 1 on the dead around it.</summary>
    public sealed class Epiclesis() : SkillImpl(AB_EPICLESIS)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (SkillUnits.Place(map, src, SkillId, lv, x, y, tick) is null) return;
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            foreach (var p in map.UnitsInRange(x, y, i, mobs: false).OfType<Player>().Where(p => p.IsDead && Math.Abs(p.X - x) <= i && Math.Abs(p.Y - y) <= i).ToList())
                if (!Combat.IsEnemy(src, p)) // BCT_NOENEMY
                    UnitSkill.CastEndNoDamageId(map, src, p, SkillIds.ALL_RESURRECTION, 1, tick, flag | SkillFlag.BctNoEnemy | 1);
        }
    }

    /// <summary>skill_unit_onplace_timer UNT_EPICLESIS: players recover HP / SP every 3 s and are revealed every 5 s.</summary>
    public static void EpiclesisOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick)
    {
        g.Val1++; // the exact interval of the unit
        var ts = Combat.StatusOf(bl);
        if (bl is not Player || StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle) || ts.Race == RcDemon) return;
        if (g.Val1 % 3 == 0) // recover players every 3 seconds
        {
            var (hpr, spr) = g.SkillLv switch { 1 or 2 => (3, 2), 3 or 4 => (4, 3), _ => (5, 4) };
            var hp = Combat.MaxHp(bl) * hpr / 100;
            var sp = ts.MaxSp * spr / 100;
            if (Combat.Hp(bl) < Combat.MaxHp(bl)) FromUnit(map, u, bl, SkillIds.AL_HEAL, hp);
            if (bl is Player p && p.Character.Sp < p.Status.MaxSp) FromUnit(map, u, bl, SkillIds.MG_SRECOVERY, sp);
            SkillHelpers.Heal(map, bl, NinjaGunHooks.HealOrDamage(bl, hp), sp); // SC_AKAITSUKI (skill.cpp:7346-7347)
        }
        if (g.Val1 % 5 == 0) // reveal hidden players every 5 seconds
        {
            StatusChange.End(map, bl, Sc.Hiding);
            StatusChange.End(map, bl, Sc.Cloaking);
            StatusChange.End(map, bl, GuillotineCrossSc.CloakingExceed);
            StatusChange.End(map, bl, RangerSc.Camouflage);
            StatusChange.End(map, bl, StarEmperorSc.NewMoon);
            if (bl.Sc.Get(ShadowChaserSc.ShadowForm) is { } sf && map.Random.Next(100) < 100 - sf.Val1 * 10) // [100 - (lv x 10)] % (skill.cpp:7357-7358)
                StatusChange.End(map, bl, ShadowChaserSc.ShadowForm);
        }
        StatusChange.ScStart1(map, ss, bl, ArchBishopSc.Epiclesis, 100, g.SkillLv, g.Interval + 100);
    }

    /// <summary>clif_skill_nodamage(unit, bl, skill, amount) with the skill unit as the source.</summary>
    private static void FromUnit(MapInstance map, SkillUnitCell u, Unit bl, int skillId, int amount) =>
        map.SendArea(bl.X, bl.Y, new RoServer.Protocol.ZcUseSkill
        {
            SkillId = (ushort)skillId, Level = Math.Min(amount, short.MaxValue), TargetAid = (uint)bl.Id, SrcAid = (uint)u.Id, Result = 1,
        });

    /// <summary>skill_unit_onout UNT_EPICLESIS: off the unit, the status ends.</summary>
    public static void EpiclesisOnOut(MapInstance map, Unit bl)
    {
        if (bl.Sc.Has(ArchBishopSc.Epiclesis)
            && !SkillUnits.Groups(map).Any(g => g.UnitId == UntEpiclesis && g.Units.Any(c => c.Alive && c.Covers(bl.X, bl.Y))))
            StatusChange.End(map, bl, ArchBishopSc.Epiclesis);
    }

    /// <summary>AB_PRAEFATIO: Kyrie Eleison on the party, stronger with the party size (val4).</summary>
    public sealed class Praefatio() : SkillImpl(AB_PRAEFATIO)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            if (sd is null || PartyId(sd) == 0 || (flag & 1) != 0)
            {
                var count = sd is not null && PartyId(sd) != 0 ? PriestSkills.ForEachPartyMember(map, sd, 0, _ => { }) : 1;
                UnitSkill.NoDamage(map, target, target, SkillId, lv,
                    StatusChange.ScStart4(map, src, target, Sc.Kyrie, 100, lv, 0, 0, count, UnitSkill.Time(map, SkillId, lv)));
                return;
            }
            OnParty(map, sd, src, SkillId, lv, tick, flag);
        }
    }

    public sealed class Oratio() : SkillImpl(AB_ORATIO)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                StatusChange.ScStart1(map, src, target, ArchBishopSc.Oratio, 40 + 5 * lv, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            OnEnemies(map, src, src, SkillId, SkillId, lv, tick, flag);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>AB_LAUDAAGNUS / AB_LAUDARAMUS: cure the listed statuses ((60 + 10·lv) %), or give the bonus.</summary>
    public sealed class Lauda(int skillId, int[] cures) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            if ((flag & 1) != 0 || sd is null || PartyId(sd) == 0)
            {
                if (cures.Any(target.Sc.Has))
                {
                    if (map.Random.Next(100) > 60 + 10 * lv) return;
                    foreach (var c in cures) StatusChange.End(map, target, c);
                }
                else // the bonus status only applies to targets without these statuses
                {
                    var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
                    if (type >= 0)
                        UnitSkill.NoDamage(map, target, target, SkillId, lv,
                            StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)));
                }
                return;
            }
            OnParty(map, sd, src, SkillId, lv, tick, flag);
        }
    }

    public sealed class Renovatio() : StatusSkillImpl(AB_RENOVATIO)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || PartyId(sd) == 0 || (flag & 1) != 0) base.CastEndNoDamageId(map, src, target, lv, tick, flag);
            else OnParty(map, sd, src, SkillId, lv, tick, flag);
        }
    }

    public sealed class HighnessHeal() : SkillImpl(AB_HIGHNESSHEAL)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var heal = MagicAttack.Heal(Combat.Side(src), Combat.Side(target), map.Data!, new MapBattleRandom(map.Random), SkillId, lv, true);
            var dst = AcolyteSkills.HealTarget(map, src, target, ref heal); // isimmune, Emperium, Kaite bounce, Berserk (highnessheal.cpp:25-41)
            UnitSkill.NoDamage(map, src, dst, SkillId, heal);
            heal = NinjaGunHooks.HealOrDamage(target, heal); // SC_AKAITSUKI of the first target (highnessheal.cpp:44-45)
            AcolyteSkills.HealExp(map, src, dst, heal, SkillHelpers.Heal(map, dst, heal, 0));
        }
    }

    public sealed class DupleLightMelee() : WeaponSkillImpl(AB_DUPLELIGHT_MELEE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 50 + 15 * lv;
    }

    public sealed class DupleLightMagic() : SkillImpl(AB_DUPLELIGHT_MAGIC)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 300 + 40 * lv;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
    }

    /// <summary>battle_weapon_attack (battle.cpp:7388-7396): a melee normal attack may add each Duple Light hit.</summary>
    public static void DupleLight(MapInstance map, Unit src, Unit target, long damage, int wdFlag, long tick)
    {
        if (damage <= 0 || src == target || (wdFlag & BfShort) == 0 || src.Sc.Get(ArchBishopSc.DupleLight) is not { } sce) return;
        var rate = 10 + 2 * sce.Val1;
        if (map.Random.Next(100) < rate)
            SkillImpls.Get(AB_DUPLELIGHT_MELEE)?.CastEndDamageId(map, src, target, sce.Val1, tick, SkillFlag.Level);
        if (map.Random.Next(100) < rate)
            SkillImpls.Get(AB_DUPLELIGHT_MAGIC)?.CastEndDamageId(map, src, target, sce.Val1, tick, SkillFlag.Level);
    }

    /// <summary>AB_SILENTIUM: Lex Divina at the same level on the enemies around.</summary>
    public sealed class Silentium() : SkillImpl(AB_SILENTIUM)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            OnEnemies(map, src, src, SkillId, SkillIds.PR_LEXDIVINA, lv, tick, flag);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>AB_VITUPERATUM: Lex Aeterna on the enemies around the target.</summary>
    public sealed class Vituperatum() : StatusSkillImpl(AB_VITUPERATUM)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                base.CastEndNoDamageId(map, src, target, lv, tick, flag);
                return;
            }
            OnEnemies(map, src, target, SkillId, SkillId, lv, tick, flag);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>AB_CONVENIO: the party leader calls the members on the same map.</summary>
    public sealed class Convenio() : SkillImpl(AB_CONVENIO)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var party = map.World?.Social.Parties.Of(sd);
            // only usable in a party, as its leader
            if (party is null || party.Members.FirstOrDefault(m => m.Player == sd) is not { Leader: true })
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            var w = map.World!;
            var count = 0;
            foreach (var pl in party.OnlinePlayers.Where(pl => pl != sd && !pl.IsDead && pl.Map == map).ToList())
            {
                if (pl.Character.DisableCall) continue; // respect /call configuration (convenio.cpp:42-45)
                if (w.MapFlags.On(map.Name, MapFlags.NoTeleport) || w.MapFlags.On(map.Name, MapFlags.Pvp)
                    || w.MapFlags.On(map.Name, MapFlags.Battleground) || WoeBattle.FlagGvg2(w, map.Name)) continue;
                _ = w.WarpAsync(pl, map.Name, sd.X, sd.Y, map.Random); // pc_setpos CLR_TELEPORT
                count++;
            }
            if (count == 0) UnitSkill.Fail(sd, SkillId);
        }
    }

    // ---- status hooks (ThirdJobHooks.cs) ----

    /// <summary>status_change_start's checks: Adoramus does not refresh itself, but blinds again (status.cpp:10847-10855).</summary>
    public static bool? Check(MapInstance map, Unit? src, Unit bl, int type)
    {
        if (type != ArchBishopSc.Adoramus) return null;
        StatusChange.ScStart1(map, src, bl, Sc.Blind, 1000, 1, src is null ? 0 : UnitSkill.Time(map, AB_ADORAMUS, 1));
        return bl.Sc.Has(ArchBishopSc.Adoramus) ? false : null;
    }

    public static void StartValues(Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case ArchBishopSc.Adoramus: val2 = 2 + val1; break; // AGI change
            case ArchBishopSc.Renovatio: val4 = (int)(tick / 5000); tickTime = 5000; break;
            case ArchBishopSc.Secrament: val2 = 10 * val1; break;
            case ArchBishopSc.Offertorium: val2 = 30 * val1; val3 = 100 + 20 * val1; break; // heal power bonus, SP cost increase
            case ArchBishopSc.Epiclesis: val2 = 5 * val1; break; // HP rate bonus
            case ArchBishopSc.Ancilla: val1 = 15; val2 = 30; break; // heal power rate, SP recovery rate
        }
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != ArchBishopSc.Renovatio) return null;
        if (--e.Val4 < 0) return 0;
        SkillHelpers.Heal(map, bl, NinjaGunHooks.HealOrDamage(bl, Combat.MaxHp(bl) * (e.Val1 + 4) / 100), 0); // status.cpp:14607-14615 (SC_AKAITSUKI 14610-14611)
        return 5000;
    }

    /// <summary>status_calc_agi: Adoramus (status.cpp:6860-6861).</summary>
    public static int AgiDown(StatusChanges sc) => sc.Get(ArchBishopSc.Adoramus)?.Val2 ?? 0;

    /// <summary>status_get_hpbonus STATUS_BONUS_RATE: Epiclesis and Lauda Agnus (status.cpp:3210-3211, 3234-3235).</summary>
    public static int MaxHpRate(StatusChanges sc) =>
        (sc.Get(ArchBishopSc.Epiclesis)?.Val2 ?? 0) + (sc.Get(ArchBishopSc.LaudaAgnus) is { } la ? 2 + la.Val1 * 2 : 0);

    /// <summary>SC_EXPIATIO: the caster ignores 5 % DEF / MDEF a level (battle.cpp:4750-4756, 6077-6078).</summary>
    public static int ExpiatioIgnore(Unit? src) => src?.Sc.Get(ArchBishopSc.Expiatio) is { } e ? 5 * e.Val1 : 0;

    /// <summary>battle_attr_fix: SC_ORATIO raises holy damage on the target by 2 % a level (battle.cpp:628-633).</summary>
    public static int OratioRatio(StatusChanges? tsc, int atkElem) =>
        atkElem == 6 /* ELE_HOLY */ && tsc?.Get(ArchBishopSc.Oratio) is { } o ? o.Val1 * 2 : 0;

    /// <summary>skill_calc_heal: Offertorium on the healer, Ancilla on the target (RENEWAL hp_bonus).</summary>
    public static int HealBonus(Unit? src, Unit? target, int skillId)
    {
        var bonus = 0;
        if (src?.Sc.Get(ArchBishopSc.Offertorium) is { } off
            && skillId is AB_HIGHNESSHEAL or AB_CHEAL or SkillIds.PR_SANCTUARY or SkillIds.AL_HEAL)
            bonus += off.Val2;
        if (target?.Sc.Get(ArchBishopSc.Ancilla) is { } anc) bonus += anc.Val1;
        return bonus;
    }

    /// <summary>skill_get_requirement: Offertorium raises the SP cost (skill.cpp:9807-9808).</summary>
    public static int OffertoriumSp(StatusChanges sc, int sp) => sc.Get(ArchBishopSc.Offertorium) is { } o ? sp + sp * o.Val3 / 100 : sp;

    /// <summary>skill_vfcastfix: Sacrament lowers the fixed cast time (skill.cpp:10343-10344).</summary>
    public static int SecramentFixcast(StatusChanges sc) => sc.Get(ArchBishopSc.Secrament)?.Val2 ?? 0;

    /// <summary>AB_CLEARANCE: a stronger Dispell for monsters and party members (60 + 8·lv %).</summary>
    public sealed class Clearance() : SkillImpl(AB_CLEARANCE)
    {
        private const int ScAssumptio = 115; // status.hpp (114 is SC_GOSPEL)

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var data = map.Data!;
            var sd = src as Player;
            // the splash part (skill_area_sub with skill_castend_damage_id) only runs with a splash area; AB_CLEARANCE has none
            if (target is not Mob && !SkillAttack.CheckTarget(src, target, SkillFlag.BctParty)) return; // Only affect mob or party.
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (map.Random.Next(100) >= 60 + 8 * lv)
            {
                if (sd is not null) UnitSkill.Fail(sd, SkillId);
                return;
            }
            if (target is Mob md && (md.Mode & MobMode.StatusImmune) != 0) return; // status_isimmune
            // Remove bonus_script by Clearance
            if (target is Player dst) BonusScripts.Clear(map, dst, data, BonusScripts.BsfRemOnClearance);
            var dispelSong = data.Battle.Get("dispel_song", 0) != 0;
            var snf = data.StatusChanges.IdOf("SATURDAYNIGHTFEVER");
            foreach (var e in target.Sc.All.ToList())
            {
                // Statuses change that can't be removed by Clearance
                if (data.StatusChanges.Get(e.Type) is not { } scdb || scdb.Flags.Contains("NoClearance")) continue;
                switch (e.Type)
                {
                    case BardSc.Whistle or BardSc.AssnCros or BardSc.PoemBragi or BardSc.AppleIdun or BardSc.Humming
                        or BardSc.DontForgetMe or BardSc.Fortune or BardSc.Service4U:
                        if (!dispelSong || e.Val4 == 0) continue; // If in song area don't end it, even if config enabled
                        break;
                    case ScAssumptio:
                        if (target is Mob) continue;
                        break;
                }
                if (e.Type == ScBerserk || e.Type == snf) e.Val2 = 0; // a dispelled berserk does not set HP to 100
                StatusChange.End(map, target, e.Type);
            }
        }
    }
}
