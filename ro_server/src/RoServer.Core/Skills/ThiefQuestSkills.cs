// The thief quest skills (npc/quests/skills/thief_skills.txt, Alcouskou). Ported from rathena
// src/map/skills/thief/sandattack.cpp, backslide.cpp, findstone.cpp and stonefling.cpp (commit 1c33058), GPL-3.0.
// TF_THROWSTONE's damage is MiscAttack (battle.cpp:6343).
// Left out: the pre-renewal clif_slide branch.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

public static class ThiefQuestSkills
{
    public const int TF_SPRINKLESAND = 149, TF_BACKSLIDING = 150, TF_PICKSTONE = 151, TF_THROWSTONE = 152;
    private const int ItemIdStone = 7049; // ITEMID_STONE

    public static void Register(Action<SkillImpl> add)
    {
        add(new SandAttack());
        add(new BackSlide());
        add(new FindStone());
        add(new StoneFling());
    }

    public sealed class SandAttack() : WeaponSkillImpl(TF_SPRINKLESAND)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 30;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Blind, src is Player ? 20 : 15, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class BackSlide() : SkillImpl(TF_BACKSLIDING)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            if (!Combat.IsEndure(map, bl, tick, visible: true)) bl.EndureTick = tick + 200; // backslide.cpp:17-18
            // RENEWAL: blown backwards from the way it faces, then clif_blown so no casting animation shows
            var count = map.Data!.Skills.Get(SkillId)?.GetBlewCount(lv) ?? 0;
            var moved = Knockback.Blown(map, src, bl, count, (int)bl.Dir, BlownFlag.IgnoreNoKnockback | BlownFlag.DontSendPacket);
            UnitSkill.NoDamage(map, src, bl, SkillId, lv);
            if (moved > 0) Knockback.Blown(map, src);
        }
    }

    public sealed class FindStone() : SkillImpl(TF_PICKSTONE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var data = map.Data!;
            UnitSkill.NoDamage(map, src, bl, SkillId, lv);
            var item = new InventoryItem { NameId = ItemIdStone, Amount = 1, Identify = true };
            var added = InventoryOps.Add(sd, data, item, 1);
            if (added == AddItemResult.Success) return;
            // clif_additem(sd, 0, 0, eflag), then skill_drop_items_full puts it on the floor
            sd.Send(new ZcItemPickupAck
            {
                Index = 0, Count = 0, Result = (byte)added,
                Slot = new Equipslotinfo(), OptionData = Enumerable.Range(0, 5).Select(_ => new ItemOptions()).ToArray(),
            });
            if (data.Battle.Get("skill_drop_items_full", 0) != 0)
                FloorItems.Add(map, data, item, 1, sd.X, sd.Y, 0, 0, 0, 4, null, false, null, BlType.Pc);
        }
    }

    public sealed class StoneFling() : SkillImpl(TF_THROWSTONE)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (src is Player)
            {
                // only blind if used by a player and the stun failed
                if (!StatusChange.ScStart1(map, src, target, Sc.Stun, 3, lv, UnitSkill.Time(map, SkillId, lv)))
                    StatusChange.ScStart1(map, src, target, Sc.Blind, 3, lv, UnitSkill.Time2(map, SkillId, lv));
            }
            else
                StatusChange.ScStart1(map, src, target, Sc.Stun, 5, lv, UnitSkill.Time(map, SkillId, lv)); // monsters: 5% stun, no blind
        }
    }
}
