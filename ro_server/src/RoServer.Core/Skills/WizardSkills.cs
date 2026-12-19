// Wizard skills. Ported from rathena src/map/skills/mage/firepillar.cpp, sightrasher.cpp, meteorstorm.cpp,
// jupitelthunder.cpp, lordofvermilion.cpp, waterball.cpp, icewall.cpp, frostnova.cpp, stormgust.cpp, earthspike.cpp,
// heavensdrive.cpp, quagmire.cpp, sense.cpp and sightblaster.cpp (commit 1c33058), GPL-3.0.
// Coverage (14 of 14 WZ_ skills):
//   WZ_FIREPILLAR, WZ_SIGHTRASHER, WZ_METEOR, WZ_JUPITEL, WZ_VERMILION, WZ_WATERBALL, WZ_ICEWALL, WZ_FROSTNOVA,
//   WZ_STORMGUST, WZ_EARTHSPIKE, WZ_HEAVENDRIVE, WZ_QUAGMIRE, WZ_ESTIMATION, WZ_SIGHTBLASTER.
// The ground units (Fire Pillar, Meteor Storm, Storm Gust, Lord of Vermilion, Heaven's Drive, Quagmire, Ice Wall,
// Water Ball cells) live in SkillUnits.cs; Jupitel Thunder and Water Ball run through SkillTimers.cs; SC_QUAGMIRE and
// SC_SIGHTBLASTER in Status/.
// SC_EARTH_CARE_OPTION in Earth Spike (earthspike.cpp:22-23), Heaven's Drive ending SC_SV_ROOTTWIST (heavensdrive.cpp:26-28),
// the noicewall map flag of Ice Wall (skill_isNotOk, skill.cpp:943-948, in UnitSkill.IsNotOk).
// The Wizard spirit's bounced spells are in Battle/MagicReflect.cs, skill units as targets in Skills/SkillUnitBlocks.cs.
// Left out: the pre-renewal Storm Gust counter.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

