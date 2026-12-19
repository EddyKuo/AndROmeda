// Creator (Biochemist) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/merchant/aidcondensedpotion.cpp (CR_SLIMPITCHER), fullprotection.cpp (CR_FULLPROTECTION),
//   aciddemonstration.cpp (CR_ACIDDEMONSTRATION, RENEWAL), plantcultivation.cpp (CR_CULTIVATION);
//   src/map/skill.cpp:9876-9880 (Slim Pitcher and Plant Cultivation only use the level's item, in UnitSkill.Consume);
//   src/map/mob.hpp MOBID_*_PLANT / MOBID_BLACK_MUSHROOM.
// Coverage (Creator, job 4019 / 4041 baby):
//   CR_SLIMPITCHER       done (the level's potion, its script run with potion_flag; heals the party / guild in 7x7)
//   CR_FULLPROTECTION    done (SC_CP_WEAPON / SHIELD / ARMOR / HELM on what the player wears)
//   CR_ACIDDEMONSTRATION done (RENEWAL ratio, halved on players; breaks weapon / armor 1% a level)
//   CR_CULTIVATION       done (a mushroom or plant on an empty cell, 50%; it goes after 5 minutes)
//   CR_ALCHEMY, CR_SYNTHESISPOTION: no skill implementation in rathena 1c33058 (skill_db only)
// Slim Pitcher skips the Emperium and CLASS_BATTLEFIELD monsters (aidcondensedpotion.cpp:22-23). The plants are spawned
// with SZ_SMALL, which is special_state.size 0, the normal look (mob.cpp:483, clif.cpp:1731-1734): nothing to do.
// Accepted difference: Slim Pitcher thrown by a monster (aidcondensedpotion.cpp:117-140) is left out. No monster has it in
// db/re/mob_skill_db.txt, only a clone of a Creator could cast it, and the potion's script needs a player to run here.
using System.Runtime.CompilerServices;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

public static class CreatorSkills
{
    public const int CR_CULTIVATION = 491;
    private const int EmperiumMobId = 1288, ScCriticalWound = 253;
    private const int RedPlant = 1078, BluePlant = 1079, GreenPlant = 1080, YellowPlant = 1081, WhitePlant = 1082, ShiningPlant = 1083,
        BlackMushroom = 1084;

    public static void Register(Action<SkillImpl> add)
    {
        add(new AidCondensedPotion());
        add(new FullProtection());
        add(new AcidDemonstration());
        add(new PlantCultivation());
    }

