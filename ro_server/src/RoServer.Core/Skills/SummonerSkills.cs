// Summoner / Doram (SU_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/summoner/skill_factory_summoner.cpp (StatusSkillImpl: SU_ARCLOUSEDASH, SU_FRESHSHRIMP, SU_HIDE
//   (toggles), SU_STOOP), bite.cpp, scratch.cpp, lope.cpp, silvervinestemspear.cpp, catnippowdering.cpp,
//   catnipmeteor.cpp, silvervineroottwist.cpp, scaroftarou.cpp, pickypeck.cpp, lunaticcarrotbeat.cpp, tunabelly.cpp,
//   tunaparty.cpp, bunchofshrimp.cpp, powerofflock.cpp, spiritofsavage.cpp, hiss.cpp, nyanggrass.cpp, grooming.cpp,
//   purring.cpp, tastyshrimpparty.cpp, meowmeow.cpp, chattering.cpp;
//   skill.cpp:3898-3907 (SU_SV_ROOTTWIST_ATK timer), 5822-5828 (meteor delay), 6678-6688 (UNT_CATNIPPOWDER,
//   UNT_NYANGGRASS), 7745 (leaving Nyang Grass), 12363-12474 (the falling units);
//   status.cpp:12608-12688 (SU status values), 15055-15066 (SC_BITESCAR, SC_FRESHSHRIMP timers), 6876 (Arclouse
//   AGI), 7408-7411 (Catnip, Chattering WATK), 7711-7736 (Grooming FLEE, Hiss / Doram FLEE2), 8126-8184 (speed);
//   battle.cpp:1391-1399 (SC_TUNAPARTY shield), 1872-1873 (SC_SU_STOOP -90%), 6573-6575 (SU_SV_ROOTTWIST_ATK misc,
//   Battle/MiscAttack.cs).
// Differences: SU_SVG_SPIRIT's map_foreachinpath is the band of Skills.SkillAttack.ForEachInDir.
// Passives: status.cpp:3152-3158, 3316-3322 (Max HP / SP), 4287-4288 (INT), 4440-4522 (CRIT, HIT, range, FLEE),
//   4933-4944 (ATK / MATK rates), 4985-4989 (SC_SPRITEMABLE / SC_SOULATTACK); battle.cpp:2465-2468 (STR base),
//   4680-4686 (SU_POWEROFLIFE), 5316-5317 (long normal attacks); skill.cpp:610-621 (heal); pc.cpp:7309-7310 (Tuna
//   Belly cooldown). SC_NYANGGRASS DEF / MDEF is in Skills/TaekwonHooks.cs (NyangGrassDefs).
// The Hyun Rok element and SC_COLORS_OF_HYUN_ROK_BUFF of the meteor are SpiritHandlerSkills.Element / MeteorBonus
// (modifyElement, battle.cpp:6160-6164).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

/// <summary>status.hpp sc_type of the Doram statuses.</summary>
public static class SummonerSc
{
    public const int SuHide = 628, SuStoop = 629, SpriteMable = 630, CatnipPowder = 631, SvRootTwist = 632, BiteScar = 633,
        ArclouseDash = 634, TunaParty = 635, Shrimp = 636, FreshShrimp = 637, Hiss = 675, NyangGrass = 676, Grooming = 677,
        ShrimpBlessing = 678, Chattering = 679, DoramWalkSpeed = 680, DoramMatk = 681, DoramFlee2 = 682, DoramSvsp = 683,
        SoulAttack = 769, Fear = 309;
}