public static class WizardSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new FirePillar());
        add(new SightRasher());
        add(new MeteorStorm());
        add(new JupitelThunder());
        add(new LordOfVermilion());
        add(new WaterBall());
        add(new IceWall());
        add(new FrostNova());
        add(new StormGust());
        add(new EarthSpike());
        add(new HeavensDrive());
        add(new MageSkills.GroundUnit(SkillIds.WZ_QUAGMIRE));
        add(new Sense());
        add(new SightBlaster());
    }

    public sealed class FirePillar() : SkillImpl(SkillIds.WZ_FIREPILLAR)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += -60 + 20 * lv; // 20% MATK each hit

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            Combat.SetWalkDelay(map, target, tick, UnitSkill.Time2(map, SkillId, lv), 1);

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Type == BlType.Pc && d.Div > 0) d.Div *= -1; // for players, damage is divided by number of hits
        }
    }

    public sealed class SightRasher() : SkillImpl(SkillIds.WZ_SIGHTRASHER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            StatusChange.End(map, src, Sc.Sight); // passive side of the attack
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var splash = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            SkillAttack.ForEachInShootRange(map, src, splash, src, flag | SkillFlag.BctEnemy | SkillFlag.Animation | 1,
                t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, flag | SkillFlag.BctEnemy | SkillFlag.Animation | 1));
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 20 * lv;
    }

    public sealed class MeteorStorm() : SkillImpl(SkillIds.WZ_METEOR)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            var area = sk.GetSplash(lv);
            var interval = sk.UnitInterval;
            if (interval <= 0) return;
            for (var i = 1; i <= sk.GetTime(lv) / interval; i++)
            {
                // creates a random cell in the splash area
                var tx = x - area + map.Random.Next(area * 2 + 1);
                var ty = y - area + map.Random.Next(area * 2 + 1);
                SkillUnits.Place(map, src, SkillId, lv, tx, ty, tick, flag + i * interval);
            }
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 25; // RENEWAL

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 3 * lv, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class JupitelThunder() : SkillImpl(SkillIds.WZ_JUPITEL)
    {
        // Jupitel Thunder is delayed by 150 ms, you can cast another spell before the knockback
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillTimers.Add(map, src, tick + SkillTimers.Interval, target.Id, 0, 0, SkillId, lv, 1, flag);
    }

    public sealed class LordOfVermilion() : SkillImpl(SkillIds.WZ_VERMILION)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += src.Type == BlType.Pc ? 300 + lv * 100 : 20 * lv - 20; // RENEWAL; monsters use the old formula

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Blind, 10 + 5 * lv, lv, UnitSkill.Time2(map, SkillId, lv)); // RENEWAL
    }

    public sealed class WaterBall() : SkillImpl(SkillIds.WZ_WATERBALL)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // deploy waterball cells, these are used and turned into waterballs via the timerskill
            SkillUnits.Place(map, src, SkillId, lv, src.X, src.Y, tick);
            SkillTimers.Add(map, src, tick, target.Id, src.X, src.Y, SkillId, lv, 0, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 30 * lv;
    }

    public sealed class IceWall() : SkillImpl(SkillIds.WZ_ICEWALL)
    {

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (SkillUnits.Place(map, src, SkillId, lv, x, y, tick) is not null)
                UnitSkill.PosEffect(map, src, SkillId, lv, x, y, tick);
        }
    }

    public sealed class FrostNova() : SkillImpl(SkillIds.WZ_FROSTNOVA)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillAttack.AreaTemp[1] = 0;
            var splash = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            // map_foreachinshootrange(skill_attack_area, ..., BF_MAGIC, src, src, skill, lv, tick, flag, BCT_ENEMY)
            SkillAttack.ForEachInShootRange(map, src, splash, src, SkillFlag.BctEnemy,
                t => SkillAttack.Attack(map, BattleFlagType.Magic, src, src, t, SkillId, lv, tick, flag));
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 10 * lv; // RENEWAL: identical to MG_FROSTDIVER

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Freeze, src is Player ? lv * 5 + 33 : lv * 3 + 35, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class StormGust() : SkillImpl(SkillIds.WZ_STORMGUST)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio -= 30; // RENEWAL: offset only once
            ratio += 50 * lv;
        }

        // RENEWAL: the Storm Gust counter was dropped
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Freeze, 65 - 5 * lv, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class EarthSpike() : SkillImpl(SkillIds.WZ_EARTHSPIKE)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 100; // RENEWAL
            if (src.Unit?.Sc.Has(ElementalMasterSpiritSc.EarthCareOption) == true) ratio += ratio * 800 / 100; // earthspike.cpp:22-23
        }
    }

    public sealed class HeavensDrive() : SkillImpl(SkillIds.WZ_HEAVENDRIVE)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 25; // RENEWAL

        // heavensdrive.cpp:26-28
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.End(map, target, SummonerSc.SvRootTwist);
    }

    public sealed class Sense() : SkillImpl(SkillIds.WZ_ESTIMATION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (target is Player) // fail on players
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            if (target is Mob md) Estimation(map, sd, md);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }

        /// <summary>clif_skill_estimation: ZC_MONSTER_INFO to the caster, or the party on the map.</summary>
        // Ported from rathena src/map/clif.cpp:6327-6351 (commit 1c33058), GPL-3.0
        public static void Estimation(MapInstance map, Player sd, Mob md)
        {
            var data = map.Data!;
            var est = data.Battle.Get("estimation_type", 3);
            var s = md.Status;
            int Attr(int ele) => Math.Max(data.AttrFix.Get(s.EleLv, ele, s.DefEle), 0); // negatives show as 255-fix
            var packet = new ZcMonsterInfo
            {
                Job = (ushort)md.Data.Id, Level = (ushort)md.Level, Size = (ushort)s.Size, Hp = (uint)Math.Max(0, md.Hp),
                Def = (short)(((est & 1) != 0 ? s.Def : 0) + ((est & 2) != 0 ? s.Def2 : 0)),
                Race = (ushort)s.Race,
                Mdef = (short)(((est & 1) != 0 ? s.Mdef : 0) + ((est & 2) != 0 ? s.Mdef2 : 0)),
                Element = (ushort)s.DefEle,
                Water = (byte)Attr(1), Earth = (byte)Attr(2), Fire = (byte)Attr(3), Wind = (byte)Attr(4), Poison = (byte)Attr(5),
                Holy = (byte)Attr(6), Shadow = (byte)Attr(7), Ghost = (byte)Attr(8), Undead = (byte)Attr(9),
            };
            var party = sd.Character.PartyId ?? 0;
            if (party > 0) // PARTY_SAMEMAP
                foreach (var m in map.Units.OfType<Player>().Where(m => m.Character.PartyId == party).ToList()) m.Send(packet);
            else sd.Send(packet);
        }
    }

    public sealed class SightBlaster() : SkillImpl(SkillIds.WZ_SIGHTBLASTER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? Sc.SightBlaster;
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, type, 100, lv, SkillId, UnitSkill.Time(map, SkillId, lv)));
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 500; // RENEWAL
    }
}