    /// <summary>CR_SLIMPITCHER: the potion's heal splashes the caster's party and guild around the cell.</summary>
    public sealed class AidCondensedPotion() : SkillImpl(SkillIds.CR_SLIMPITCHER)
    {
        [ThreadStatic] private static bool _noConsume;
        // potion_hp / potion_sp of the throw that is being splashed
        [ThreadStatic] private static int _potionHp, _potionSp;

        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // Updated to block Slim Pitcher from working on barricades and guardian stones.
            if (target is Mob { Data.Id: EmperiumMobId } || target is Mob { Data.Class: MobClass.Battlefield }) return; // aidcondensedpotion.cpp:22-23
            if (_potionHp == 0 && _potionSp == 0) return;
            var tstatus = Combat.StatusOf(target);
            int hp = _potionHp * (100 + tstatus.Vit * 2) / 100, sp = _potionSp * (100 + tstatus.Int * 2) / 100;
            if (target is Player dstsd)
            {
                var heal2 = dstsd.Status.Bonus.SkillHeal2.FirstOrDefault(b => b.Id == SkillId)?.Val ?? 0;
                if (hp != 0) hp = hp * (100 + SkillTree.Check(dstsd, SkillIds.SM_RECOVERY) * 10 + heal2) / 100;
                if (sp != 0) sp = sp * (100 + SkillTree.Check(dstsd, SkillIds.MG_SRECOVERY) * 10 + heal2) / 100;
            }
            var tsc = target.Sc;
            if (!tsc.Empty)
            {
                var penalty = 0;
                if (tsc.Get(SorcererSc.WaterInsignia) is { Val1: 2 })
                {
                    hp += hp / 10;
                    sp += sp / 10;
                }
                if (tsc.Get(ScCriticalWound) is { } cw) penalty += cw.Val2;
                if (tsc.Get(GuillotineCrossSkills.ScDeathHurt) is { Val3: 1 }) penalty += 20;
                if (tsc.Has(ScNoRecoverState)) penalty = 100;
                if (penalty > 0)
                {
                    hp -= hp * penalty / 100;
                    sp -= sp * penalty / 100;
                }
            }
            if (hp > 0) UnitSkill.NoDamage(map, null, target, SkillIds.AL_HEAL, hp);
            if (sp > 0) UnitSkill.NoDamage(map, null, target, SkillIds.MG_SRECOVERY, sp);
            SkillHelpers.Heal(map, target, Math.Max(hp, 0), Math.Max(sp, 0));
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (src is not Player sd) return;
            var data = map.Data!;
            var sk = data.Skills.Get(SkillId)!;
            var i = lv % 11 - 1;
            var itemId = i >= 0 && i < sk.Require.ItemId.Length ? sk.Require.ItemId[i] : 0;
            var it = itemId > 0 ? sd.Inventory.Where(e => e.NameId == itemId).OrderBy(e => e.Index).FirstOrDefault() : null;
            if (it is null || data.Items.Get(itemId) is not { } d || it.Amount < sk.Require.Amount[i])
            {
                UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
                return;
            }
            ItemUse.BeginPotion();
            try
            {
                if (data.Status.Scripts is { } runner && !string.IsNullOrWhiteSpace(d.Script))
                    runner.Run(new ItemScriptCall(sd, d, ItemScriptKind.Use));
            }
            finally { ItemUse.EndPotion(); }
            //Apply skill bonuses
            var bonus = SkillTree.Check(sd, SkillIds.CR_SLIMPITCHER) * 10 + SkillTree.Check(sd, SkillIds.AM_POTIONPITCHER) * 10
                + SkillTree.Check(sd, SkillIds.AM_LEARNINGPOTION) * 5 + (sd.Status.Bonus.SkillHeal.FirstOrDefault(b => b.Id == SkillId)?.Val ?? 0);
            var potionHp = ItemUse.PotionHp * (100 + bonus) / 100;
            var potionSp = ItemUse.PotionSp * (100 + bonus) / 100;
            // Final heal increased by HPlus.
            var hplus = sd.Status.Hplus;
            if (hplus > 0)
            {
                potionHp += potionHp * hplus / 100;
                potionSp += potionSp * hplus / 100;
            }
            if (potionHp <= 0 && potionSp <= 0) return;
            var splash = sk.GetSplash(lv);
            var f = flag | SkillFlag.BctParty | SkillFlag.BctGuild | 1;
            _potionHp = potionHp;
            _potionSp = potionSp;
            try
            {
                SkillAttack.ForEachInArea(map, x - splash, y - splash, x + splash, y + splash, src, f,
                    bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f));
            }
            finally { _potionHp = _potionSp = 0; }
        }
    }

    private static readonly int[] FullProtectionSc = [StripSc.CpWeapon, StripSc.CpShield, StripSc.CpArmor, StripSc.CpHelm];
    private static readonly uint[] FullProtectionEquip = [(uint)EquipPos.HandR, (uint)EquipPos.HandL, (uint)EquipPos.Armor, (uint)EquipPos.HeadTop];

    /// <summary>CR_FULLPROTECTION: Chemical Protection for every piece the player wears.</summary>
    public sealed class FullProtection() : SkillImpl(SkillIds.CR_FULLPROTECTION)
    {
        [ThreadStatic] private static bool _noConsume;

        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            var time = UnitSkill.Time(map, SkillId, lv);
            var s = 0;
            for (var i = 0; i < FullProtectionSc.Length; i++)
            {
                if (target is not Player dstsd || !dstsd.Inventory.Any(e => (e.Equip & FullProtectionEquip[i]) != 0)) continue;
                StatusChange.ScStart1(map, src, target, FullProtectionSc[i], 100, lv, time);
                s++;
            }
            if (src is Player sd && s == 0)
            {
                UnitSkill.Fail(sd, SkillId);
                _noConsume = true; // Don't consume item requirements
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>CR_ACIDDEMONSTRATION (RENEWAL): a weapon skill by INT and the target's VIT; may break weapon and armor.</summary>
    public sealed class AcidDemonstration() : WeaponSkillImpl(SkillIds.CR_ACIDDEMONSTRATION)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 * lv + src.Status.Int + target.Status.Vit; // !TODO: Confirm status bonus
            if (target.Unit is Player) ratio /= 2;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            EquipBreak.Break(map, src, target, EquipBreak.EqpWeapon | EquipBreak.EqpArmor, 100 * lv, SkillFlag.BctEnemy);
    }

    private static int _fallbackUnitId = 1_950_000_000;

    /// <summary>CR_CULTIVATION: grows a mushroom (lv 1) or a plant (lv 2) on an empty cell, half of the time.</summary>
    public sealed class PlantCultivation() : SkillImpl(CR_CULTIVATION)
    {
        [ThreadStatic] private static bool _noConsume;

        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (src is not Player sd) return;
            if (map.UnitsInRange(x, y, 0).Any(b => b.X == x && b.Y == y && b is Player or Mob or Companion))
            {
                UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
                return;
            }
            UnitSkill.PosEffect(map, src, SkillId, lv, x, y, tick);
            if (map.Random.Next(100) < 50)
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            int mobId;
            if (lv == 1) mobId = BlackMushroom + map.Random.Next(2);
            else
            {
                var r = map.Random.Next(100);
                mobId = r < 30 ? GreenPlant : r < 55 ? RedPlant : r < 80 ? YellowPlant : r < 90 ? WhitePlant : r < 98 ? BluePlant : ShiningPlant;
            }
            var data = map.Data!;
            if (data.Mobs.Get(mobId) is not { } mob) return;
            var id = map.World is { } w ? w.NewUnitId() : Interlocked.Increment(ref _fallbackUnitId);
            var md = new Mob(id, mob, null, Spawner.ParseName("--ja--", mob), 0, x, y)
            {
                HpBars = data.Battle.Get("monster_hp_bars_info", 1) != 0,
            };
            var t = UnitSkill.Time(map, SkillId, lv);
            if (Spawner.Spawn(map, md) != 0) return;
            if (t > 0) md.DeleteTimer = map.Actor.AddTimer(map.Now + t, _ => RemovePlant(map, md));
        }
    }

    /// <summary>mob_timer_delete: unit_free(bl, CLR_TELEPORT).</summary>
    private static void RemovePlant(MapInstance map, Mob md)
    {
        md.DeleteTimer = null;
        if (md.Map != map || md.IsDead) return;
        Combat.StopAttack(map, md);
        map.Remove(md, VanishType.Teleport);
    }
}
