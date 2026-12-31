// First and second job skills the first sweep found unregistered (skills group C1-A). Ported from rathena
// (commit 1c33058), GPL-3.0:
//   src/map/skills/swordman/autoberserk.cpp (SM_AUTOBERSERK), status.cpp:10873-10876 (SC_AUTOBERSERK start),
//     13560-13563 (end), 14222-14235 (the 100 ms check that starts / ends the infinite SC_PROVOKE), skill.cpp:9600-9608
//     (no SP taken on castend)
//   src/map/skills/archer/makingarrow.cpp (AC_MAKINGARROW), clif.cpp:4240-4279 clif_arrow_create_list,
//     clif.cpp:13454-13483 clif_parse_SelectArrow (the AC_MAKINGARROW case), skill.cpp:13523-13570 skill_arrow_create,
//     Data/CreateArrowDb.cs (create_arrow_db.yml)
//   src/map/skills/archer/chargearrow.cpp (AC_CHARGEARROW)
//   src/map/skills/merchant/cartrevolution.cpp (MC_CARTREVOLUTION), skill.cpp:2637-2640 (cart_revo_knockback pushes
//     west, Skills/Knockback.cs)
//   src/map/skills/merchant/changecart.cpp (MC_CHANGECART; the look itself is CZ_REQ_CHANGECART, Items/Cart.cs Change)
//   src/map/skills/merchant/crazyuproar.cpp (MC_LOUD, RENEWAL party version), status.cpp:6769-6770 (STR +4),
//     7318-7320 (RENEWAL batk +30)
//   src/map/skills/merchant/decoratecart.cpp (MC_CARTDECORATE), clif.cpp:12639-12654 clif_SelectCart (ZC_SELECTCART),
//     12657-12677 clif_parse_SelectCart (CZ_SELECTCART -> pc_setcart 10..12)
//   src/map/skills/acolyte/holylight.cpp (AL_HOLYLIGHT), skill.cpp:9610-9612 (SP x5 with the Priest spirit)
//   src/map/skills/mage/energycoat.cpp (MG_ENERGYCOAT, a StatusSkillImpl), battle.cpp:1879-1894 (RENEWAL: weapon and
//     magic damage cut by 6% per 20% SP, SP drained per hit)
//   src/map/skills/merchant/twilightalchemy1.cpp (AM_TWILIGHT1: 200 White Potions through skill_produce_mix)
//   src/map/skills/novice/helpangel.cpp (NV_HELPANGEL), status.cpp:12700-12703 (start), 15108-15114 (1000 HP and
//     350 SP each second)
//
// Coverage:
//   SM_AUTOBERSERK     done (toggle; SC_PROVOKE level 10 with val4 1 while HP <= 25%, ended above that and with the status)
//   AC_MAKINGARROW     done (ZC_MAKINGARROW_LIST of the sources held, CZ_REQ_MAKINGARROW makes the arrows)
//   AC_CHARGEARROW     done (ratio +50; the knockback comes from skill_db)
//   MC_CARTREVOLUTION  done (splash with SD_PREAMBLE, cart weight ratio, GN_REMODELING_CART hit, west knockback)
//   MC_CHANGECART      done (the skill itself only shows the effect, as in rathena)
//   MC_LOUD            done (party members in range, STR +4, batk +30)
//   MC_CARTDECORATE    done (ZC_SELECTCART 10..12, CZ_SELECTCART sets the cart)
//   AL_HOLYLIGHT       done (ends SC_P_ALTER, ratio +25, x5 and SP x5 with SC_SPIRIT SL_PRIEST once a port adds it)
//   MG_ENERGYCOAT      done (SC_ENERGYCOAT damage cut in Battle/StatusDamage.Reduce)
//   AM_TWILIGHT1       done (Skills/ProduceMix.cs already knows the skill)
//   AM_TWILIGHT2/3     done (twilightalchemy2.cpp, twilightalchemy3.cpp: Slim White Potions; Alcohol + Acid + Flame Bottles)
//   NV_HELPANGEL       done (party members in range, the heal each second)
// Energy Coat also cuts reflected magic (skill.cpp:2834-2842, Battle/MagicReflect.Damage).
// Left out: the cart look list
// beyond 10..12 (rathena sends only these three), produce_item_name_input 0x4 is honoured but skill_drop_items_full
// drops on the caster's cell without the floor item's owner rules.
using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>The sc_type values of these skills (status.hpp).</summary>
public static class ClassicGapSc
{
    public const int Loud = 48, HelpAngel = 741;
}