public static class SummonerSkills
{
    public const int SU_BASIC_SKILL = 5018, SU_BITE = 5019, SU_HIDE = 5020, SU_SCRATCH = 5021, SU_STOOP = 5022, SU_LOPE = 5023,
        SU_SPRITEMABLE = 5024, SU_POWEROFLAND = 5025, SU_SV_STEMSPEAR = 5026, SU_CN_POWDERING = 5027, SU_CN_METEOR = 5028,
        SU_SV_ROOTTWIST = 5029, SU_SV_ROOTTWIST_ATK = 5030, SU_POWEROFLIFE = 5031, SU_SCAROFTAROU = 5032, SU_PICKYPECK = 5033,
        SU_PICKYPECK_DOUBLE_ATK = 5034, SU_ARCLOUSEDASH = 5035, SU_LUNATICCARROTBEAT = 5036, SU_POWEROFSEA = 5037,
        SU_TUNABELLY = 5038, SU_TUNAPARTY = 5039, SU_BUNCHOFSHRIMP = 5040, SU_FRESHSHRIMP = 5041, SU_CN_METEOR2 = 5042,
        SU_LUNATICCARROTBEAT2 = 5043, SU_SOULATTACK = 5044, SU_POWEROFFLOCK = 5045, SU_SVG_SPIRIT = 5046, SU_HISS = 5047,
        SU_NYANGGRASS = 5048, SU_GROOMING = 5049, SU_PURRING = 5050, SU_SHRIMPARTY = 5051, SU_SPIRITOFLIFE = 5052,
        SU_MEOWMEOW = 5053, SU_SPIRITOFLAND = 5054, SU_CHATTERING = 5055, SU_SPIRITOFSEA = 5056;

    public static void Register(Action<SkillImpl> add)
    {
        foreach (var id in new[] { SU_ARCLOUSEDASH, SU_FRESHSHRIMP, SU_STOOP }) add(new StatusSkillImpl(id));
        add(new StatusSkillImpl(SU_HIDE, true));
        add(new Ratio(SU_BITE, (_, _, _) => 100));
        add(new Scratch());
        add(new Lope());
        add(new StemSpear());
        add(new Field(SU_CN_POWDERING));
        add(new Field(SU_NYANGGRASS));
        add(new CatnipMeteor(SU_CN_METEOR));
        add(new CatnipMeteor(SU_CN_METEOR2));
        add(new RootTwist());
        add(new ScarOfTarou());
        add(new PickyPeck(SU_PICKYPECK));
        add(new PickyPeck(SU_PICKYPECK_DOUBLE_ATK));
        add(new CarrotBeat(SU_LUNATICCARROTBEAT));
        add(new CarrotBeat(SU_LUNATICCARROTBEAT2));
        add(new TunaBelly());
        add(new SelfStatus(SU_TUNAPARTY));
        add(new SelfStatus(SU_GROOMING));
        add(new SelfStatus(SU_CHATTERING));
        foreach (var id in new[] { SU_BUNCHOFSHRIMP, SU_HISS, SU_PURRING, SU_MEOWMEOW, SU_SHRIMPARTY }) add(new PartyStatus(id));
        add(new PowerOfFlock());
        add(new SpiritOfSavage());
    }

    /// <summary>The caster's maximum HP share SU_SPIRITOFLIFE adds to the animal skills.</summary>
    private static void SpiritOfLife(BattleUnit src, ref int ratio)
    {
        if (src.Player is { } sd && SkillTree.Check(sd, SU_SPIRITOFLIFE) > 0 && Combat.MaxHp(sd) > 0)
            ratio += (int)((long)ratio * Combat.Hp(sd) / Combat.MaxHp(sd));
    }

    /// <summary>pc_search_inventory(sd, item) &gt;= 0.</summary>
    private static bool HasItem(Player sd, int item) => item != 0 && sd.Inventory.Any(i => i.NameId == item && i.Amount > 0);

    private static bool HasSkill(Unit u, int skillId) => u is Player p && SkillTree.Check(p, skillId) > 0;

