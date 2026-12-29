// Thief skills. Ported from rathena src/map/skills/thief/hiding.cpp, envenom.cpp, detoxify.cpp and steal.cpp
// (commit 1c33058), GPL-3.0. TF_DOUBLE (battle_calc_multi_attack) and TF_MISS (StatusCalcPort) are passives.
// TF_STEAL is pc_steal_item (src/map/pc.cpp:6814-6916). Left out there: slaves (master_id; summoned slaves are not
// ported), RC2_TREASURE (RaceGroups are not read), MF_NOMOBLOOT, skill_steal_random_options (random options),
// show_steal_in_same_party, the item log and the rare steal announce (rare_drop_announce is 0 by default).
// Left out: TF_DOUBLE's double attack chance on normal attacks.
using System.Runtime.CompilerServices;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Protocol;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class ThiefSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new Hiding());
        add(new Envenom());
        add(new Detoxify());
        add(new Steal());
    }

    public sealed class Steal() : SkillImpl(SkillIds.TF_STEAL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (StealItem(map, sd, bl, lv)) UnitSkill.NoDamage(map, src, bl, SkillId, lv);
            else UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>md->state.steal_flag: tries so far, byte.MaxValue = already stolen from.</summary>
    private static readonly ConditionalWeakTable<Mob, StrongBox<int>> StealFlags = new();

    public static int StealFlag(Mob md) => StealFlags.GetOrCreateValue(md).Value;

    /// <summary>pc_steal_item (RENEWAL): one roll for the chance, then the first drop whose rate rolls.</summary>
    public static bool StealItem(MapInstance map, Player sd, Unit bl, int lv)
    {
        const int Stolen = byte.MaxValue;
        if (bl is not Mob md) return false;
        var data = map.Data!;
        var flag = StealFlags.GetOrCreateValue(md);
        if (flag.Value == Stolen || (md.Sc.Opt1 != 0 && md.Sc.Opt1 != 7 /* OPT1_BURNING */)) return false; // already stolen from / status
        var tries = data.Battle.Get("skill_steal_max_tries", 0);
        // pc.cpp:6832-6836: nothing from a summoned monster, a treasure chest and on a "nomobloot" map
        if (md.MasterId != 0 || (md.Mode & MobMode.StatusImmune) != 0 || md.Data.Race2.Contains(MobRewards.Rc2Treasure)
            || map.World?.MapFlags.On(map.Name, World.MapFlags.NoMobLoot) == true || (tries != 0 && flag.Value++ >= tries))
        {
            flag.Value = Stolen; // can't steal from
            return false;
        }
        // base skill success chance (percentual)
        var rate = (double)((Combat.StatusOf(sd).Dex - Combat.StatusOf(md).Dex) / 2 + lv * 6 + 4);
        rate += sd.Status.Bonus.AddStealRate;
        if (rate < 1 || map.Random.Next(100) >= rate) return false;
        MobDrop? drop = null;
        foreach (var entry in md.Data.Drops)
        {
            if (entry.StealProtected || data.Items.Get(entry.ItemId) is null) continue;
            if (map.Random.Next(10000) < entry.Rate) { drop = entry; break; }
        }
        if (drop is null) return false;
        var d = data.Items.Get(drop.ItemId)!;
        var item = new InventoryItem { NameId = d.Id, Amount = 1, Identify = MobRewards.IsIdentified(d) };
        var added = InventoryOps.Add(sd, data, item, 1);
        flag.Value = Stolen; // you can't steal from this mob any more
        if (added != AddItemResult.Success)
        {
            // clif_additem(sd, 0, 0, flag): failed to steal due to overweight
            sd.Send(new ZcItemPickupAck
            {
                Index = 0, Count = 0, Result = (byte)added,
                Slot = new Equipslotinfo(), OptionData = Enumerable.Range(0, 5).Select(_ => new ItemOptions()).ToArray(),
            });
            return false;
        }
        return true;
    }

    public sealed class Hiding() : SkillImpl(SkillIds.TF_HIDING)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            if (bl.Sc.Has(Sc.Hiding))
            {
                UnitSkill.NoDamage(map, src, bl, SkillId, -1, StatusChange.End(map, bl, Sc.Hiding)); // hide the skill-scream animation
                return;
            }
            UnitSkill.NoDamage(map, src, bl, SkillId, -1, StatusChange.ScStart1(map, src, bl, Sc.Hiding, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    public sealed class Envenom() : WeaponSkillImpl(SkillIds.TF_POISON)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (!StatusChange.ScStart2(map, src, target, Sc.Poison, 4 * lv + 10, lv, src.Id, UnitSkill.Time2(map, SkillId, lv)) && src is Player sd)
                UnitSkill.Fail(sd, SkillId);
        }
    }

    public sealed class Detoxify() : SkillImpl(SkillIds.TF_DETOXIFY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, bl, SkillId, lv);
            StatusChange.End(map, bl, Sc.Poison);
            StatusChange.End(map, bl, Sc.DPoison);
        }
    }
}
