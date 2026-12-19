// Magic reflection in skill_attack: Maya's bMagicDamageReturn, NPC_MAGICMIRROR and SL_KAITE, blocked by
// SC_DEADLY_DEFEASANCE; and SC_KAITE's Renewal melee weakness. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skill.cpp:2273-2324 skill_magic_reflect (type 0 = splash / ground unit, 1 = targeted; 1 Maya, 2 Kaite,
//     3 Magic Mirror), 2780-2860 (skill_attack swaps caster and target, flag |= 2 | 4: no Double Cast, no knockback;
//     MAGIC_REFLECTION_TYPE 1 in src/config/classes/general.hpp:18: the damage takes the caster's element against
//     the caster, then reduce_damage_return, SC_REFLECTDAMAGE and SC_REF_T_POTION cut it, at least div),
//     3195-3230 (a reflected hit on a devoted caster hits the caster, devotion_rdamage default 0);
//   src/map/status.cpp:11511-11512 (SC_KAITE val2 = 1 + lv / 5 bounces), 11757-11763 (SC_MAGICMIRROR val2 = 20 * lv,
//     levels 6-10 as 1-5);
//   src/map/battle.cpp:1733-1736 (Renewal: SC_KAITE takes 4x from BF_SHORT non-magic hits).
// SC_KYOMU turns off Maya and Magic Mirror but not Kaite (skill.cpp:2288-2296); SC_ENERGYCOAT cuts the bounced damage
// (Skills/ClassicGapSkills.EnergyCoat); the Spirit of Wizard (SC_SPIRIT with SL_WIZARD) on the caster eats a Fragment of
// Crystal and turns a Kaite bounce into a miss, noting the skill and the reflector in val3 / val4 (skill.cpp:2798-2810,
// SpiritBlocksKaite). Not ported: what reads val3 later (the bounced-spell recast of skill.cpp:1778, 3793, 5169).
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Battle;

public static class MagicReflect
{
    public const int ScKaite = 223, ScMagicMirror = 254, ScRefTPotion = 738; // status.hpp sc_type
    public const int NPC_EARTHQUAKE = 653;
    private const int EfAttackEnergy2 = 438;

    /// <summary>skill_magic_reflect: 0 = not reflected, 1 Maya (item bonus), 2 Kaite, 3 Magic Mirror.</summary>
    public static int Check(MapInstance map, Unit src, Unit bl, bool targeted)
    {
        var sc = bl.Sc;
        if (sc.Has(ArchMageSc.DeadlyDefeasance)) return 0; // Deadly Projection null's all magic reflection
        if (!sc.Has(KagerouOboroSc.Kyomu)) // Kyomu doesn't reflect
        {
            // item-based reflection and Magic Mirror bypass the boss check
            if (bl is Player sd && targeted && sd.Status.Bonus.MagicDamageReturn is var mdr and > 0 && map.Random.Next(100) < mdr) return 1;
            if (sc.Get(ScMagicMirror) is { } mm && map.Random.Next(100) < MagicMirrorRate(mm)) return 3;
        }
        if (src is Mob { Data.Class: Data.MobClass.Boss }) return 0; // status_get_class_(src) == CLASS_BOSS
        // Kaite: a player, or a monster up to level 80; Renewal reflects no splash
        if (sc.Get(ScKaite) is { } kaite && (src is Player || Combat.Side(src).Level <= 80) && targeted)
        {
            Units.Disguise.SpecialEffect(map, bl, (int)EfAttackEnergy2);
            if (--kaite.Val2 <= 0) StatusChange.End(map, bl, ScKaite);
            return 2;
        }
        return 0;
    }

    private static int MagicMirrorRate(StatusChangeEntry e) => e.Val2;

    private const int ItemIdFragmentOfCrystal = 7321; // itemdb.hpp ITEMID_FRAGMENT_OF_CRYSTAL