    /// <summary>A weapon skill with a plain ratio.</summary>
    public class Ratio(int skillId, Func<BattleUnit, BattleUnit, int, int> add) : WeaponSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += add(src, target, lv);
    }

    /// <summary>SU_SCRATCH (scratch.cpp): a bleeding splash.</summary>
    public sealed class Scratch() : SplashSkillImpl(SU_SCRATCH)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += -50 + 50 * lv;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart2(map, src, target, Sc.Bleeding, lv * 10 + 70, lv, src.Id, UnitSkill.Time(map, SkillId, lv));

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>SU_LOPE (lope.cpp): jump to the cell.</summary>
    public sealed class Lope() : SkillImpl(SU_LOPE)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (map.World is { } w && w.MapFlags.On(map.Name, MapFlags.NoTeleport)
                && !(w.MapFlags.On(map.Name, MapFlags.Battleground) || WoeBattle.FlagGvg2(w, map.Name)))
            { x = src.X; y = src.Y; }
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            if (TaekwonSkills.FreeCell(map, x, y) && Knockback.MovePos(map, src, x, y, true, false)) Knockback.Blown(map, src);
        }
    }

    /// <summary>SC_DORAM_SVSP (Spirit of Land): magic and ranged hits on the Summoner are answered with a Silvervine Stem Spear.</summary>
    // Ported from rathena src/map/skill.cpp:1788-1793 (commit 1c33058), GPL-3.0
    public static void SpearCounter(MapInstance map, Unit src, Unit bl, int skillId, int attackType, long tick)
    {
        const int bfLong = 0x40;
        if (bl is not Player sd || sd.IsDead || !sd.Sc.Has(SummonerSc.DoramSvsp) || (attackType & ((int)BattleFlagType.Magic | bfLong)) == 0) return;
        if (skillId != 0 && map.Data?.Skills.Get(skillId)?.Nk.Contains("NoDamage") == true) return;
        UnitSkill.CastEndDamageId(map, sd, src, SU_SV_STEMSPEAR, Math.Max(1, SkillTree.Check(sd, SU_SV_STEMSPEAR)), tick, 0);
    }

    /// <summary>SU_SV_STEMSPEAR (silvervinestemspear.cpp).</summary>
    public sealed class StemSpear() : SkillImpl(SU_SV_STEMSPEAR)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 600;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart2(map, src, target, Sc.Bleeding, 10, lv, src.Id, UnitSkill.Time2(map, SkillId, lv));

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (HasSkill(src, SU_SPIRITOFLAND))
                StatusChange.ScStart1(map, src, src, SummonerSc.DoramWalkSpeed, 100, 50, UnitSkill.Time(map, SU_SPIRITOFLAND, 1));
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>SU_CN_POWDERING, SU_NYANGGRASS (catnippowdering.cpp, nyanggrass.cpp): a field, plus SU_SPIRITOFLAND's buff.</summary>
    public sealed class Field(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (src is Player sd && SkillTree.Check(sd, SU_SPIRITOFLAND) > 0)
            {
                var t = UnitSkill.Time(map, SU_SPIRITOFLAND, 1);
                if (SkillId == SU_CN_POWDERING) StatusChange.ScStart1(map, src, src, SummonerSc.DoramFlee2, 100, sd.Character.BaseLevel * 10 / 12, t);
                else StatusChange.ScStart1(map, src, src, SummonerSc.DoramMatk, 100, sd.Character.BaseLevel, t);
            }
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0); // flag |= 1 only keeps the ammo; skill_unitsetting gets 0 (catnippowdering.cpp:18-19, nyanggrass.cpp:18-19)
        }
    }

    /// <summary>UNT_CATNIPPOWDER, UNT_NYANGGRASS (skill.cpp:6678-6688).</summary>
    public static bool FieldOnPlace(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl)
    {
        int type;
        if (g.SkillId == SU_CN_POWDERING)
        {
            if (g.SrcId == bl.Id) return true; // not the caster
            if (bl.Sc.Has(SummonerSc.CatnipPowder) || !SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy)) return true;
            type = SummonerSc.CatnipPowder;
        }
        else if (g.SkillId == SU_NYANGGRASS)
        {
            if (bl.Sc.Has(SummonerSc.NyangGrass)) return true;
            type = SummonerSc.NyangGrass;
        }
        else return false;
        StatusChange.ScStart1(map, ss, bl, type, 100, g.SkillLv, UnitSkill.Time(map, g.SkillId, g.SkillLv));
        return true;
    }

    /// <summary>SU_CN_METEOR(2) (catnipmeteor.cpp): falling units on random cells; with the catnip item, the cursing kind.</summary>
    public sealed class CatnipMeteor(int skillId) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 + 100 * lv;
            if (src.Level > 99) ratio += src.Status.Int * 5;
            ratio += SpiritHandlerSkills.MeteorBonus(src.Unit); // battle.cpp:6160-6164
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (SkillId == SU_CN_METEOR2) StatusChange.ScStart1(map, src, target, Sc.Curse, 20, lv, UnitSkill.Time2(map, SkillId, lv));
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var id = SkillId;
            if (src is Player sd)
            {
                var item = map.Data!.Skills.Get(SU_CN_METEOR)?.Require.ItemId[0] ?? 0;
                // catnipmeteor.cpp:30-32 (rathena 1c33058, GPL-3.0): pc_search_inventory(sd, itemid[0]). SU_CN_METEOR has no
                // ItemCost in the re skill_db, so itemid[0] is 0 and pc_search_inventory(sd, 0) finds the first empty slot
                // (pc.cpp: "nameid == 0" skips the amount test): Meteor 2 unless all MAX_INVENTORY slots are taken.
                if (item == 0 ? sd.Inventory.Count < Items.InventoryOps.MaxInventory : HasItem(sd, item)) id = SU_CN_METEOR2;
                if (SkillTree.Check(sd, SU_SPIRITOFLAND) > 0)
                    StatusChange.ScStart1(map, src, src, SummonerSc.DoramSvsp, 100, 100, UnitSkill.Time(map, SU_SPIRITOFLAND, 1));
            }
            var sk = map.Data!.Skills.Get(id)!;
            var area = sk.GetSplash(lv);
            var interval = Math.Max(1, sk.UnitInterval);
            for (var i = 1; i <= sk.GetTime(lv) / interval; i++)
            {
                var tx = x - area + map.Random.Next(area * 2 + 1);
                var ty = y - area + map.Random.Next(area * 2 + 1);
                SkillUnits.Place(map, src, id, lv, tx, ty, tick, flag + i * interval);
            }
        }
    }

    /// <summary>The meteors hit when they land, like WZ_METEOR (skill.cpp:12363-12474).</summary>
    public static bool IsFallingUnit(int skillId) => skillId is SU_CN_METEOR or SU_CN_METEOR2;

    /// <summary>skill_unitsetting (skill.cpp:5822-5828): the flag is the delay of this meteor.</summary>
    public static void UnitValues(int skillId, ref long limit, ref int flag)
    {
        if (!IsFallingUnit(skillId)) return;
        limit = flag;
        flag = 0;
    }

    /// <summary>SU_SV_ROOTTWIST (silvervineroottwist.cpp): root the target; it takes a hit every second.</summary>
    public sealed class RootTwist() : SkillImpl(SU_SV_ROOTTWIST)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is Player sd && target is Mob { Data.Class: Data.MobClass.Boss }) { UnitSkill.Fail(sd, SkillId, (SkillFail)11); return; }
            var time = UnitSkill.Time(map, SkillId, lv);
            if (target.Sc.Has(SummonerSc.SvRootTwist)) { StatusChange.ScStart1(map, src, target, SummonerSc.SvRootTwist, 100, lv, time); return; }
            StatusChange.ScStart1(map, src, target, SummonerSc.SvRootTwist, 100, lv, time);
            if (src is Player p && SkillTree.Check(p, SU_SPIRITOFLAND) > 0)
                StatusChange.ScStart1(map, src, src, SummonerSc.DoramMatk, 100, p.Character.BaseLevel, UnitSkill.Time(map, SU_SPIRITOFLAND, 1));
            SkillTimers.Add(map, src, tick + 1000, target.Id, 0, 0, SU_SV_ROOTTWIST_ATK, lv, (int)BattleFlagType.Misc, flag);
        }
    }

    /// <summary>skill_timerskill's SU_SV_ROOTTWIST_ATK (skill.cpp:3898-3907): true when handled.</summary>
    public static bool TimerSkill(MapInstance map, Unit src, Unit target, SkillTimers.Entry skl, long tick)
    {
        if (skl.SkillId != SU_SV_ROOTTWIST_ATK) return false;
        if (!target.Sc.Has(SummonerSc.SvRootTwist)) return true;
        if (Combat.CheckDistance(src, target, 32))
            SkillAttack.Attack(map, (BattleFlagType)skl.Type, src, target, target, skl.SkillId, skl.SkillLv, tick, skl.Flag);
        SkillTimers.Add(map, src, tick + 1000, target.Id, 0, 0, skl.SkillId, skl.SkillLv, skl.Type, skl.Flag);
        return true;
    }

    /// <summary>SU_SCAROFTAROU (scaroftarou.cpp).</summary>
    public sealed class ScarOfTarou() : WeaponSkillImpl(SU_SCAROFTAROU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 100 * lv;
            SpiritOfLife(src, ref ratio);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 10, lv, UnitSkill.Time2(map, SkillId, lv));

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            StatusChange.ScStart1(map, src, target, SummonerSc.BiteScar, 10, lv, UnitSkill.Time(map, SkillId, lv));
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>SU_PICKYPECK(_DOUBLE_ATK) (pickypeck.cpp): double on a target below half HP.</summary>
    public sealed class PickyPeck(int skillId) : WeaponSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 100 + 100 * lv;
            if (Combat.Hp(target.Unit) < Combat.MaxHp(target.Unit) / 2) ratio *= 2;
            SpiritOfLife(src, ref ratio);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (SkillId == SU_PICKYPECK) UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>SU_LUNATICCARROTBEAT(2) (lunaticcarrotbeat.cpp): with the carrot item, the stunning kind.</summary>
    public sealed class CarrotBeat(int skillId) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 100 + 100 * lv;
            SpiritOfLife(src, ref ratio);
            if (src.Level > 99) ratio += src.Status.Str;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (SkillId == SU_LUNATICCARROTBEAT2) StatusChange.ScStart1(map, src, target, Sc.Stun, 20, lv, UnitSkill.Time2(map, SkillId, lv));
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0 && SkillId == SU_LUNATICCARROTBEAT && src is Player sd
                && HasItem(sd, map.Data!.Skills.Get(SkillId)?.Require.ItemId[0] ?? 0))
            {
                SkillImpls.Get(SU_LUNATICCARROTBEAT2)!.CastEndDamageId(map, src, target, lv, tick, flag);
                return;
            }
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>SU_TUNABELLY (tunabelly.cpp): heal a share of the maximum HP.</summary>
    public sealed class TunaBelly() : SkillImpl(SU_TUNABELLY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var heal = 0;
            if (target is Mob m && (WoeBattle.IsEmperiumTarget(m) || m.Data.Class == Data.MobClass.Battlefield)) heal = 0;
            else if (Combat.Hp(target) != Combat.MaxHp(target)) heal = (2 * lv - 1) * 10 * Combat.MaxHp(target) / 100;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillHelpers.Heal(map, target, heal, 0);
        }
    }

    /// <summary>tunaparty.cpp, grooming.cpp, chattering.cpp: the skill's status, shown on the target.</summary>
    public sealed class SelfStatus(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            UnitSkill.NoDamage(map, target, target, SkillId, lv,
                type >= 0 && StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    /// <summary>bunchofshrimp.cpp, hiss.cpp, purring.cpp, meowmeow.cpp, tastyshrimpparty.cpp: the status on the party near.</summary>
    public sealed class PartyStatus(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            if (sd is null || (sd.Character.PartyId ?? 0) == 0 || (flag & 1) != 0)
            {
                var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
                var time = UnitSkill.Time(map, SkillId, lv);
                if (SkillId == SU_BUNCHOFSHRIMP && HasSkill(src, SU_SPIRITOFSEA)) time += UnitSkill.Time2(map, SU_BUNCHOFSHRIMP, lv);
                var ok = type >= 0 && StatusChange.ScStart1(map, src, target, type, 100, lv, time);
                if (SkillId != SU_SHRIMPARTY) UnitSkill.NoDamage(map, target, target, SkillId, lv, ok);
                else if (sd is not null && SkillTree.Check(sd, SU_FRESHSHRIMP) is var fresh and > 0)
                {
                    UnitSkill.NoDamage(map, target, target, SU_FRESHSHRIMP, fresh);
                    StatusChange.ScStart1(map, src, target, SummonerSc.FreshShrimp, 100, fresh, UnitSkill.Time(map, SU_FRESHSHRIMP, fresh));
                }
                return;
            }
            PriestSkills.ForEachPartyMember(map, sd, map.Data!.Skills.Get(SkillId)!.GetSplash(lv),
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }
    }

    /// <summary>SU_POWEROFFLOCK (powerofflock.cpp): fear and freeze the enemies around.</summary>
    public sealed class PowerOfFlock() : SkillImpl(SU_POWEROFFLOCK)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                StatusChange.ScStart1(map, src, target, SummonerSc.Fear, 100, lv, UnitSkill.Time(map, SkillId, lv));
                StatusChange.ScStart1(map, src, target, Sc.Freeze, 100, lv, UnitSkill.Time2(map, SkillId, lv));
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInShootRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f));
        }
    }

    /// <summary>SU_SVG_SPIRIT (spiritofsavage.cpp): everything on the way to the target.</summary>
    public sealed class SpiritOfSavage() : SkillImpl(SU_SVG_SPIRIT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 150 + 150 * lv;
            SpiritOfLife(src, ref ratio);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            SkillAttack.AreaTemp[1] = target.Id;
            var type = SkillAttack.TypeOf(sk);
            SkillAttack.ForEachInDir(map, src.X, src.Y, target.X, target.Y, sk.GetSplash(lv), Math.Max(1, sk.GetMaxCount(lv)), 0, src,
                SkillFlag.BctEnemy, t => SkillAttack.Attack(map, type, src, src, t, SkillId, lv, tick, flag));
        }
    }

    /// <summary>status_change_start values (status.cpp:12608-12688).</summary>
    public static void StartValues(MapInstance map, Unit? src, Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case SummonerSc.CatnipPowder:
                val2 = -50;
                val3 = 25 * val1;
                if (bl is Player && src is not null && HasSkill(bl, SU_SPIRITOFLAND)) val4 = Combat.Side(src).Level / 12;
                break;
            case SummonerSc.BiteScar:
                var dex = src is null ? 0 : Combat.StatusOf(src).Dex;
                val2 = val1 + dex / 25; // MHP% damage
                tickTime = 1000;
                val4 = (int)(tick / tickTime);
                break;
            case SummonerSc.ArclouseDash:
                val2 = 15 + 5 * val1;
                val3 = 25;
                if (bl is Player p && map.Data!.Jobs.Get(p.Character.Class) is { } j && (j.MapId & Data.JobDb.FirstMask) == Data.JobDb.MapIdSummoner)
                    val4 = 10;
                break;
            case SummonerSc.Shrimp: val2 = 10; break;
            case SummonerSc.FreshShrimp:
            {
                var s = src is null ? null : Combat.StatusOf(src);
                val2 += (s?.MatkMin ?? 0) + 178;
                if (s is not null && s.MatkMax > s.MatkMin) val2 += map.Random.Next(s.MatkMax - s.MatkMin);
                if (src is not null && HasSkill(src, SU_POWEROFSEA))
                {
                    val2 += val2 * 10 / 100;
                    if (src is Player ps && SummonerPower(ps, SummonerPowerType.Sea) >= 20) val2 += val2 * 20 / 100;
                }
                if (src is not null && HasSkill(src, SU_SPIRITOFSEA)) val2 *= 2;
                tickTime = 10000 - (val1 - 1) * 1000;
                val4 = (int)(tick / tickTime);
                break;
            }
            case SummonerSc.TunaParty:
                val2 = (src is null ? 0 : Combat.MaxHp(src)) * (val1 * 10) / 100;
                if (src is not null && HasSkill(src, SU_SPIRITOFSEA)) val2 *= 2;
                break;
            case SummonerSc.Hiss:
                val2 = 50;
                StatusChange.ScStart1(map, src, bl, SummonerSc.DoramWalkSpeed, 100, 50, UnitSkill.Time2(map, SU_HISS, val1));
                break;
            case SummonerSc.Grooming: val2 = 100; break;
            case SummonerSc.Chattering:
                val2 = 100;
                StatusChange.ScStart1(map, src, bl, SummonerSc.DoramWalkSpeed, 100, 50, UnitSkill.Time2(map, SU_CHATTERING, val1));
                break;
        }
    }

    // ---- the passive SU_POWEROF* / SU_SPRITEMABLE / SU_SOULATTACK bonuses of status_calc_pc ----

    /// <summary>status_get_hpbonus STATUS_BONUS_FIX (status.cpp:3152-3158): SU_SPRITEMABLE + 1000, SU_POWEROFSEA + 1000
    /// (+ 3000 more with 20 Sea levels).</summary>
    public static int MaxHpFix(Player sd)
    {
        var hp = SkillTree.Check(sd, SU_SPRITEMABLE) > 0 ? 1000 : 0;
        if (SkillTree.Check(sd, SU_POWEROFSEA) > 0) hp += 1000 + (SummonerPower(sd, SummonerPowerType.Sea) >= 20 ? 3000 : 0);
        return hp;
    }

    /// <summary>status_get_spbonus STATUS_BONUS_FIX (status.cpp:3316-3322): SU_SPRITEMABLE + 100, SU_POWEROFSEA + 100
    /// (+ 300 more with 20 Sea levels).</summary>
    public static int MaxSpFix(Player sd)
    {
        var sp = SkillTree.Check(sd, SU_SPRITEMABLE) > 0 ? 100 : 0;
        if (SkillTree.Check(sd, SU_POWEROFSEA) > 0) sp += 100 + (SummonerPower(sd, SummonerPowerType.Sea) >= 20 ? 300 : 0);
        return sp;
    }

    /// <summary>status_calc_pc_ base stats (status.cpp:4287-4288): SU_POWEROFLAND + 20 INT.</summary>
    public static void BaseStats(Player sd, StatusData s)
    {
        if (SkillTree.Check(sd, SU_POWEROFLAND) > 0) s.Int += 20;
    }

    /// <summary>SU_SOULATTACK's skill_get_range2 (db/re/skill_db.yml SU_SOULATTACK Range 14, one level).</summary>
    public const int SoulAttackRange = 14;

    /// <summary>status_calc_pc_ CRIT / HIT / range / FLEE (status.cpp:4440-4441, 4504-4505, 4511-4512, 4521-4522):
    /// SU_POWEROFLIFE + 200 CRIT (after the CRIT rate), + 20 HIT, + 20 FLEE; SU_SOULATTACK the attack range.</summary>
    public static void CalcPlayer(Player sd, StatusData s)
    {
        if (SkillTree.Check(sd, SU_POWEROFLIFE) > 0)
        {
            s.Cri = (short)Math.Min(s.Cri + 200, short.MaxValue);
            s.Hit += 20;
            s.Flee += 20;
        }
        if (SkillTree.Check(sd, SU_SOULATTACK) > 0) s.Rhw.Range += SoulAttackRange;
    }

    /// <summary>status_calc_pc_ pc_bonus SP_ATK_RATE / SP_MATK_RATE (status.cpp:4933-4938, 4943-4944): SU_POWEROFLAND
    /// with 20 Land levels + 20 MATK, SC_SHRIMP val2 ATK and MATK, SC_CATNIPPOWDER val2 MATK.</summary>
    public static void PcBonus(Player sd, BonusState b)
    {
        if (SkillTree.Check(sd, SU_POWEROFLAND) > 0 && SummonerPower(sd, SummonerPowerType.Land) >= 20) b.MatkRate += 20;
        if (sd.Sc.Get(SummonerSc.Shrimp) is { } shrimp) { b.AtkRate += shrimp.Val2; b.MatkRate += shrimp.Val2; }
        if (sd.Sc.Get(SummonerSc.CatnipPowder) is { } catnip) b.MatkRate += catnip.Val2;
    }

    /// <summary>battle_attack_sc_bonus (battle.cpp:4680-4686): SU_POWEROFLIFE with 20 Life levels + 20% on long-range
    /// weapon hits (bfLong / bfMagic: the BF_LONG and BF_MAGIC flags).</summary>
    public static int LifeAtkRate(Player? sd, int flag, int bfLong, int bfMagic) =>
        sd is not null && (flag & (bfLong | bfMagic)) == bfLong && SkillTree.Check(sd, SU_POWEROFLIFE) > 0
            && SummonerPower(sd, SummonerPowerType.Life) >= 20 ? 20 : 0;

    /// <summary>skill_calc_heal, RENEWAL (skill.cpp:610-621): SU_POWEROFSEA + 10% heal, + 20% more with 20 Sea levels.</summary>
    public static int HealBonus(Unit src)
    {
        if (src is not Player sd || SkillTree.Check(sd, SU_POWEROFSEA) == 0) return 0;
        return 10 + (SummonerPower(sd, SummonerPowerType.Sea) >= 20 ? 20 : 0);
    }

    /// <summary>battle_calc_base_damage (battle.cpp:2465-2468): with SU_SOULATTACK a ranged weapon's base stat is STR.</summary>
    public static bool StrForRanged(Player? sd) => sd is not null && SkillTree.Check(sd, SU_SOULATTACK) > 0;

    /// <summary>pc_get_skillcooldown (pc.cpp:7309-7310): SU_SPIRITOFSEA takes the duration off Tuna Belly's cooldown.</summary>
    public static int CooldownCut(MapInstance? map, Player sd, int skillId, int lv) =>
        skillId == SU_TUNABELLY && map is not null && SkillTree.Check(sd, SU_SPIRITOFSEA) > 0 ? UnitSkill.Time(map, SU_TUNABELLY, lv) : 0;

    /// <summary>The end of status_calc_pc_ (status.cpp:4985-4989): a learned SU_SPRITEMABLE / SU_SOULATTACK keeps its
    /// status forever; pc_resetskill / pc_jobchange (pc.cpp:9471-9474, 11046-11049) end it once the skill is gone.</summary>
    /// Returns whether a status started or ended (the status was calculated again then).
    public static bool PassiveStatuses(MapInstance map, Player sd)
    {
        if (sd.Sc.Get(SummonerSc.SpriteMable) is null && sd.Sc.Get(SummonerSc.SoulAttack) is null
            && SkillTree.Check(sd, SU_SPRITEMABLE) == 0 && SkillTree.Check(sd, SU_SOULATTACK) == 0) return false;
        return Keep(SU_SPRITEMABLE, SummonerSc.SpriteMable) | Keep(SU_SOULATTACK, SummonerSc.SoulAttack);

        bool Keep(int skillId, int type)
        {
            var learned = SkillTree.Check(sd, skillId) > 0;
            var has = sd.Sc.Has(type);
            if (learned && !has) return StatusChange.ScStart1(map, sd, sd, type, 100, 1, StatusChange.Infinite);
            if (!learned && has) return StatusChange.End(map, sd, type);
            return false;
        }
    }

    /// <summary>battle_calc_weapon_attack (battle.cpp:5316-5317): SC_SOULATTACK makes normal attacks long range. rathena
    /// checks sc != nullptr: a side built from a bare status (BattleUnit without a unit, as the formula tests and
    /// battle_calc_attack callers without a block_list do) has no status changes.</summary>
    public static bool LongNormalAttack(Unit? u) => u?.Sc.Has(SummonerSc.SoulAttack) == true;

    public enum SummonerPowerType { Sea, Land, Life }

    /// <summary>pc_checkskill_summoner (pc.cpp:7382-7404): the levels learned in one tree.</summary>
    public static int SummonerPower(Player sd, SummonerPowerType type)
    {
        int[] ids = type switch
        {
            SummonerPowerType.Sea => [SU_TUNABELLY, SU_TUNAPARTY, SU_BUNCHOFSHRIMP, SU_FRESHSHRIMP, SU_GROOMING, SU_PURRING, SU_SHRIMPARTY],
            SummonerPowerType.Land => [SU_SV_STEMSPEAR, SU_CN_POWDERING, SU_CN_METEOR, SU_SV_ROOTTWIST, SU_CHATTERING, SU_MEOWMEOW, SU_NYANGGRASS],
            _ => [SU_SCAROFTAROU, SU_PICKYPECK, SU_ARCLOUSEDASH, SU_LUNATICCARROTBEAT, SU_HISS, SU_POWEROFFLOCK, SU_SVG_SPIRIT],
        };
        return ids.Sum(id => SkillTree.Check(sd, id));
    }

    /// <summary>status_change_timer (status.cpp:15055-15066).</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case SummonerSc.BiteScar:
                if (--e.Val4 < 0) return 0;
                Combat.StatusDamage(map, bl, bl, Math.Max(1, (long)Combat.MaxHp(bl) * e.Val2 / 100), 0);
                return 1000;
            case SummonerSc.FreshShrimp:
                if (--e.Val4 < 0) return 0;
                SkillHelpers.Heal(map, bl, e.Val2, 0);
                return 10000 - (e.Val1 - 1) * 1000;
        }
        return null;
    }

    /// <summary>battle_status_block_damage's SC_TUNAPARTY (battle.cpp:1391-1399): the shield takes the damage first.</summary>
    public static void TunaShield(MapInstance map, Unit target, ref long damage)
    {
        if (damage <= 0 || target.Sc.Get(SummonerSc.TunaParty) is not { } t) return;
        t.Val2 -= (int)Math.Clamp(damage, int.MinValue, int.MaxValue);
        damage = t.Val2 >= 0 ? 0 : -t.Val2;
        if (t.Val2 <= 0) StatusChange.End(map, target, SummonerSc.TunaParty);
    }
}
