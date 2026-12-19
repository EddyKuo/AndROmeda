// The skills the Meister's ABR and the Biolo's bionic summons use themselves. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/other/battlebuster.cpp, dualcannonfire.cpp, infinitybuster.cpp (WeaponSkillImpl, ratio 8000 / 8000 /
//   50000; rathena marks them "TODO: Need official formula"), netrepair.cpp (10 % max HP to every ally around, shown as
//   AL_HEAL), netsupport.cpp (3 % max SP, shown as MG_SRECOVERY); the monsters cast them through db/re/mob_skill_db.txt
//   (20834-20837). src/map/skills/merchant/skill_factory_merchant.cpp:192-197: BO_WOODEN_ATTACK and BO_WOODEN_THROWROCK are
//   StatusSkillImpl, but their skill_db rows have no Status, so they do nothing (no monster in mob_skill_db uses them).
using RoServer.Core.Battle;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class SummonedMobSkills
{
    public const int BO_WOODEN_THROWROCK = 5384, BO_WOODEN_ATTACK = 5385;
    public const int ABR_BATTLE_BUSTER = 8601, ABR_DUAL_CANNON_FIRE = 8602, ABR_NET_REPAIR = 8603, ABR_NET_SUPPORT = 8604,
        ABR_INFINITY_BUSTER = 8605;

    public static void Register(Action<SkillImpl> add)
    {
        add(new Buster(ABR_BATTLE_BUSTER, 8000));
        add(new Buster(ABR_DUAL_CANNON_FIRE, 8000));
        add(new Buster(ABR_INFINITY_BUSTER, 50000));
        add(new NetHeal(ABR_NET_REPAIR, hpPercent: 10, spPercent: 0, shownAs: SkillIds.AL_HEAL));
        add(new NetHeal(ABR_NET_SUPPORT, hpPercent: 0, spPercent: 3, shownAs: SkillIds.MG_SRECOVERY));
        add(new StatusSkillImpl(BO_WOODEN_ATTACK));
        add(new StatusSkillImpl(BO_WOODEN_THROWROCK));
    }

    /// <summary>battlebuster.cpp, dualcannonfire.cpp, infinitybuster.cpp: a weapon hit at a fixed ratio.</summary>
    public sealed class Buster(int id, int ratio) : WeaponSkillImpl(id)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int baseRatio, int mflag) =>
            baseRatio += -100 + ratio;
    }

    /// <summary>netrepair.cpp / netsupport.cpp: heal every ally in the splash a share of its max HP or SP.</summary>
    public sealed class NetHeal(int id, int hpPercent, int spPercent, int shownAs) : SkillImpl(id)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                var st = Combat.StatusOf(target);
                var hp = (int)((long)st.MaxHp * hpPercent / 100);
                var sp = (int)((long)st.MaxSp * spPercent / 100);
                UnitSkill.NoDamage(map, null, target, shownAs, hpPercent > 0 ? hp : sp);
                SkillHelpers.Heal(map, target, hp, sp);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctParty | SkillFlag.BctGuild | SkillFlag.Splash | 1; // BCT_ALLY | SD_SPLASH | 1
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f));
        }
    }
}
