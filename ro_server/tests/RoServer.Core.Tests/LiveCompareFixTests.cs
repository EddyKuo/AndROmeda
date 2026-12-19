// Fixes from the 2026-12-15 live comparison with rAthena (docs/4-status/43-testing/438-ro-server-acceptance.md batch 17).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class LiveCompareFixTests
{
    // status_change_start (status.cpp:13191): the icon carries val1..3 only for statuses flagged SendVal1..3 in
    // status.yml, otherwise 1, 0, 0. rAthena sent EFST_HIDING as (1, 0, 0) and EFST_CLOAKINGEXCEED as (1, 0, val3);
    // ro_server sent the raw values (10, 300, 0).
    [Fact]
    public void TheStatusIconSendsOnlyTheFlaggedValues()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, Sc.Hiding, 100, 10, 300, 7, 0, 30_000));
        Assert.Contains(client.Of<ZcMsgStateChange3>(), c => c.Index == 4 && c.State == 1 && c.Val1 == 1 && c.Val2 == 0 && c.Val3 == 0);
        env.Run(() => StatusChange.End(env.Map, p, Sc.Hiding));
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, GuillotineCrossSc.CloakingExceed, 100, 5, 6, 40, 0, 30_000));
        Assert.Contains(client.Of<ZcMsgStateChange3>(), c => c.Index == 333 && c.State == 1 && c.Val1 == 1 && c.Val2 == 0 && c.Val3 == 40);
    }

    // clif_status_change (clif.cpp:6560) sends to SELF only for pc_isinvisible (a GM's @hide); a hiding player's icon
    // still goes to the area. rAthena showed SkillTest4 the EFST_HIDING of SkillTest1, ro_server did not.
    [Fact]
    public void AHidingPlayersIconReachesTheArea()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        env.AddPlayer(12, 10, out var other);
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, Sc.Hiding, 100, 10, 0, 0, 0, 30_000));
        Assert.Contains(other.Of<ZcMsgStateChange3>(), c => c.Index == 4 && c.Aid == (uint)p.Id && c.State == 1);
    }

    // pc_equipitem for ammo (pc.cpp:12163-12165) calls clif_arrowequip (clif.cpp:4203-4216): the EFST_CLIENT_ONLY_EQUIP_ARROW
    // icon, ZC_EQUIP_ARROW with the index and ZC_ACTION_FAILURE 3, and no ZC_REQ_WEAR_EQUIP_ACK. ro_server sent the
    // equip ack, so the client never marked the arrows worn.
    [Fact]
    public void EquippingAmmoSendsTheArrowEquipPackets()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 3, baseLv: 50);
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = 1701, Identify = true }, 1)));
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, p.Inventory.First(i => i.NameId == 1701).Index, (uint)EquipPos.HandR))); // ammo_check_weapon: a bow first
        var arrows = new InventoryItem { NameId = 1750, Identify = true };
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, arrows, 100)));
        var a = p.Inventory.First(i => i.NameId == 1750);
        client.Clear();
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, a.Index, (uint)EquipPos.Ammo)));
        Assert.Contains(client.Of<ZcMsgStateChange3>(), c => c.Index == Efst.ClientOnlyEquipArrow && c.State == 1);
        Assert.Contains(client.Of<ZcEquipArrow>(), e => e.Index == a.Index + 2);
        Assert.Contains(client.Of<ZcActionFailure>(), f => f.Type == 3);
        Assert.DoesNotContain(client.Of<ZcReqWearEquipAck>(), _ => true);
    }

    // skill_check_condition_castend's weapon check (skill.cpp:9224-9248): a gun skill without the gun type tells which
    // gun is needed with ZC_MSG. rAthena answered RL_H_MINE without a grenade launcher with MSI 2561; ro_server sent
    // the skill failure "this weapon" (6).
    [Fact]
    public void AGunSkillWithoutItsGunNamesTheGun()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4215, baseLv: 175);
        env.Learn(p, RebellionSkills.RL_H_MINE, 5);
        client.Clear();
        Assert.False(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, env.Data.Skills.Get(RebellionSkills.RL_H_MINE)!, 5)));
        Assert.Contains(client.Of<ZcMsg>(), m => m.MsgId == 2561);
        Assert.DoesNotContain(client.Of<ZcAckTouseskill>(), _ => true);
    }

    // skill_check_condition_castend (skill.cpp:9553-9566): a missing Ancilla is USESKILL_FAIL_ANCILLA (14). rAthena
    // answered Epiclesis that way; ro_server sent USESKILL_FAIL_NEED_ITEM (71) with item 12333.
    [Fact]
    public void AMissingAncillaHasItsOwnCause()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4057, baseLv: 175);
        p.Skills[ArchBishopSkills.AB_EPICLESIS] = 5;
        client.Clear();
        Assert.False(env.Run(() => UnitSkill.CheckCastEnd(env.Map, p, env.Data.Skills.Get(ArchBishopSkills.AB_EPICLESIS)!, 5)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.Cause == 14 && a.ItemId == 0);
    }

    // clif_status_change (clif.cpp:6555-6557) and StatusRelevantBLTypes (status.cpp:16418-16423): a monster gets an
    // icon only for statuses with BlEffect. rAthena sent no EFST_SHADOW_SCAR for the Shadow Scar on a monster;
    // ro_server did.
    [Fact]
    public void AMonsterGetsOnlyBlEffectIcons()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var mob = env.AddMob("PORING", 11, 10);
        var scar = env.Data.StatusChanges.Get(Skills.ShadowCrossSc.ShadowScar)!;
        var crystal = env.Data.StatusChanges.Get(env.Data.StatusChanges.IdOf("SC_CRYSTALIZE"))!;
        Assert.False(env.Data.StatusChanges.IconShownOnNonPlayers(scar.Icon));
        Assert.True(env.Data.StatusChanges.IconShownOnNonPlayers(crystal.Icon));
        client.Clear();
        env.Run(() => StatusChange.Icon(env.Map, mob, scar.Icon, true, 10_000, 1, 0, 0));
        env.Run(() => StatusChange.Icon(env.Map, mob, crystal.Icon, true, 10_000, 1, 0, 0));
        Assert.DoesNotContain(client.Of<ZcMsgStateChange3>(), c => c.Index == scar.Icon);
        Assert.Contains(client.Of<ZcMsgStateChange3>(), c => c.Index == crystal.Icon && c.Aid == (uint)mob.Id);
        // a player still gets every icon
        env.Run(() => StatusChange.Icon(env.Map, p, scar.Icon, true, 10_000, 1, 0, 0));
        Assert.Contains(client.Of<ZcMsgStateChange3>(), c => c.Index == scar.Icon && c.Aid == (uint)p.Id);
    }

    // skill_get_requirement (skill.cpp:9915-9925): with RA_RESEARCHTRAP, a Hunter trap takes one Special Alloy Trap
    // (7940) when the Traps (1065) are short. ro_server always asked for 1065 and failed with cause 71.
    [Fact]
    public void ARangerSetsHunterTrapsWithAlloyTraps()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4056, baseLv: 99);
        p.Skills[SkillIds.HT_LANDMINE] = 5; // straight into the list: the requirement does not look at the tree
        Assert.Contains((1065, 1), UnitSkill.Requirement(p, env.Data.Skills.Get(SkillIds.HT_LANDMINE)!, 5).Items);
        p.Skills[RangerSkills.RA_RESEARCHTRAP] = 1;
        Assert.Equal([(7940, 1)], UnitSkill.Requirement(p, env.Data.Skills.Get(SkillIds.HT_LANDMINE)!, 5).Items);
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = 1065, Identify = true }, 5)));
        Assert.Equal([(1065, 1)], UnitSkill.Requirement(p, env.Data.Skills.Get(SkillIds.HT_LANDMINE)!, 5).Items);
        // skill_consume_requirement deletes with DELITEM_SKILLUSE (skill.cpp:9722): delete_type 1, ro_server sent 0
        env.Run(() => UnitSkill.Consume(env.Map, p, env.Data.Skills.Get(SkillIds.HT_LANDMINE)!, 5, 2));
        Assert.Contains(client.Of<ZcDeleteItemFromBody>(), d => d.DeleteType == 1 && d.Count == 1);
    }
}