public static class ClassicGapSkills
{
    public const int SM_AUTOBERSERK = 146, AC_MAKINGARROW = 147, AC_CHARGEARROW = 148, MC_CARTREVOLUTION = 153, MC_CHANGECART = 154,
        MC_LOUD = 155, AL_HOLYLIGHT = 156, MG_ENERGYCOAT = 157, MC_CARTDECORATE = 2544, NV_HELPANGEL = 5076;
    private const int WhitePotion = 504; // ITEMID_WHITE_POTION
    private const int WhiteSlimPotion = 547, EmptyBottle = 713, Alcohol = 970, FireBottle = 7135, AcidBottle = 7136; // itemdb.hpp:54-92
    private const int GnRemodelingCart = 2475;

    public static void Register(Action<SkillImpl> add)
    {
        add(new AutoBerserk());
        add(new MakingArrow());
        add(new ChargeArrow());
        add(new CartRevolution());
        add(new ChangeCart());
        add(new PartyStatusSkill(MC_LOUD));
        add(new DecorateCart());
        add(new HolyLight());
        add(new StatusSkillImpl(MG_ENERGYCOAT));
        add(new TwilightAlchemy1());
        add(new TwilightAlchemy2());
        add(new TwilightAlchemy3());
        add(new PartyStatusSkill(NV_HELPANGEL));
    }

    // ---- status hooks (called from Status/StatusChangeCalc.cs, Skills/SkillStatusHooks.cs, Battle/StatusDamage.cs) ----

    /// <summary>SC_LOUD: STR +4 (status.cpp:6769-6770).</summary>
    public static int Str(StatusChanges sc) => sc.Has(ClassicGapSc.Loud) ? 4 : 0;

    /// <summary>SC_LOUD: RENEWAL batk +30 (status.cpp:7318-7320).</summary>
    public static int Batk(StatusChanges sc) => sc.Has(ClassicGapSc.Loud) ? 30 : 0;

