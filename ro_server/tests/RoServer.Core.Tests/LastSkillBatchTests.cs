// The last server skill batch of 2026-12-15 (docs/4-status/42-coverage/423-server-skills-coverage.md 〈技能最後一批（2026-12-15）〉). Expected
// behaviour from rathena (commit 1c33058), cited per test.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class LastSkillBatchTests
{
    private sealed class ZeroRandom : IBattleRandom
    {
        public int Next(int n) => 0;
    }

    // skill_check_condition_castbegin (skill.cpp:8852-8861): on a GvG map Cursed Circle fails with msg 382 (red) when an
    // Emperium or a Guardian Stone is within its splash; elsewhere the sphere check goes on.
    [Fact]
    public void CursedCircleFailsNextToAnEmperiumOnGvgMaps()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var p = env.AddPlayer(10, 10, 4, out var client);
        env.Run(() => { for (var i = 0; i < 5; i++) SpiritBalls.Add(env.Map, p, 600_000, 5); });
        var emp = env.Data.Mobs.Get(1288)!;
        env.Run(() => Assert.Equal(0, Spawner.Spawn(env.Map, new Mob(130_000_001, emp, null, emp.Name, -1, 11, 10))));
        var sk = env.Data.Skills.Get(SuraSkills.SR_CURSEDCIRCLE)!;
        var req = 1;
        Assert.True(env.Run(() => SuraSkills.CheckSpheres(p, sk, 1, ref req))); // not a GvG map
        Assert.Equal(5, req);
        env.World.MapFlags.Values[("test", MapFlags.Gvg)] = 1;
        client.Clear();
        req = 1;
        Assert.False(env.Run(() => SuraSkills.CheckSpheres(p, sk, 1, ref req)));
        Assert.Contains(client.Of<ZcNpcChat>(), m => m.Gid == (uint)p.Id);
    }

    // skill_attack (skill.cpp:3003-3011): Venom Splasher shows the central target at level -2 and the others at -1;
    // Earth Shaker sends one hit at level -2 from the caster.
    [Fact]
    public void VenomSplasherAndEarthShakerUseTheirNegativeLevelPackets()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 12, baseLv: 99);
        var target = env.AddMob("GOLEM", 11, 10);
        var near = env.AddMob("GOLEM", 12, 11);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, target, SkillIds.AS_SPLASHER, 10, env.Clock.NowMs, 0));
        env.Advance(target.Sc.Get(Sc.Splasher)!.Val4 + 600);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.AS_SPLASHER && n.TargetId == (uint)target.Id && n.Level == -2);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.AS_SPLASHER && n.TargetId == (uint)near.Id && n.Level == -1);

        client.Clear();
        var mob = env.AddMob("GOLEM", 10, 12);
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Weapon, p, p, mob, SuraSkills.SR_EARTHSHAKER, 5, env.Clock.NowMs, 0));
        var hit = Assert.Single(client.Of<ZcNotifySkill>(), n => n.SkillId == SuraSkills.SR_EARTHSHAKER && n.TargetId == (uint)mob.Id);
        Assert.Equal((short)-2, hit.Level);
        Assert.Equal((short)1, hit.Count);
        Assert.Equal((uint)p.Id, hit.Aid);
    }

    // battle_calc_base_damage for a player (battle.cpp:2539-2626): the minimum is DEX x (80 + weapon level x 20) %, capped
    // at the weapon ATK, then the size fix, BATK and battle_add_weapon_damage. SC_CRESCENTELBOW uses it for a Sura
    // (battle.cpp:5211) instead of the monster formula.
    [Fact]
    public void CrescentElbowUsesThePlayerBaseDamage()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var mob = env.AddMob("PORING", 11, 10);
        p.Status.Dex = 50;
        p.Status.Batk = 30;
        p.Status.Rhw.Atk = 100;
        p.Status.Rhw.Atk2 = 0;
        p.Status.Rhw.WeaponLevel = 2;
        p.Status.Rhw.AtkMods = [100, 75, 50];
        var size = Combat.Side(mob).Size;
        // atkmin = 50 x 120 / 100 = 60, the draw is 0, size fix, then + BATK
        Assert.Equal(60L * p.Status.Rhw.AtkMods[size] / 100 + 30,
            WeaponAttack.RightHandBaseDamage(Combat.Side(p), Combat.Side(mob), env.Data, new ZeroRandom()));
        p.Status.Rhw.Atk = 40; // atkmin is capped at the weapon ATK
        Assert.Equal(40L * p.Status.Rhw.AtkMods[size] / 100 + 30,
            WeaponAttack.RightHandBaseDamage(Combat.Side(p), Combat.Side(mob), env.Data, new ZeroRandom()));
    }

    // skill_cleartimerskill (skill.cpp:4046-4075): a player's Tetra Vortex and Flash Combo hits survive its death; a
    // monster loses them, and so does everything else.
    [Fact]
    public void FlashComboHitsSurviveThePlayersDeath()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var mob = env.AddMob("PORING", 11, 10);
        var now = env.Clock.NowMs;
        env.Run(() =>
        {
            SkillTimers.Add(env.Map, p, now + 1000, mob.Id, 0, 0, SuraSkills.SR_DRAGONCOMBO, 1, 0, 0);
            SkillTimers.Add(env.Map, p, now + 1000, mob.Id, 0, 0, WarlockSkills.WL_TETRAVORTEX_FIRE, 1, 0, 0);
            SkillTimers.Add(env.Map, p, now + 1000, mob.Id, 0, 0, WarlockSkills.WL_CHAINLIGHTNING_ATK, 1, 0, 0);
            SkillTimers.Clear(p, death: true);
        });
        Assert.Equal([SuraSkills.SR_DRAGONCOMBO, WarlockSkills.WL_TETRAVORTEX_FIRE], SkillTimers.Of(p).Select(e => e.SkillId).ToArray());
        env.Run(() =>
        {
            SkillTimers.Add(env.Map, mob, now + 1000, p.Id, 0, 0, SuraSkills.SR_DRAGONCOMBO, 1, 0, 0);
            SkillTimers.Clear(mob, death: true);
            SkillTimers.Clear(p);
        });
        Assert.Empty(SkillTimers.Of(mob));
        Assert.Empty(SkillTimers.Of(p));
    }

    // SC_BERSERK's states in status.yml (NoChat, NoEquipItem, NoUnEquipItem; status_calc_state, status.cpp:5697-5793):
    // pc_equipitem fails (pc.cpp:12072-12079), pc_unequipitem from the client fails (pc.cpp:12411-12417).
    [Fact]
    public void BerserkKeepsTheEquipmentAsItIs()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 7);
        var knife = new InventoryItem { NameId = 1201, Identify = true };
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, knife, 1)));
        var guard = new InventoryItem { NameId = 2101, Identify = true };
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, guard, 1)));
        var k = p.Inventory.First(i => i.NameId == 1201);
        var g = p.Inventory.First(i => i.NameId == 2101);
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, k.Index, (uint)EquipPos.HandR)));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, LordKnightSc.Berserk, 100, 1, 60_000));
        Assert.True(p.Sc.Has(LordKnightSc.Berserk));
        Assert.True(StatusChange.HasState(env.Data, p, "NoChat"));
        Assert.False(env.Run(() => InventoryOps.Equip(p, env.Data, g.Index, (uint)EquipPos.HandL)));
        Assert.Equal(0u, g.Equip);
        Assert.False(env.Run(() => InventoryOps.UnequipRequest(p, env.Data, k)));
        Assert.NotEqual(0u, k.Equip);
        env.Run(() => StatusChange.End(env.Map, p, LordKnightSc.Berserk));
        Assert.True(env.Run(() => InventoryOps.UnequipRequest(p, env.Data, k)));
        Assert.Equal(0u, k.Equip);
    }

    // status_change_start / end of SC_KYOUGAKU (status.cpp:12339-12342, 13896-13899): EFST_ACTIVE_MONSTER_TRANSFORM with
    // val1 1002 (a Poring) when it starts; both icons off when it ends.
    [Fact]
    public void KyougakuShowsTheMonsterLook()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, KagerouOboroSc.Kyougaku, 100, 3, 10_000));
        Assert.True(p.Sc.Has(KagerouOboroSc.Kyougaku));
        Assert.Contains(client.Of<ZcMsgStateChange3>(), c => c.Index == 665 && c.State == 1 && c.Val1 == 1002);
        env.Run(() => StatusChange.End(env.Map, p, KagerouOboroSc.Kyougaku));
        Assert.Contains(client.Of<ZcMsgStateChange>(), c => c.Index == 665 && c.State == 0);
        Assert.Contains(client.Of<ZcMsgStateChange>(), c => c.Index == 651 && c.State == 0);
    }

    // unit_changetarget (unit.cpp:3532-3550): a unit targeting or chasing src turns to the new target; one that targets
    // something else keeps it. Zanzou turns the monsters on the caster to the clone (illusionshadow.cpp:28).
    [Fact]
    public void ZanzouDrawsTheMonstersOnTheCasterToTheClone()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4211, baseLv: 99);
        var other = env.AddPlayer(20, 20, out _);
        var chaser = env.AddMob("PORING", 13, 10);
        var busy = env.AddMob("PORING", 10, 13);
        env.Run(() =>
        {
            HomunSkills.ChangeTargetSub(env.Map, chaser, p);
            HomunSkills.ChangeTargetSub(env.Map, busy, other);
            UnitSkill.CastEndNoDamageId(env.Map, p, p, KagerouOboroSkills.KO_ZANZOU, 1, env.Clock.NowMs, 0);
        });
        var clone = env.Run(() => env.Map.Units.OfType<Mob>().Single(m => m.MasterId == p.Id));
        Assert.Equal(clone.Id, chaser.TargetId);
        Assert.Equal(clone.Id, chaser.Target);
        Assert.Equal(other.Id, busy.Target);
    }

    // status_change_end (status.cpp:13954-13975): an SC_H_MINE that runs out drops RL_H_MINE's ItemCost (Shooting_Mine)
    // under the bearer; one ended early drops nothing.
    [Fact]
    public void AnExpiredHowlingMineDropsTheMine()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var p = env.AddPlayer(10, 10, 4215, out _);
        var poring = env.Data.Mobs.Get("PORING")!;
        var mob = new Mob(130_000_011, poring, null, poring.Name, -1, 12, 10);
        var early = new Mob(130_000_012, poring, null, poring.Name, -1, 14, 10);
        env.Run(() => { Spawner.Spawn(env.Map, mob); Spawner.Spawn(env.Map, early); });
        env.Run(() =>
        {
            StatusChange.Start(env.Map, p, mob, RebellionSc.HMine, 10000, RebellionSkills.RL_H_MINE, 0, 0, 0, 5000, ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef);
            StatusChange.Start(env.Map, p, early, RebellionSc.HMine, 10000, RebellionSkills.RL_H_MINE, 0, 0, 0, 5000, ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef);
        });
        Assert.Equal(p.Id, mob.Sc.Get(RebellionSc.HMine)!.Val2);
        env.Run(() => StatusChange.End(env.Map, early, RebellionSc.HMine));
        env.Advance(5100);
        Assert.False(mob.Sc.Has(RebellionSc.HMine));
        var floor = Assert.Single(env.Run(() => env.Map.Units.OfType<FloorItem>().ToList()));
        Assert.Equal(7664, floor.Item.NameId); // Shooting_Mine
        Assert.True(Math.Abs(floor.X - 12) <= 1 && Math.Abs(floor.Y - 10) <= 1);
    }

    // skill_unit_onplace_timer UNT_DIMENSIONDOOR (skill.cpp:7367-7372): with mob_warp&8 a monster on the door is warped to
    // a random cell (unit_warp); without it (the default) it stays.
    [Fact]
    public void DimensionDoorWarpsMonstersOnlyWithMobWarpEight()
    {
        foreach (var mobWarp in new[] { 0, 8 })
        {
            var battle = BattleConfig.Load(TestData.Paths);
            Assert.True(battle.Set("mob_warp", mobWarp.ToString()));
            var src = SkillData_.Data();
            var data = new GameData
            {
                Items = src.Items, Maps = src.Maps, Jobs = src.Jobs, Refine = src.Refine, Battle = battle, Status = src.Status,
                AttrFix = src.AttrFix, SizeFix = src.SizeFix, StatPoints = src.StatPoints, LevelPenalty = src.LevelPenalty, Mobs = src.Mobs,
                Skills = src.Skills, SkillTree = src.SkillTree, StatusChanges = src.StatusChanges,
            };
            var clock = new ManualClock(10_000);
            var map = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()), clock) { Data = data, Random = new SeededRandom(5) };
            var client = new FakeClient();
            var row = new CharacterRow { CharId = 777_001 + mobWarp, AccountId = 2_777_001 + mobWarp, Name = "D" + mobWarp, Class = 4018, BaseLevel = 99, JobLevel = 50, LastMap = "test", LastX = 5, LastY = 5 };
            var p = new Player(client, row.AccountId, 0, row);
            p.Status = data.Status.Calc(p);
            var poring = data.Mobs.Get("PORING")!;
            var mob = new Mob(130_000_020 + mobWarp, poring, null, poring.Name, -1, 20, 20) { };
            map.Actor.Post(() => { map.Add(p); Spawner.Spawn(map, mob); SkillUnits.Place(map, p, ShadowChaserSkills.SC_DIMENSIONDOOR, 1, 20, 20, clock.NowMs); });
            map.Actor.Pump();
            for (var i = 0; i < 10; i++)
            {
                clock.Advance(100);
                map.Actor.Pump();
            }
            if (mobWarp == 0) Assert.Equal((20, 20), (mob.X, mob.Y));
            else Assert.NotEqual((20, 20), (mob.X, mob.Y));
        }
    }

    // clif_callpartner (clif.cpp:9452-9469) from skill_castend_id (skill.cpp:4932): ZC_COUPLENAME with the partner's
    // name to the area, empty when the partner is not online.
    [Fact]
    public void CallPartnerShowsThePartnersName()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var p = env.AddPlayer(10, 10, 4, out var client);
        var partner = env.AddPlayer(30, 30, 4, out _);
        p.Character.PartnerId = partner.CharId;
        p.SkillState.ItemSkills[WeddingSkills.WE_CALLPARTNER] = 1;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, WeddingSkills.WE_CALLPARTNER, 1, p.Id)));
        env.Advance(3000);
        var name = Assert.Single(client.Of<ZcCouplename>());
        Assert.Equal(partner.Character.Name, System.Text.Encoding.Latin1.GetString(name.Name).TrimEnd('\0'));

        p.Character.PartnerId = 999_999; // not online
        client.Clear();
        env.Advance(10_000);
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, WeddingSkills.WE_CALLPARTNER, 1, p.Id)));
        env.Advance(3000);
        Assert.Equal("", System.Text.Encoding.Latin1.GetString(Assert.Single(client.Of<ZcCouplename>()).Name).TrimEnd('\0'));
    }
    // battle_check_coma (battle.cpp:6920-6942) from battle_damage (335-336): with a 100% bComaRace the hit leaves the
    // target at 1 HP; battle_fix_damage (attack type 0 here) never checks it. Provoke checks it with BF_MISC
    // (provoke.cpp:43-45), and SC_COMA drops the target to 1 HP (status.cpp:11483-11486).
    [Fact]
    public void ComaBonusesDropTheTargetToOneHp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 1, baseLv: 50);
        var mob = env.AddMob("GOLEM", 11, 10);
        var other = env.AddMob("GOLEM", 12, 10);
        var provoked = env.AddMob("GOLEM", 10, 12);
        p.Status.Bonus.ComaRace[BonusDims.RcAll] = 10000;
        p.Status.Bonus.BonusComa = true;
        env.Run(() => Combat.BattleDamage(env.Map, p, mob, 10, 1, DamageLevel.Def, env.Clock.NowMs, attackType: (int)BattleFlagType.Weapon));
        Assert.Equal(1, mob.Hp);
        env.Run(() => Combat.BattleDamage(env.Map, p, other, 10, 1, DamageLevel.Def, env.Clock.NowMs));
        Assert.Equal(other.MaxHp - 10, other.Hp);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, provoked, SkillIds.SM_PROVOKE, 10, env.Clock.NowMs, 0));
        Assert.Equal(1, provoked.Hp);
    }

    // skill_counter_additional_effect (skill.cpp:1750-1757): Soul Drain on a targeted magic kill stands a sitting caster up.
    [Fact]
    public void SoulDrainStandsTheCasterUp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4010, baseLv: 99);
        p.SkillState.ItemSkills[HighWizardSkills.HW_SOULDRAIN] = 10; // granted, not learned (the tree needs its prerequisites)
        var mob = env.AddMob("PORING", 11, 10);
        Assert.Equal(10, SkillTree.Check(p, HighWizardSkills.HW_SOULDRAIN));
        env.Run(() => Sitting.SetSit(env.Map, p));
        Assert.True(Sitting.IsSitting(p));
        env.Run(() =>
        {
            Combat.StatusDamage(env.Map, p, mob, mob.Hp, 0);
            Assert.True(mob.IsDead);
            HighWizardSkills.SoulDrain(env.Map, p, mob, SkillIds.MG_COLDBOLT, (int)BattleFlagType.Magic);
        });
        Assert.False(Sitting.IsSitting(p));
    }
    // teleport.cpp:9-17: Teleport levels 1 and 2 answer NOTIFY_MAPINFO_CANT_TP on a MF_NOTELEPORT map, and msg 365 in a
    // duel unless duel_allow_teleport (default no); without either the menu opens.
    [Fact]
    public void TeleportStopsOnNoTeleportMapsAndInDuels()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var p = env.AddPlayer(10, 10, 4, out var client);
        var teleport = SkillImpls.Get(SkillIds.AL_TELEPORT)!;
        env.World.MapFlags.Values[("test", MapFlags.NoTeleport)] = 1;
        env.Run(() => teleport.CastEndNoDamageId(env.Map, p, p, 2, env.World.Clock.NowMs, 0));
        Assert.Contains(client.Of<ZcNotifyMapinfo>(), m => m.Type == WarpMenu.CantTp);
        Assert.Empty(client.Of<ZcWarplist>());
        env.World.MapFlags.Values[("test", MapFlags.NoTeleport)] = 0;
        var did = env.Run(() => env.World.Duels.Create(p, 2));
        Assert.NotEqual(0, PvpState.Of(p).DuelGroup);
        client.Clear();
        env.Run(() => teleport.CastEndNoDamageId(env.Map, p, p, 2, env.World.Clock.NowMs, 0));
        Assert.Single(client.Of<ZcNotifyPlayerchat>());
        Assert.Empty(client.Of<ZcWarplist>());
        env.Run(() => env.World.Duels.Leave(did, p));
        env.Run(() => teleport.CastEndNoDamageId(env.Map, p, p, 2, env.World.Clock.NowMs, 0));
        Assert.NotEmpty(client.Of<ZcWarplist>());
    }
}