public sealed class LiveCompareAreaTests
{
    [Fact]
    public void HeavensDriveHitsACloakedPlayerOnAVersusMap()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var wiz = env.AddPlayer(10, 10, 9 /* Wizard */, out _, "WZ_", "MG_");
        var as_ = env.AddPlayer(13, 10, 12 /* Assassin */, out var aClient, "AS_");
        env.World.MapFlags.Values[("test", World.MapFlags.Pvp)] = 1;
        as_.Character.Option = 0x4;
        env.Run(() => StatusChange.ScStart4(env.Map, as_, as_, Sc.Cloaking, 100, 10, 0, 0, 0, 60_000));
        var hp = as_.Character.Hp;
        env.Run(() => SkillUnits.Place(env.Map, wiz, SkillIds.WZ_HEAVENDRIVE, 5, 13, 10, env.Map.Now, 0));
        env.Advance(2000);
        Assert.True(as_.Character.Hp < hp, $"hp {as_.Character.Hp} of {hp}");
    }

    // pc_equipitem takes the old item off with pc_unequipitem flag 1|2|4 (pc.cpp:12150-12158): status_calc_pc runs then
    // (pc.cpp:12350-12352), so the DEF pair goes out between ZC_REQ_TAKEOFF_EQUIP_ACK and ZC_REQ_WEAR_EQUIP_ACK and again
    // after the new item. Live batch 46 (ex, item 212): rAthena sent DEF 0 and DEF 10 swapping two Cotton Shirts,
    // ro_server sent nothing.
    [Fact]
    public void SwappingArmorSendsTheStatsOfTheBareSlotFirst()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, baseLv: 50);
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = 2301, Identify = true }, 1)));
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = 2301, Identify = true }, 1)));
        var shirts = p.Inventory.Where(i => i.NameId == 2301).ToList();
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, shirts[0].Index, (uint)EquipPos.Armor)));
        client.Clear();
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, shirts[1].Index, (uint)EquipPos.Armor)));
        var sent = client.Sent.Where(x => x is ZcReqTakeoffEquipAck or ZcReqWearEquipAck or ZcParChange { VarId: 46 }).ToList();
        Assert.IsType<ZcReqTakeoffEquipAck>(sent[0]);
        Assert.Equal(0, Assert.IsType<ZcParChange>(sent[1]).Count);
        Assert.IsType<ZcReqWearEquipAck>(sent[2]);
        Assert.Equal(10, Assert.IsType<ZcParChange>(sent[3]).Count);
        Assert.Equal(4, sent.Count);
    }

    // pc_equipitem sets sd->equip_index[i] = n slot by slot in EQI order (pc.cpp:12150-12158), so a bow put on over a
    // knife is already in EQI_HAND_L when the knife comes off EQI_HAND_R: the weapon look carries the bow as the shield
    // and the recalc counts it as a left-hand weapon (ATK2 15, range 5) before ZC_REQ_WEAR_EQUIP_ACK. Live batch 46
    // (kb, item 212).
    [Fact]
    public void ABowOverAKnifeIsInTheLeftHandWhileTheKnifeComesOff()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 3, baseLv: 50);
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = 1201, Identify = true }, 1)));
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = 1701, Identify = true }, 1)));
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, p.Inventory.First(i => i.NameId == 1201).Index, (uint)EquipPos.HandR)));
        client.Clear();
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, p.Inventory.First(i => i.NameId == 1701).Index, (uint)EquipPos.Arms)));
        var sent = client.Sent.ToList();
        var off = sent.FindIndex(x => x is ZcReqTakeoffEquipAck);
        var on = sent.FindIndex(x => x is ZcReqWearEquipAck);
        Assert.True(off > 0 && on > off);
        var look = Assert.IsType<ZcSpriteChange2>(sent[off - 1]);
        Assert.Equal((2, 0, 1701), ((int)look.Type, (int)look.Val, (int)look.Val2));
        Assert.Contains(sent[off..on], x => x is ZcParChange { VarId: 42, Count: 15 });
        Assert.Contains(sent[off..on], x => x is ZcAttackRange { CurrentAttRange: 5 });
    }
    // Live batch 47 (cl, 063e169 on rAthena): a Ranger with Vulture's Eye 10 putting a Bow over a Knife. While the Knife
    // comes off, rAthena's weapon type is still the old one (sd->weapontype1/2 change only in pc_unequipitem and after the
    // slot loop of pc_equipitem, pc.cpp:12172-12195; pc_calcweapontype 1515-1530), so status.weapon is W_FIST and
    // AC_VULTURE adds no range (status.cpp:4485-4490): ZC_ATTACK_RANGE 5, then 15 once the Bow is on. ro_server took
    // the weapon type from the slots, saw a bow in the left hand and sent 15 in the middle.
    [Fact]
    public void TheWeaponTypeOfANewItemCountsOnlyAfterItIsOn()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 3, baseLv: 50);
        p.Skills[SkillIds.AC_VULTURE] = 10;
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = 1201, Identify = true }, 1)));
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = 1701, Identify = true }, 1)));
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, p.Inventory.First(i => i.NameId == 1201).Index, (uint)EquipPos.HandR)));
        client.Clear();
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, p.Inventory.First(i => i.NameId == 1701).Index, (uint)EquipPos.Arms)));
        var sent = client.Sent.ToList();
        var off = sent.FindIndex(x => x is ZcReqTakeoffEquipAck);
        var on = sent.FindIndex(x => x is ZcReqWearEquipAck);
        Assert.Equal([5], sent[off..on].OfType<ZcAttackRange>().Select(r => (int)r.CurrentAttRange));
        Assert.Equal([15], sent[on..].OfType<ZcAttackRange>().Select(r => (int)r.CurrentAttRange));
    }
}
