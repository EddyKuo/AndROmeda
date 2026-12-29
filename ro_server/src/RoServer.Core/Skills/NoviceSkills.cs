// Novice skills. Ported from rathena src/map/skills/novice/firstaid.cpp and skill_factory_novice.cpp
// (NV_TRICKDEAD as StatusSkillImpl(skill_id, true)) (commit 1c33058), GPL-3.0.
// NV_BASIC is a passive whose levels gate sitting, trading and so on (already checked by those features).
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class NoviceSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new FirstAid());
        add(new StatusSkillImpl(SkillIds.NV_TRICKDEAD, endIfRunning: true));
    }

    /// <summary>NV_FIRSTAID: heal 5 HP.</summary>
    public sealed class FirstAid() : SkillImpl(SkillIds.NV_FIRSTAID)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, 5);
            SkillHelpers.Heal(map, target, 5, 0);
        }
    }
}

/// <summary>Small shared pieces the skill classes use.</summary>
public static class SkillHelpers
{
    /// <summary>status_heal(bl, hp, sp, flag) for players and monsters; without flag 1 SC_BERSERK blocks the HP.</summary>
    public static int Heal(MapInstance map, Unit bl, int hp, int sp, int flag = 0)
    {
        switch (bl)
        {
            case Player p:
                return PlayerCommands.Heal(map, p, hp, sp, flag);
            case Mob m:
                if (!m.IsDead && hp < 0) // status_heal: a negative heal is damage with no source (status.cpp:1819-1824)
                {
                    Battle.Combat.StatusDamage(map, null, m, -(long)Math.Max(hp, int.MinValue + 1), 1);
                    return 0;
                }
                if (m.IsDead || hp <= 0 || ((flag & 1) == 0 && m.Sc.Has(LordKnightSc.Berserk))) return 0; // SC_BERSERK blocks it (status.cpp:1827-1832)
                hp = Math.Min(hp, m.MaxHp - m.Hp);
                m.Hp += hp;
                if (hp > 0) MobSummons.SummonHpBar(map, m); // mob_heal: clif_summon_hp_bar (mob.cpp:3878-3881)
                return hp;
            case Homunculus hd: // status_heal for BL_HOM: hom_heal tells the master (status.cpp:1890-1895)
            {
                if (hd.IsDead) return 0;
                if ((flag & 1) == 0 && hd.Sc.Has(LordKnightSc.Berserk)) hp = 0;
                var dhp = Math.Clamp(hp, 0, Math.Max(0, hd.MaxHp - hd.Hp));
                var dsp = Math.Clamp(sp, 0, Math.Max(0, hd.MaxSp - hd.Sp));
                hd.Hp += dhp;
                hd.Sp += dsp;
                if (dhp > 0 || dsp > 0) HomunculusPort.Heal(hd, dhp > 0, dsp > 0);
                return dhp;
            }
            case Mercenary mer: // status_heal for BL_MER: mercenary_heal tells the master (status.cpp:1879-1881)
            {
                if (mer.IsDead) return 0;
                if ((flag & 1) == 0 && mer.Sc.Has(LordKnightSc.Berserk)) hp = 0;
                var dhp = Math.Clamp(hp, 0, Math.Max(0, mer.MaxHp - mer.Hp));
                var dsp = Math.Clamp(sp, 0, Math.Max(0, mer.MaxSp - mer.Sp));
                mer.Hp += dhp;
                mer.Sp += dsp;
                if (dhp > 0 || dsp > 0) MercenaryPort.Heal(mer, dhp > 0, dsp > 0, map.Now);
                return dhp;
            }
            case Elemental ed: // the spirits' HP (Units/ElementalPort.cs)
            {
                if (ed.IsDead) return 0;
                var before = ed.Hp;
                ElementalPort.HealBy(ed, hp, sp);
                return ed.Hp - before;
            }
            default:
                return 0;
        }
    }

    public static int Level(Unit u) => Battle.Combat.Side(u).Level;
}
