// Sage skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/mage/hindsight.cpp, dispell.cpp, endowblaze.cpp / endowquake.cpp / endowtornado.cpp / endowtsunami.cpp,
//     spellbreaker.cpp, magicrod.cpp, volcano.cpp / deluge.cpp / whirlwind.cpp, magneticearth.cpp and
//     skill_factory_mage.cpp:301-363;
//   src/map/clif.cpp:8409-8480 (clif_autospell), clif_parse_SelectAutoSpell;
//   src/map/skill.cpp:10706-10750 (skill_autospell), 2863-2874 (Magic Rod absorbing a magic skill),
//     5879-5903 (element fields: one per caster, the time left carries over), 6306 / 11199-11240 / 11329 (skill_cell_overlap:
//     Land Protector), 6381 (magic units do nothing on Land Protector), 6513-6522 / 7720-7722 (the field statuses),
//     11738-11739 / 11801-11802 (CELL_LANDPROTECTOR);
//   src/map/battle.cpp:7489-7525 (the Auto Spell cast on a normal attack), 527-552 (field element boosts in battle_attr_fix);
//   src/map/status.cpp:8848-8857 (endow elements), 10911-10913, 10985-11032 (SC_MAGICROD / SC_AUTOSPELL / field values),
//     7300 / 7447 / 7637 / 3204 (Volcano ATK and MATK, Violent Gale FLEE, Deluge max HP).
//
// Coverage (Sage, job 16):
//   SA_ADVANCEDBOOK, SA_DRAGONOLOGY   passives: ADVANCEDBOOK is in the mastery code; DRAGONOLOGY's INT and dragon bonuses in StatusCalcPort
//   SA_CASTCANCEL                      done (castcancel.cpp; casting it while casting, unit.cpp:2211 / 2231-2237; the
//                                      ended cast's SP times (90 - 20 * (lv - 1))% is taken)
//   SA_FREECAST                        done (walking and attacking while casting, unit.cpp:1813 / 3230; the speed and
//                                      ASPD while casting, status.cpp:8040-8044 / 6398-6400)
//   SA_AUTOSPELL                       done (ZC_AUTOSPELLLIST, CZ_SELECTAUTOSPELL, Renewal list and levels, cast on a normal hit)
//   SA_SPELLBREAKER                    done (cancels the target's cast, SP drained and partly regained; 2% HP at Lv5 off bosses)
//   SA_DISPELL                         done (party-only outside PvP, Soul Linker immune, statuses with NoDispell kept;
//                                      bonus_script is cleared, dispell.cpp:36-38; the song-area rule of dispell.cpp:55-62
//                                      never runs in RENEWAL: all eight songs have NoDispell in db/re/status.yml)
//   SA_FLAMELAUNCHER / FROSTWEAPON / LIGHTNINGLOADER / SEISMICWEAPON   done (Renewal: 100%, fails bare-handed)
//   SA_VOLCANO / DELUGE / VIOLENTGALE  done (ground field, one per caster, status on the cells, element boost)
//   SA_LANDPROTECTOR                   done (deletes the other units, blocks new ones, magic units do nothing on it)
//   SA_MAGICROD                        done (absorbs a single-target magic skill: damage 0, SP back)
//   SA_ABRACADABRA                     done (hocuspocus.cpp, db/abra_db.yml in Data/AbraDb.cs; a player gets the skill
//                                      as an item skill, ZC_AUTORUN_SKILL; abra_flag is not kept apart)
//   SA_REVERSEORCISH, SA_COMA, SA_DEATH, SA_FORTUNE, SA_FULLRECOVERY, SA_GRAVITY, SA_QUESTION, SA_INSTANTDEATH,
//   SA_LEVELUP, SA_SUMMONMONSTER       done (the Hocus-Pocus results in src/map/skills/mage/)
//   SA_CLASSCHANGE, SA_MONOCELL        done (classchange.cpp, monocell.cpp: MobSkills.ClassChange)
//   SA_TAMINGMONSTER                   done (beastlyhypnosis.cpp: pet_catch_process_start with PET_CATCH_UNIVERSAL_ALL)
//   SA_CREATECON                       done (ZC_MAKINGARROW_LIST, CZ_REQ_MAKINGARROW -> skill_produce_mix)
//   SA_ELEMENTWATER / GROUND / FIRE / WIND   done (SC_ELEMENTALCHANGE on monsters: status.cpp:8788-8817 in
//                                      StatusChangeCalc.ApplyMob)
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>sc_type values the Sage code uses (status.hpp).</summary>
public static class SageSc
{
    public const int MagicRod = 81, SpellBreaker = 82, AutoSpell = 83, FireWeapon = 96, WaterWeapon = 97, WindWeapon = 98,
        EarthWeapon = 99, Volcano = 100, Deluge = 101, ViolentGale = 102;
}