    /// <summary>skill.cpp:2798-2810: a Kaite bounce (type 2) onto a caster with the Spirit of Wizard. A player caster uses up
    /// one Fragment of Crystal (none: the bounce goes through); a non-player needs none. True = the bounce misses.</summary>
    public static bool SpiritBlocksKaite(MapInstance map, Unit caster, Unit dsrc, int skillId, int type)
    {
        if (type != 2 || caster.Sc.Get(TaekwonSc.Spirit) is not { Val2: SoulLinkerSkills.SL_WIZARD } spirit) return false;
        if (caster is Player tsd)
        {
            if (tsd.Inventory.FirstOrDefault(i => i.NameId == ItemIdFragmentOfCrystal && i.Amount > 0) is not { } it) return false;
            if (map.Data is { } data) Items.InventoryOps.Delete(tsd, data, it.Index, 1, reason: 1); // pc_delitem(.., 1, 0, 1, LOG_TYPE_CONSUME)
        }
        spirit.Val3 = skillId;
        spirit.Val4 = dsrc.Id;
        return true;
    }

    /// <summary>status_change_start values: SC_KAITE bounces (status.cpp:11511-11512), SC_MAGICMIRROR rate
    /// (11757-11763, levels 6-10 as 1-5), SC_KAIZEL % HP (11801-11803).</summary>
    public static void StartValues(int type, ref int val1, ref int val2)
    {
        switch (type)
        {
            case ScKaite: val2 = 1 + val1 / 5; break;
            case ScMagicMirror:
                val1 = 1 + (val1 - 1) % 5;
                val2 = 20 * val1;
                break;
            case DeathRevive.ScKaizel: val2 = 10 * val1; break;
            case DeathRevive.ScRebirth: val2 = 20 * val1; break; // % of life to be revived with (status.cpp:11818-11820)
        }
    }

    /// <summary>skill.cpp:2813-2859 with MAGIC_REFLECTION_TYPE 1 (Renewal): the damage again against the caster
    /// (caster is now bl, the one hit; reflector is the new src).</summary>
    public static SkillDamage Damage(MapInstance map, Unit reflector, Unit caster, SkillDamage dmg, int skillId, int lv, int type)
    {
        if (dmg.Level == DamageLevel.Miss) return dmg;
        var data = map.Data!;
        var rnd = new MapBattleRandom(map.Random);
        var ele = data.Skills.Get(skillId)?.GetElement(lv) ?? 0;
        if (ele == -1) ele = Combat.Side(caster).Status.Rhw.Ele; // ELE_WEAPON: sstatus is still the caster's
        else if (ele == -2) ele = Combat.Side(reflector).Status.Rhw.Ele; // ELE_ENDOWED: status_get_attack_sc_element(src)
        else if (ele == -3) ele = map.Random.Next(Data.AttrFixDb.EleAll); // ELE_RANDOM
        var flag = type == 3 ? 0x01 | 0x200 | 0x10 /* BF_WEAPON|BF_NORMAL|BF_SHORT */ : dmg.Flag;
        var side = Combat.Side(caster);
        var damage = WeaponAttack.AttrFix(data, rnd, dmg.Damage1, ele, side.DefElement, side.ElementLevel, 0, caster.Sc, caster.Sc, caster);
        damage = Skills.ClassicGapSkills.EnergyCoat(caster, damage, 0x02, skillId); // SC_ENERGYCOAT on the bounced magic (skill.cpp:2834-2842)
        long reduce = caster is Player tsd ? tsd.Status.Bonus.ReduceDamageReturn : 0;
        if (caster.Sc.Get(RoyalGuardSc.ReflectDamage) is { } rd) reduce += rd.Val2;
        if (caster.Sc.Has(ScRefTPotion)) reduce += 100;
        if (damage > 0)
        {
            damage -= damage * Math.Min(100, reduce) / 100;
            damage = Math.Max(damage, dmg.Div);
        }
        return dmg with { Damage1 = damage, Flag = flag };
    }

    /// <summary>battle_calc_damage, Renewal (battle.cpp:1733-1736): SC_KAITE takes 4x from melee non-magic hits.</summary>
    public static long KaiteMelee(Unit? target, long damage, int flag) =>
        target is not null && (flag & (BfShort | BfMagic)) == BfShort && target.Sc.Has(ScKaite) ? damage * 4 : damage;
}