    /// <summary>status_change_start's val setup for SC_AUTOBERSERK and SC_HELPANGEL.</summary>
    public static void StartValues(int type, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case Sc.AutoBerserk: // status.cpp:10873-10876
                tickTime = 100; // Check to start/end provoke every interval
                tick = StatusChange.Infinite;
                break;
            case ClassicGapSc.HelpAngel: // status.cpp:12700-12703
                tickTime = 1000;
                val4 = (int)(tick / tickTime);
                break;
        }
    }

    /// <summary>status_change_timer: the next interval in ms, 0 to end, null when not one of these statuses.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        switch (e.Type)
        {
            case Sc.AutoBerserk: // status.cpp:14222-14235
            {
                var hp = Combat.Hp(bl);
                var max = Combat.MaxHp(bl);
                if (bl.Sc.Get(Sc.Provoke) is { Val4: 1 })
                {
                    // End infinite provoke granted by auto berserk
                    if (hp > max / 4) StatusChange.End(map, bl, Sc.Provoke);
                }
                else if (hp <= max / 4) // Start infinite provoke granted by auto berserk
                    StatusChange.ScStart4(map, bl, bl, Sc.Provoke, 100, 10, 0, 0, 1, StatusChange.Infinite);
                return 100; // Repeat check every interval
            }
            case ClassicGapSc.HelpAngel: // status.cpp:15108-15114
                if (--e.Val4 >= 0)
                {
                    SkillHelpers.Heal(map, bl, 1000, 350); // Heal amount not displayed
                    return 1000;
                }
                return 0;
        }
        return null;
    }

    /// <summary>status_change_end: SC_AUTOBERSERK takes its infinite SC_PROVOKE with it (status.cpp:13560-13563).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == Sc.AutoBerserk && bl.Sc.Get(Sc.Provoke) is { Val4: 1 }) StatusChange.End(map, bl, Sc.Provoke);
    }

    /// <summary>
    /// battle_calc_damage's SC_ENERGYCOAT (RENEWAL, battle.cpp:1879-1894): weapon and magic damage (not Cart Termination)
    /// is cut by 6% per 20% of SP left, and each hit costs 1% + 0.5% per 20% of max SP; the status ends when SP runs out.
    /// </summary>
    public static long EnergyCoat(Unit target, long damage, int flag, int skillId)
    {
        const int bfWeapon = 0x01, bfMagic = 0x02, wsCartTermination = 485;
        if (damage <= 0 || !target.Sc.Has(ElementalMasterSc.EnergyCoat)) return damage;
        if (((flag & (bfWeapon | bfMagic)) == 0 || skillId == wsCartTermination) && skillId != GeneticSkills.GN_HELLS_PLANT_ATK) return damage;
        // status->sp / status->max_sp of any unit: a monster's SP pool is never spent here (status_charge does nothing for it,
        // StatusChange.Charge), so it stays at its mob_db Sp; a homunculus, mercenary or elemental uses its own SP
        var (sp, maxSp) = target switch
        {
            Player p => (p.Character.Sp, p.Character.MaxSp),
            Companion c => (c.Sp, c.MaxSp),
            _ => (Battle.Combat.StatusOf(target).MaxSp, Battle.Combat.StatusOf(target).MaxSp),
        };
        if (maxSp <= 0) return damage;
        var per = (100 * sp / maxSp - 1) / 20; // 100% should be counted as the 80~99% interval
        if (target.Map is { } map && target is Player && !StatusChange.Charge(map, target, 0, (10 + 5 * per) * maxSp / 1000))
            StatusChange.End(map, target, ElementalMasterSc.EnergyCoat);
        else if (target is Companion cc && (10 + 5 * per) * maxSp / 1000 is var cost && cost > 0 && target.Map is { } cmap)
        {
            if (cc.Sp < cost) StatusChange.End(cmap, target, ElementalMasterSc.EnergyCoat);
            else cc.Sp -= cost; // status_charge on the companion's SP
        }
        return damage - damage * 6 * (1 + per) / 100; // Reduction: 6% + 6% every 20%
    }

    /// <summary>skill_consume_requirement type 1 (skill.cpp:9600-9612): Auto Berserk is free, Holy Light costs 5x under the Priest spirit.</summary>
    public static int ConsumeSp(Player p, int skillId, int sp) => skillId switch
    {
        SM_AUTOBERSERK => 0,
        AL_HOLYLIGHT when HasPriestSpirit(p) => sp * 5,
        _ => sp,
    };

    /// <summary>sc->getSCE(SC_SPIRIT)->val2 == SL_PRIEST; the status is looked up by name so a later Soul Linker port turns it on.</summary>
    private static bool HasPriestSpirit(Unit u)
    {
        if (u.Map?.Data is not { } data) return false;
        var spirit = data.StatusChanges.IdOf("SPIRIT");
        var slPriest = data.Skills.IdOf("SL_PRIEST");
        return spirit >= 0 && slPriest != 0 && u.Sc.Get(spirit)?.Val2 == slPriest;
    }

    // ---- Arrow Crafting ----

    /// <summary>clif_arrow_create_list: the sources held (unequipped, identified); the menu is kept when any.</summary>
    public static void ArrowCreateList(Player sd, GameData data)
    {
        var pkt = new ZcMakingarrowList();
        foreach (var arrow in data.CreateArrow.All)
        {
            if (data.Items.Get(arrow.NameId) is null) continue;
            var it = sd.Inventory.Where(i => i.NameId == arrow.NameId && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault();
            if (it is null || it.Equip != 0 || !it.Identify) continue;
            pkt.Items.Add(new ZcMakingarrowListSub { ItemId = (uint)arrow.NameId });
        }
        sd.Send(pkt);
        if (pkt.Items.Count > 0)
        {
            sd.SkillState.MenuSkillId = AC_MAKINGARROW;
            sd.SkillState.MenuSkillVal = pkt.Items.Count;
        }
    }

    /// <summary>skill_arrow_create: one source item becomes its arrows; false when it cannot.</summary>
    public static bool ArrowCreate(MapInstance map, Player sd, int nameId)
    {
        var data = map.Data!;
        if (nameId == 0 || data.Items.Get(nameId) is null || data.CreateArrow.Count == 0) return false;
        if (data.CreateArrow.Get(nameId) is not { } arrow || arrow.Created.Count == 0) return false;
        var src = sd.Inventory.Where(i => i.NameId == nameId && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault();
        if (src is null) return false;
        InventoryOps.Delete(sd, data, src.Index, 1, 0); // LOG_TYPE_PRODUCE
        var named = (data.Battle.Get("produce_item_name_input", 0x3) & 0x4) != 0;
        foreach (var (made, amount) in arrow.Created)
        {
            if (made == 0 || data.Items.Get(made) is not { } d || amount == 0) continue;
            var tmp = new InventoryItem { NameId = made, Amount = amount, Identify = true };
            if (named)
            {
                tmp.Cards = [Card0Create, 0, sd.CharId & 0xFFFF, (sd.CharId >> 16) & 0xFFFF];
                tmp.CrafterCharId = sd.CharId;
            }
            var res = InventoryOps.Add(sd, data, tmp, amount);
            if (res == AddItemResult.Success) continue;
            sd.Send(InventoryOps.PickupAck(tmp, d, amount, (byte)res)); // clif_additem(sd, 0, 0, flag)
            if (data.Battle.Get("skill_drop_items_full", 0) != 0)
                FloorItems.Add(map, data, tmp, amount, sd.X, sd.Y, 0, 0, 0, 4, null, false, null, BlType.Item);
        }
        return true;
    }

    // ---- Decorate Cart ----

    /// <summary>clif_SelectCart: ZC_SELECTCART with the looks 10..12.</summary>
    public static void SelectCartList(Player sd)
    {
        var pkt = new ZcSelectcart { Aid = (uint)sd.Id };
        for (var i = 0; i < 3; i++) pkt.Carts.Add(new GuildByte { Value = (byte)(10 + i) });
        sd.Send(pkt);
    }

    /// <summary>clif_parse_SelectCart (CZ_SELECTCART): MC_CARTDECORATE, the own account id and a look of 10..12.</summary>
    public static bool SelectCart(GameWorld world, Player sd, int aid, int type)
    {
        if (sd.Skills.GetValueOrDefault(MC_CARTDECORATE) < 1 || aid != sd.Id) return false;
        if (type is < 10 or > 12) return false; // Check type
        return Cart.Set(world, sd, type);
    }

    // ---- the skills ----

    /// <summary>SM_AUTOBERSERK: toggles SC_AUTOBERSERK for 60 seconds (the status itself is infinite).</summary>
    public sealed class AutoBerserk() : SkillImpl(SM_AUTOBERSERK)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? Sc.AutoBerserk;
            var ok = target.Sc.Has(type)
                ? StatusChange.End(map, target, type)
                : StatusChange.ScStart1(map, src, target, type, 100, lv, 60000);
            UnitSkill.NoDamage(map, src, target, SkillId, lv, ok);
        }
    }

    /// <summary>AC_MAKINGARROW: the list of what can be crafted.</summary>
    public sealed class MakingArrow() : SkillImpl(AC_MAKINGARROW)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            ArrowCreateList(sd, map.Data!);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    public sealed class ChargeArrow() : WeaponSkillImpl(AC_CHARGEARROW)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 50;
    }

    public sealed class CartRevolution() : SplashSkillImpl(MC_CARTREVOLUTION)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 50;
            if (src.Player is { } sd)
            {
                var cart = CartState.Of(sd);
                var max = sd.Map?.Data is { } data ? Cart.MaxWeight(sd, data) : 0;
                if (cart.Weight > 0 && max > 0) ratio += 100 * cart.Weight / max; // +1% every 1% weight
            }
            else ratio += 100; // Max damage for non players.
        }

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate)
        {
            if (src.Player is { } sd && sd.Skills.GetValueOrDefault(GnRemodelingCart) is var rc and > 0) hitRate += rc * 4;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            base.CastEndDamageId(map, src, target, lv, tick, flag | SkillFlag.Preamble); // a fake packet will be sent for the first target to be hit
    }

    public sealed class ChangeCart() : SkillImpl(MC_CHANGECART)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>MC_LOUD (RENEWAL) and NV_HELPANGEL: the status on the caster alone, or on every party member in range.</summary>
    public sealed class PartyStatusSkill(int skillId) : StatusSkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || (sd.Character.PartyId ?? 0) == 0 || (flag & 1) != 0)
            {
                base.CastEndNoDamageId(map, src, target, lv, tick, flag);
                return;
            }
            PriestSkills.ForEachPartyMember(map, sd, map.Data!.Skills.Get(SkillId)!.GetSplash(lv),
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }
    }

    public sealed class DecorateCart() : SkillImpl(MC_CARTDECORATE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is Player sd) SelectCartList(sd);
        }
    }

    public sealed class HolyLight() : SkillImpl(AL_HOLYLIGHT)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var pAlter = map.Data!.StatusChanges.IdOf("P_ALTER");
            if (pAlter >= 0) StatusChange.End(map, target, pAlter);
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 25;
            if (src.Player is { } sd && HasPriestSpirit(sd)) ratio *= 5; // Does 5x damage include bonuses from other skills?
        }
    }

    public sealed class TwilightAlchemy1() : SkillImpl(SkillIds.AM_TWILIGHT1)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            // Prepare 200 White Potions.
            if (!ProduceMix.Produce(map, sd, SkillId, WhitePotion, 0, 0, 0, 200, -1)) UnitSkill.Fail(sd, SkillId);
        }
    }

    // Ported from rathena src/map/skill.cpp:8613-8619, src/map/party.cpp:228-266, 1122-1141 (commit 1c33058), GPL-3.0
    /// <summary>party_skill_check for the second and the third: a member of this job is in the party and in the game, on
    /// whatever map. ``job`` with JobDb.SecondMask: babies and the later jobs of a Super Novice count too, but a Star
    /// Gladiator is no Taekwon any more.</summary>
    private static bool InCompanyOf(MapInstance map, Player sd, int skillId, string job)
    {
        var jobs = map.Data!.Jobs;
        if (map.World?.Social.Parties.Of(sd) is { } party
            && party.OnlinePlayers.Any(m => jobs.Get(m.Character.Class) is { } j && jobs.IsJob(j.MapId, Data.JobDb.SecondMask, job))) return true;
        UnitSkill.Fail(sd, skillId);
        return false;
    }

    /// <summary>AM_TWILIGHT2 (twilightalchemy2.cpp): 200 Slim White Potions.</summary>
    public sealed class TwilightAlchemy2() : SkillImpl(SkillIds.AM_TWILIGHT2)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => InCompanyOf(map, p, SkillId, "SUPER_NOVICE");

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (!ProduceMix.Produce(map, sd, SkillId, WhiteSlimPotion, 0, 0, 0, 200, -1)) UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>AM_TWILIGHT3 (twilightalchemy3.cpp): 100 Alcohol, 50 Acid Bottles and 50 Flame Bottles, only when all
    /// three can be made and 200 Empty Bottles are held.</summary>
    public sealed class TwilightAlchemy3() : SkillImpl(SkillIds.AM_TWILIGHT3)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => InCompanyOf(map, p, SkillId, "TAEKWON");

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var data = map.Data!;
            var ebottle = sd.Inventory.FirstOrDefault(i => i.NameId == EmptyBottle)?.Amount ?? 0; // pc_search_inventory
            int alcohol, acid, fire;
            // check if you can produce all three, if not, then fail
            if ((alcohol = ProduceMix.CanProduce(sd, data, Alcohol, -1, 100)) == 0 || (acid = ProduceMix.CanProduce(sd, data, AcidBottle, -1, 50)) == 0
                || (fire = ProduceMix.CanProduce(sd, data, FireBottle, -1, 50)) == 0 || ebottle < 200)
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            ProduceMix.Produce(map, sd, SkillId, Alcohol, 0, 0, 0, 100, alcohol - 1);
            ProduceMix.Produce(map, sd, SkillId, AcidBottle, 0, 0, 0, 50, acid - 1);
            ProduceMix.Produce(map, sd, SkillId, FireBottle, 0, 0, 0, 50, fire - 1);
        }
    }
}