public static class SageSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new Hindsight());
        add(new MobChange(SkillIds.SA_CLASSCHANGE));
        add(new MobChange(SkillIds.SA_MONOCELL));
        add(new BeastlyHypnosis());
        add(new SpellBreaker());
        add(new Dispell());
        add(new Endow(SkillIds.SA_FLAMELAUNCHER, SageSc.FireWeapon));
        add(new Endow(SkillIds.SA_FROSTWEAPON, SageSc.WaterWeapon));
        add(new Endow(SkillIds.SA_LIGHTNINGLOADER, SageSc.WindWeapon));
        add(new Endow(SkillIds.SA_SEISMICWEAPON, SageSc.EarthWeapon));
        add(new MagicRod());
        add(new ElementField(SkillIds.SA_VOLCANO));
        add(new ElementField(SkillIds.SA_DELUGE));
        add(new ElementField(SkillIds.SA_VIOLENTGALE));
        add(new LandProtector());
        add(new CastCancel());
        add(new HocusPocus());
        add(new CreateConverter());
        foreach (var id in new[] { SkillIds.SA_ELEMENTWATER, SkillIds.SA_ELEMENTGROUND, SkillIds.SA_ELEMENTFIRE, SkillIds.SA_ELEMENTWIND })
            add(new ElementalChange(id));
        // the Hocus-Pocus results (src/map/skills/mage/*.cpp)
        add(new StatusSkillImpl(SkillIds.SA_REVERSEORCISH));
        add(new Coma());
        add(new GrimReaper());
        add(new GoldDigger());
        add(new Rejuvenation());
        add(new NothingButShow(SkillIds.SA_GRAVITY));
        add(new NothingButShow(SkillIds.SA_QUESTION));
        add(new Suicide());
        add(new Leveling());
        add(new MonsterChant());
    }

    // ---- SA_FREECAST (unit.cpp:1813, 2565-2566, 2763-2764, 3230, 3448-3449; skill.cpp:4888-4892, 5269-5273;
    //      status.cpp:6398-6400, 8040-8044) ----

    /// <summary>The SA_FREECAST level while a cast is running (status_calc speed / ASPD), else 0.</summary>
    public static int FreeCastLevel(Player p) => p.Cast.Casting ? SkillTree.Check(p, SkillIds.SA_FREECAST) : 0;

    /// <summary>unit_can_move / unit_attack_timer_sub: a running cast stops the unit, unless a player has SA_FREECAST
    /// (guild skills always stop).</summary>
    public static bool CastBlocksMove(Unit u) =>
        u.Cast.Casting && (u is not Player p || SkillTree.Check(p, SkillIds.SA_FREECAST) <= 0
            || p.Map?.Data?.Skills.Get(u.Cast.SkillId)?.Inf2.Contains("IsGuild") == true);

    /// <summary>unit_can_move (unit.cpp:1813): like CastBlocksMove, but a Royal Guard walks while casting LG_EXEEDBREAK.</summary>
    public static bool CastBlocksWalk(Unit u) => CastBlocksMove(u) && u.Cast.SkillId != RoyalGuardSkills.LG_EXEEDBREAK;

    /// <summary>status_calc_speed while casting (status.cpp:8040-8044): 160 - 10 * lv for LG_EXEEDBREAK, 175 - 5 * SA_FREECAST,
    /// 0 when not casting.</summary>
    public static int CastSpeedRate(Player p) =>
        !p.Cast.Casting ? 0
        : p.Cast.SkillId == RoyalGuardSkills.LG_EXEEDBREAK ? 160 - 10 * p.Cast.SkillLv
        : SkillTree.Check(p, SkillIds.SA_FREECAST) is var fc and > 0 ? 175 - 5 * fc : 0;

    /// <summary>status_calc_bl(SCB_SPEED | SCB_ASPD) when a Free Cast caster (or an Exceed Break cast) starts or ends a cast.</summary>
    public static void FreeCastRecalc(MapInstance map, Player? sd)
    {
        if (sd is null || map.Data is null || SkillTree.Check(sd, SkillIds.SA_FREECAST) <= 0 && sd.Cast.SkillId != RoyalGuardSkills.LG_EXEEDBREAK) return;
        StatusChange.Recalc(map, sd);
    }

    /// <summary>unit_skilluse_id2 (unit.cpp:2231-2237): Cast Cancel remembers the cast it ends; the cast is cancelled here
    /// (rathena does it in castendNoDamageId through unit_skillcastcancel, with the old timer still running).</summary>
    public static void RecordCastCancel(MapInstance map, Unit src)
    {
        var ud = src.Cast;
        if (src is Player sd && ud.SkillId != SkillIds.SA_CASTCANCEL)
        {
            sd.SkillState.SkillIdOld = ud.SkillId;
            sd.SkillState.SkillLvOld = ud.SkillLv;
        }
        UnitSkill.CastCancel(map, src);
    }

    /// <summary>clif_parse_SelectArrow: the Elemental Converter chosen from SA_CREATECON's list (AC_MAKINGARROW,
    /// GC_POISONINGWEAPON and NC_MAGICDECOY are not ported).</summary>
    // Ported from rathena src/map/clif.cpp clif_parse_SelectArrow (commit 1c33058), GPL-3.0
    public static void SelectArrow(MapInstance map, Player sd, int itemId)
    {
        var st = sd.SkillState;
        if (Items.Trade.IsTrading(sd))
        {
            UnitSkill.Fail(sd, sd.Cast.SkillId);
            st.MenuSkillId = st.MenuSkillVal = 0;
            return;
        }
        if (st.MenuSkillId == ClassicGapSkills.AC_MAKINGARROW) ClassicGapSkills.ArrowCreate(map, sd, itemId); // clif.cpp:13470-13472
        else if (st.MenuSkillId == SkillIds.SA_CREATECON) ProduceMix.Produce(map, sd, SkillIds.SA_CREATECON, itemId, 0, 0, 0, 1);
        else if (st.MenuSkillId == GuillotineCrossSkills.GC_POISONINGWEAPON) GuillotineCrossSkills.SelectPoison(map, sd, itemId); // clif.cpp:13476-13478
        else if (st.MenuSkillId == MechanicSkills.NC_MAGICDECOY) MechanicSkills.MagicDecoy(map, sd, itemId); // clif.cpp:13478-13480
        st.MenuSkillId = st.MenuSkillVal = 0; // clif_menuskill_clear
    }

    // Ported from rathena src/map/skills/mage/castcancel.cpp (commit 1c33058), GPL-3.0
    public sealed class CastCancel() : SkillImpl(SkillIds.SA_CASTCANCEL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is not Player sd) return;
            var old = map.Data!.Skills.Get(sd.SkillState.SkillIdOld);
            var lvOld = sd.SkillState.SkillLvOld;
            var sp = old is null || lvOld <= 0 ? 0 : old.Require.Sp[Math.Clamp(lvOld, 1, Data.SkillData.MaxSkillLevel) - 1];
            sp = sp * (90 - (lv - 1) * 20) / 100;
            if (sp > 0) SkillHelpers.Heal(map, sd, 0, -sp); // status_zap
        }
    }

    /// <summary>SA_ABRACADABRA: a random skill from abra_db, cast like an item skill by a player, at once by a monster.</summary>
    // Ported from rathena src/map/skills/mage/hocuspocus.cpp (commit 1c33058), GPL-3.0
    public sealed class HocusPocus() : SkillImpl(SkillIds.SA_ABRACADABRA)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var data = map.Data!;
            var abra = data.Abra;
            if (abra.Count == 0)
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
                return;
            }
            var abraSkillId = 0;
            var abraLv = 0;
            var checkedMax = abra.Count * 3;
            for (var checkedCount = 0; ; )
            {
                var spell = abra.Random(map.Random);
                abraSkillId = spell.SkillId;
                abraLv = Math.Min(lv, data.Skills.Get(abraSkillId)?.MaxLevel ?? lv);
                if (map.Random.Next(10000) < spell.Per[Math.Max(lv - 1, 0)]) break;
                if (checkedCount++ >= checkedMax) break;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is Player sd)
            {
                // player-casted: sd->state.abra_flag is not kept apart, the item skill path skips the requirements
                var st = sd.SkillState;
                st.SkillItem = abraSkillId;
                st.SkillItemLv = abraLv;
                st.SkillItemKeepRequirement = false;
                SkillItems.AutoRun(sd, data, abraSkillId, abraLv);
                return;
            }
            // mob-casted
            if (data.Skills.Get(abraSkillId) is not { } s) return;
            if ((s.Inf & (0x04 | 0x10)) != 0) UnitSkill.UseId(map, src, target.Id, abraSkillId, abraLv);
            else
            {
                var targetId = src.Target != 0 ? src.Target : (src as Mob)?.TargetId ?? 0;
                if (targetId == 0) return;
                if (UnitSkill.CastTypeOf(s) == CastType.Ground)
                {
                    var t = map.Find(targetId) ?? src;
                    UnitSkill.UsePos(map, src, t.X, t.Y, abraSkillId, abraLv);
                }
                else UnitSkill.UseId(map, src, targetId, abraSkillId, abraLv);
            }
        }
    }

    // Ported from rathena src/map/skills/mage/createelementalconverter.cpp and clif.cpp:19683-19704 (commit 1c33058), GPL-3.0
    public sealed class CreateConverter() : SkillImpl(SkillIds.SA_CREATECON)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var data = map.Data!;
            var pkt = new ZcMakingarrowList();
            foreach (var r in data.Produce.All) // skill_can_produce_mix(sd, nameid, 23, 1)
                if (ProduceMix.CanProduce(sd, data, r.NameId, 23, 1) != 0) pkt.Items.Add(new ZcMakingarrowListSub { ItemId = (uint)r.NameId });
            sd.Send(pkt);
            if (pkt.Items.Count > 0)
            {
                sd.SkillState.MenuSkillId = SkillId;
                sd.SkillState.MenuSkillVal = pkt.Items.Count;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>SA_ELEMENT*: SC_ELEMENTALCHANGE on a monster (status-immune monsters are not changed by players).</summary>
    // Ported from rathena src/map/skills/mage/elementalchange*.cpp, status.cpp:10937-10948 (commit 1c33058), GPL-3.0
    public sealed class ElementalChange(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player && (target is not Mob m || (m.Mode & MobMode.StatusImmune) != 0)) return;
            var sk = map.Data!.Skills.Get(SkillId)!;
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, sk.Sc, 100, lv, sk.GetElement(lv), UnitSkill.Time(map, SkillId, lv)));
        }
    }

    /// <summary>status_change_start SC_ELEMENTALCHANGE (status.cpp:10937-10948): lv 1 from a skill picks 1-4.</summary>
    public static void ElementalChangeValues(MapInstance map, ref int val1, ref int val2, ref int val3)
    {
        if (val2 == 0) val2 = map.Random.Next(10); // ELE_ALL
        if (val1 == 1 && val3 == 0) val1 = 1 + map.Random.Next(4);
        else if (val1 > 4) val1 = 4;
        val3 = 0;
    }

    // Ported from rathena src/map/skills/mage/coma.cpp (commit 1c33058), GPL-3.0
    public sealed class Coma() : SkillImpl(SkillIds.SA_COMA)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart1(map, src, target, map.Data!.Skills.Get(SkillId)!.Sc, 100, lv, UnitSkill.Time2(map, SkillId, lv)));
    }

    // Ported from rathena src/map/skills/mage/grimreaper.cpp (commit 1c33058), GPL-3.0
    public sealed class GrimReaper() : SkillImpl(SkillIds.SA_DEATH)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd && target is Mob m && (m.Mode & MobMode.StatusImmune) != 0) { UnitSkill.Fail(sd, SkillId); return; }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            ScriptUnits.Kill(map, target);
        }
    }

    // Ported from rathena src/map/skills/mage/golddigger.cpp (commit 1c33058), GPL-3.0
    public sealed class GoldDigger() : SkillImpl(SkillIds.SA_FORTUNE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is Player sd) Status.Experience.GetZeny(sd, SkillHelpers.Level(target) * 100);
        }
    }

    // Ported from rathena src/map/skills/mage/rejuvenation.cpp (commit 1c33058), GPL-3.0
    public sealed class Rejuvenation() : SkillImpl(SkillIds.SA_FULLRECOVERY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            // status_percent_heal(target, 100, 100); status_isimmune (bNoMagicDamage) is not checked
            SkillHelpers.Heal(map, target, Combat.MaxHp(target), target is Player p ? p.Character.MaxSp : 0);
        }
    }

    // SA_GRAVITY / SA_QUESTION: do nothing but show (gravity.cpp, questioning.cpp)
    public sealed class NothingButShow(int skillId) : SkillImpl(skillId)
    {
        private const int EtQuestion = 1;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (SkillId == SkillIds.SA_QUESTION) map.SendArea(src.X, src.Y, new ZcEmotion { Gid = src.Id, Type = EtQuestion });
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    // Ported from rathena src/map/skills/mage/suicide.cpp (commit 1c33058), GPL-3.0
    public sealed class Suicide() : SkillImpl(SkillIds.SA_INSTANTDEATH)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            ScriptUnits.Kill(map, src);
        }
    }

    // Ported from rathena src/map/skills/mage/leveling.cpp (commit 1c33058), GPL-3.0
    public sealed class Leveling() : SkillImpl(SkillIds.SA_LEVELUP)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is Player sd && Status.Experience.NextBaseExp(sd, map.Data!) is var next and > 0)
                ScriptUnits.GainExp(map, sd, map.Data!, next * 10 / 100, 0);
        }
    }

    /// <summary>SA_SUMMONMONSTER: mob_once_spawn(sd, .., "--ja--", -1 = a random Dead Branch monster, 1, "", SZ_SMALL, AI_NONE).</summary>
    // Ported from rathena src/map/skills/mage/monsterchant.cpp, mob.cpp:640-727 (commit 1c33058), GPL-3.0
    public sealed class MonsterChant() : SkillImpl(SkillIds.SA_SUMMONMONSTER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is not Player || map.World is not { } world) return;
            var mobId = map.Data!.MobSummon.RandomId(MobSummonDb.BranchOfDeadTree, MobSummonDb.Rmf.DbRate, 0, map.Random);
            if (map.Data.Mobs.Get(mobId) is not { } mob) return;
            var md = new Mob(world.NewUnitId(), mob, null, Spawner.ParseName("--ja--", mob), 0, src.X, src.Y)
            {
                HpBars = map.Data.Battle.Get("monster_hp_bars_info", 1) != 0,
            };
            Spawner.Spawn(map, md); // SZ_SMALL: special_state.size stays 0, the normal look
        }
    }

    /// <summary>The Renewal Auto Spell list with the Auto Spell level each needs to be above (clif.cpp:8415-8426).</summary>
    private static readonly (int SkillId, int Required)[] AutoSpellList =
    [
        (SkillIds.MG_FIREBOLT, 0), (SkillIds.MG_COLDBOLT, 0), (SkillIds.MG_LIGHTNINGBOLT, 0), (SkillIds.MG_SOULSTRIKE, 3),
        (SkillIds.MG_FIREBALL, 3), (SkillIds.WZ_EARTHSPIKE, 6), (SkillIds.MG_FROSTDIVER, 6), (SkillIds.MG_THUNDERSTORM, 9),
        (SkillIds.WZ_HEAVENDRIVE, 9),
    ];

    /// <summary>clif_autospell: ZC_AUTOSPELLLIST (0x0afb) with the bolts the player knows; opens the menu.</summary>
    public static void SendAutoSpellList(Player sd, int lv)
    {
        var list = new ZcAutospelllist();
        foreach (var (id, req) in AutoSpellList)
            if (lv > req && SkillTree.Check(sd, id) > 0) list.Skills.Add(new ZcAutospelllistSub { SkillId = id });
        sd.Send(list);
        sd.SkillState.MenuSkillId = SkillIds.SA_AUTOSPELL;
        sd.SkillState.MenuSkillVal = lv;
    }

    /// <summary>clif_parse_SelectAutoSpell + skill_autospell (skill.cpp:10706-10750, RENEWAL).</summary>
    public static void SelectAutoSpell(MapInstance map, Player sd, int skillId)
    {
        var st = sd.SkillState;
        if (st.MenuSkillId != SkillIds.SA_AUTOSPELL) return;
        var skillLv = st.MenuSkillVal;
        st.MenuSkillId = st.MenuSkillVal = 0; // clif_menuskill_clear
        if (skillId == 0 || map.Data!.Skills.Get(skillId) is null) return;
        var lv = SkillTree.Check(sd, skillId);
        if (skillLv == 0 || lv == 0) return; // must learn the skill before doing auto-spell
        if (!AutoSpellList.Any(a => a.SkillId == skillId && skillLv > a.Required)) return; // not offered at this level
        // half of Auto Spell's level unless a lower level is learned; the Sage link allows the bolts at 10 (skill.cpp:10719-10723)
        var maxlv = Math.Min(lv, skillId is SkillIds.MG_COLDBOLT or SkillIds.MG_FIREBOLT or SkillIds.MG_LIGHTNINGBOLT
            && SoulLinkerSkills.HasSpirit(sd, SoulLinkerSkills.SL_SAGE) ? 10 : skillLv / 2);
        StatusChange.ScStart4(map, sd, sd, SageSc.AutoSpell, 100, skillLv, skillId, maxlv, 0, UnitSkill.Time(map, SkillIds.SA_AUTOSPELL, skillLv));
    }

    /// <summary>battle_weapon_attack: the Auto Spell cast after a normal attack (battle.cpp:7489-7525).</summary>
    public static void AutoSpellOnAttack(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src.Sc.Get(SageSc.AutoSpell) is not { } sce || map.Random.Next(100) >= sce.Val4) return;
        var skillId = sce.Val2;
        var skillLv = sce.Val3;
        var i = map.Random.Next(100);
        if (SoulLinkerSkills.HasSpirit(src, SoulLinkerSkills.SL_SAGE)) i = 0; // max chance, no level reduction (battle.cpp:7494-7495)
        if (skillLv > 1)
        {
            if (i >= 50) skillLv /= 2;
            else if (i >= 15) skillLv--;
        }
        var data = map.Data!;
        if (data.Skills.Get(skillId) is not { } s || skillLv < 1) return;
        var sp = s.Require.Sp[skillLv - 1] * 2 / 3;
        if (!StatusChange.Charge(map, src, 0, sp)) return;
        switch (UnitSkill.CastTypeOf(s))
        {
            case CastType.Ground: UnitSkill.CastEndPos2(map, src, target.X, target.Y, skillId, skillLv, tick, 0); break;
            case CastType.NoDamage: UnitSkill.CastEndNoDamageId(map, src, target, skillId, skillLv, tick, 0); break;
            case CastType.Damage: UnitSkill.CastEndDamageId(map, src, target, skillId, skillLv, tick, 0); break;
        }
        var delay = UnitSkill.DelayFix(data, src, s, skillLv);
        if (src.CanActTick < tick + delay) src.CanActTick = Math.Max(tick + delay, src.CanActTick);
    }

    /// <summary>skill_attack: Magic Rod absorbs a magic skill aimed at its user (skill.cpp:2863-2874).</summary>
    public static SkillDamage MagicRodAbsorb(MapInstance map, Unit src, Unit dsrc, Unit bl, SkillDamage dmg, int skillId, int lv)
    {
        if (src != dsrc || bl.Sc.Get(SageSc.MagicRod) is not { } rod || map.Data!.Skills.Get(skillId) is not { } s || lv < 1) return dmg;
        var sp = s.Require.Sp[Math.Min(lv, SkillData.MaxSkillLevel) - 1] * rod.Val2 / 100;
        if (skillId == SkillIds.WZ_WATERBALL && lv > 1) sp /= (lv | 1) * (lv | 1); // estimate the SP of one water ball
        SkillHelpers.Heal(map, bl, 0, sp);
        return dmg with { Damage1 = 0, Damage2 = 0, Level = DamageLevel.Miss }; // no additional effect either
    }

    /// <summary>battle_attr_fix: the field statuses raise their element's ratio (battle.cpp:527-552, RENEWAL).</summary>
    public static int FieldElementBonus(StatusChanges? sc, int atkElem)
    {
        if (sc is null || sc.Empty) return 0;
        return atkElem switch
        {
            EleFire => sc.Get(SageSc.Volcano)?.Val3 ?? 0,
            EleWind => sc.Get(SageSc.ViolentGale)?.Val3 ?? 0,
            EleWater => sc.Get(SageSc.Deluge)?.Val3 ?? 0,
            _ => 0,
        };
    }

    /// <summary>status_calc_attack_element for the endows (status.cpp:8848-8859). -1 = no endow.</summary>
    public static int EndowElement(StatusChanges sc)
    {
        if (sc.Has(SageSc.WaterWeapon)) return EleWater;
        if (sc.Has(SageSc.EarthWeapon)) return EleEarth;
        if (sc.Has(SageSc.FireWeapon)) return EleFire;
        if (sc.Has(SageSc.WindWeapon)) return EleWind;
        return -1;
    }

    /// <summary>status_change_start's values for the Sage statuses (status.cpp:10911-10913, 10985-11032).</summary>
    public static void StartValues(int type, ref int val1, ref int val2, ref int val3, ref int val4)
    {
        int[] enchant = [10, 14, 17, 19, 20], deluge = [5, 9, 12, 14, 15];
        var i = Math.Max((val1 - 1) % 5, 0);
        switch (type)
        {
            case SageSc.MagicRod: val2 = val1 * 20; break; // SP gained
            case SageSc.AutoSpell: val4 = val1 * 2; break; // RENEWAL: chance of casting
            case SageSc.Volcano: val2 = 5 + val1 * 5; val3 = enchant[i]; break; // RENEWAL: ATK / MATK
            case SageSc.ViolentGale: val2 = val1 * 3; val3 = enchant[i]; break; // FLEE
            case SageSc.Deluge: val2 = deluge[i]; val3 = enchant[i]; break; // max HP %
        }
    }

    /// <summary>skill_unit_onplace for the element fields (skill.cpp:6513-6522): the field's status while on it.</summary>
    public static int FieldStatus(int skillId) => skillId switch
    {
        SkillIds.SA_VOLCANO => SageSc.Volcano,
        SkillIds.SA_DELUGE => SageSc.Deluge,
        SkillIds.SA_VIOLENTGALE => SageSc.ViolentGale,
        _ => 0,
    };

    /// <summary>map_flag_vs.</summary>
    private static bool IsVs(MapInstance map) => map.World is { } w && WoeBattle.FlagVs(w, map.Name);

    public static bool IsElementField(int skillId) =>
        skillId is SkillIds.SA_VOLCANO or SkillIds.SA_DELUGE or SkillIds.SA_VIOLENTGALE or SkillIds.SA_LANDPROTECTOR;

    public sealed class Hindsight() : SkillImpl(SkillIds.SA_AUTOSPELL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is Player sd)
            {
                SendAutoSpellList(sd, lv); // workinprogress WIP_DISABLE_ALL not ported
                return;
            }
            int maxlv = 1, spellid = 0;
            if (lv >= 10) { spellid = SkillIds.MG_FROSTDIVER; maxlv = lv - 9; }
            else if (lv >= 8) { spellid = SkillIds.MG_FIREBALL; maxlv = lv - 7; }
            else if (lv >= 5) { spellid = SkillIds.MG_SOULSTRIKE; maxlv = lv - 4; }
            else if (lv >= 2)
            {
                int[] bolts = [SkillIds.MG_COLDBOLT, SkillIds.MG_FIREBOLT, SkillIds.MG_LIGHTNINGBOLT];
                spellid = bolts[map.Random.Next(3)];
                maxlv = lv - 1;
            }
            else if (lv > 0) { spellid = SkillIds.MG_NAPALMBEAT; maxlv = 3; }
            if (spellid > 0)
                StatusChange.ScStart4(map, src, src, SageSc.AutoSpell, 100, lv, spellid, maxlv, 0, UnitSkill.Time(map, SkillId, lv));
        }
    }

    public sealed class SpellBreaker() : SkillImpl(SkillIds.SA_SPELLBREAKER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            int sp;
            if (target is Player dstsd && dstsd.Sc.Has(SageSc.MagicRod))
            {
                // the Magic Rod user takes 20% of the caster's SP
                sp = Combat.StatusOf(src).MaxSp * 20 / 100;
                if (src is Player sp1) sp = Math.Min(sp, sp1.Character.Sp);
                StatusChange.Charge(map, src, 0, sp);
                SkillHelpers.Heal(map, target, 0, sp);
                return;
            }
            var ud = target.Cast;
            if (ud.Timer is null) return; // nothing to cancel
            var tstatus = Combat.StatusOf(target);
            var hp = 0;
            if (target is Mob tm && (tm.Mode & MobMode.StatusImmune) != 0)
            {
                if (map.Random.Next(100) < 90) { if (sd is not null) UnitSkill.Fail(sd, SkillId); return; } // only 10% against status immune
            }
            else if (lv >= 5 && (target is not Player || IsVs(map))) // RENEWAL: no HP damage on bosses
                hp = tstatus.MaxHp / 50; // siphon 2% HP at level 5
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var castId = ud.SkillId;
            var castLv = ud.SkillLv;
            UnitSkill.CastCancel(map, target);
            sp = map.Data!.Skills.Get(castId) is { } cs && castLv > 0 ? cs.Require.Sp[Math.Min(castLv, SkillData.MaxSkillLevel) - 1] : 0;
            StatusChange.Charge(map, target, 0, Math.Min(sp, target is Player tp ? tp.Character.Sp : 0)); // status_zap
            SkillHelpers.Heal(map, src, 0, sp * (25 * (lv - 1)) / 100); // recover some of the SP used
            if (hp != 0 && hp < Combat.Hp(target)) // a lethal amount does nothing
            {
                Combat.ClifDamage(map, src, target, tick, 0, 0, hp, 0, DamageType.Normal, 0, false);
                Combat.BattleDamage(map, src, target, hp, 1, DamageLevel.Def, tick);
                SkillHelpers.Heal(map, src, hp / 2, 0); // recover 50% of the damage dealt
            }
        }
    }

    public sealed class Dispell() : SkillImpl(SkillIds.SA_DISPELL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var splash = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            if ((flag & 1) == 0 && splash >= 1)
            {
                // affect all targets on the splash area
                foreach (var t in map.UnitsInRange(target.X, target.Y, splash).Where(u => Combat.CheckDistance(target, u, splash)).ToList())
                    if (t is Player or Mob or Companion) CastEndNoDamageId(map, src, t, lv, tick, flag | 1);
                return;
            }
            var sd = src as Player;
            var dstsd = target as Player;
            if (sd is not null && dstsd is not null && !IsVs(map)
                && (PvpState.Of(sd).DuelGroup == 0 || PvpState.Of(sd).DuelGroup != PvpState.Of(dstsd).DuelGroup)
                && (sd.Character.PartyId is null or 0 || sd.Character.PartyId != dstsd.Character.PartyId))
                return; // outside PvP only party members, and no fail message
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var data = map.Data!;
            if ((dstsd is not null && data.Jobs.IsJob(data.Jobs.Get(dstsd.Character.Class)?.MapId ?? 0, JobDb.SecondMask, "SOUL_LINKER"))
                || SoulLinkerSkills.HasSpirit(target, SoulLinkerSkills.SL_ROGUE) // the Rogue spirit defends against dispel (dispell.cpp:26)
                || map.Random.Next(100) >= 50 + 10 * lv)
            {
                if (sd is not null) UnitSkill.Fail(sd, SkillId);
                return;
            }
            if (target is Mob md && (md.Mode & MobMode.StatusImmune) != 0) return; // status_isimmune
            if (target is Player dst) BonusScripts.Clear(map, dst, data, BonusScripts.BsfRemOnDispell); // dispell.cpp:36-38
            else if (target is Mob unlock) unlock.TargetId = 0; // mob_unlocktarget
            foreach (var e in target.Sc.All.ToList())
            {
                if (data.StatusChanges.Get(e.Type) is not { } scdb || scdb.Flags.Contains("NoDispell")) continue;
                if (e.Type == ScAssumptio && target is Mob) continue;
                if (e.Type is ScBerserk or MinstrelSc.SaturdayNightFever) e.Val2 = 0; // a dispelled Berserk does not set HP to 100 (dispell.cpp:68-69)
                StatusChange.End(map, target, e.Type);
            }
        }

        private const int ScAssumptio = 115; // status.hpp
    }

    public sealed class Endow(int skillId, int sc) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is Player dst && dst.Status.Weapon == 0) // W_FIST
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                UnitSkill.NoDamage(map, src, target, SkillId, lv, false);
                return;
            }
            // RENEWAL: always succeeds
            UnitSkill.NoDamage(map, src, target, SkillId, lv, StatusChange.ScStart1(map, src, target, sc, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    public sealed class MagicRod() : SkillImpl(SkillIds.SA_MAGICROD)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, src, SkillId, lv); // RENEWAL
            StatusChange.ScStart1(map, src, target, SageSc.MagicRod, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    public sealed class ElementField(int skillId) : SkillImpl(skillId)
    {
        [ThreadStatic] private static bool _noConsume;

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            _noConsume = false;
            // does not consume if a field is already active (skill.cpp volcano.cpp)
            if (SkillUnits.Groups(map).FirstOrDefault(g => g.SrcId == src.Id && IsElementField(g.SkillId)) is { } old
                && old.SkillId != SkillIds.SA_LANDPROTECTOR && old.Limit - (tick - old.Tick) > 0)
                _noConsume = true;
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
        }

        public override bool SkipConsume(Unit src) => _noConsume;
    }

    public sealed class LandProtector() : SkillImpl(SkillIds.SA_LANDPROTECTOR)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    /// <summary>
    /// SA_CLASSCHANGE (classchange.cpp:12-38) and SA_MONOCELL (monocell.cpp:12-38): a monster becomes a random one of
    /// MOBG_CLASSCHANGE or a Poring. A player fails on a status-immune monster; when the new monster is status immune its
    /// common ailments and a few other statuses end.
    /// </summary>
    public sealed class MobChange(int id) : SkillImpl(id)
    {
        private const int MobIdPoring = 1002; // mob.hpp MOBID_PORING
        private const int ScCommonMin = 0, ScCommonMax = 11; // SC_STONE .. SC_STONEWAIT (status.hpp)
        private static readonly string[] Extra = ["SC_QUAGMIRE", "SC_PROVOKE", "SC_ROKISWEIL", "SC_GRAVITATION", "SC_SUITON",
            "SC_STRIPWEAPON", "SC_STRIPSHIELD", "SC_STRIPARMOR", "SC_STRIPHELM", "SC_BLADESTOP"];

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is not Mob md) return;
            if (src is Player sd && (md.Mode & MobMode.StatusImmune) != 0) { UnitSkill.Fail(sd, SkillId); return; }
            var data = map.Data!;
            var cls = SkillId == SkillIds.SA_MONOCELL ? MobIdPoring
                : data.MobSummon.RandomId(MobSummonDb.ClassChange, MobSummonDb.Rmf.DbRate, 0, map.Random);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            MobSkills.ClassChange(map, md, cls);
            if ((md.Mode & MobMode.StatusImmune) == 0) return;
            for (var i = ScCommonMin; i <= ScCommonMax; i++)
                if (md.Sc.Has(i)) StatusChange.End(map, md, i);
            foreach (var name in Extra)
                if (data.StatusChanges.IdOf(name) is >= 0 and var type && md.Sc.Has(type)) StatusChange.End(map, md, type);
        }
    }

    /// <summary>SA_TAMINGMONSTER (beastlyhypnosis.cpp:12-20): on a monster, a player may catch any of them as a pet.</summary>
    public sealed class BeastlyHypnosis() : SkillImpl(SkillIds.SA_TAMINGMONSTER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is Player sd && target is Mob) PetPort.CatchStart(sd, 0, PetCatchFlag.UniversalAll);
        }
    }
}
