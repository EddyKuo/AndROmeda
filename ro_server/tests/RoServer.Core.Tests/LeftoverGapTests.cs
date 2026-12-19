// Leftover ro_server gaps from docs/9-archive/93-logs/934-ro-server-handoff-2026-12-12.md (the 2026-12-14 round).
// Expected behaviour from rathena (commit 1c33058), cited per test.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Tests.Pets;
using RoServer.Core.World;
using RoServer.Core.Units;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

public sealed class LeftoverGapTests
{
    private static Player Learned(SkillEnv env, int job, out FakeClient client, params string[] prefixes)
    {
        var p = env.AddPlayer(10, 10, out client, job: (short)job, baseLv: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => prefixes.Any(x => s.Name.StartsWith(x, StringComparison.Ordinal))))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        p.Character.Sp = p.Character.MaxSp = 2000;
        return p;
    }

    // The sweep cast NC_FLAMELAUNCHER right after PA_GOSPEL and @jobchange: the self Gospel stayed and blocked every skill
    // (status.cpp:2117). pc_jobchange ends the old tree's statuses (pc.cpp:10903-10905, StatusDatabase::changeSkillTree
    // status.cpp:1103-1119) and always takes the Mado Gear off (pc.cpp:11031-11032).
    [Fact]
    public void JobChangeEndsTheOldTreesGospelSoFlameLauncherCasts()
    {
        var env = new SkillEnv();
        var p = Learned(env, 4015 /* Paladin */, out var client, "PA_", "CR_", "SM_", "KN_");
        env.Run(() => Status.StatusChange.ScStart4(env.Map, p, p, PaladinSc.Gospel, 100, 10, 0, 0, SkillFlag.BctSelf, 60_000));
        Assert.True(p.Sc.Has(PaladinSc.Gospel));
        p.Character.Option |= UnitOption.OptionMadogear;
        Assert.True(env.Run(() => SkillTree.JobChange(env.Map, p, env.Data, 4058, -1)));
        Assert.False(p.Sc.Has(PaladinSc.Gospel));
        Assert.Equal(0, p.Character.Option & UnitOption.OptionMadogear);

        // Since live batch 47 only the skills the tree shows count toward the next tree (pc_calc_skillpoint), so the Mechanic
        // also learns the Merchant and Blacksmith skills, and each tree build reaches one job further (Merchant,
        // Blacksmith, Mechanic) like rAthena's repeated status_calc_pc.
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("NC_", StringComparison.Ordinal)
            || s.Name.StartsWith("MC_", StringComparison.Ordinal) || s.Name.StartsWith("BS_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        for (var i = 0; i < 3; i++) env.Run(() => SkillTree.Calc(p, env.Data));
        env.Run(() => ScriptUnits.SetOption(p, env.Data, p.Character.Option | UnitOption.OptionMadogear));
        p.Inventory.Add(new Items.InventoryItem { Index = 0, NameId = 2139 /* Flame_Thrower */, Amount = 1, Identify = true });
        p.Inventory.Add(new Items.InventoryItem { Index = 1, NameId = 6146 /* Magic_Gear_Fuel */, Amount = 3, Identify = true });
        var mob = env.AddMob("PORING", 13, 10);
        env.Advance(5000);
        client.Clear();
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, MechanicSkills.NC_FLAMELAUNCHER, 3, mob.Id)));
        env.Advance(3000);
        Assert.Contains(client.Of<ZcNotifySkill>(), s => s.SkillId == MechanicSkills.NC_FLAMELAUNCHER);
    }

    /// <summary>A map in a GameWorld (map flags, parties) with the skill data.</summary>
    internal sealed class WorldEnv
    {
        private static int _nextAid = 2_790_000;

        public WorldEnv()
        {
            Data = SkillData_.Data(new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) });
            World = new GameWorld(Data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
            Map = World.Map("test")!;
            Map.Random = new SeededRandom(3);
            Map.Actor.Pump();
        }

        public GameData Data { get; }
        public GameWorld World { get; }
        public MapInstance Map { get; }

        public T Run<T>(Func<T> f)
        {
            T r = default!;
            Map.Actor.Post(() => { r = f(); });
            Map.Actor.Pump();
            return r;
        }

        public void Run(Action a) => Run(() => { a(); return 0; });

        public void Advance(long ms)
        {
            var clock = (ManualClock)World.Clock;
            var until = clock.NowMs + ms;
            while (Map.Actor.NextDue is { } due && due <= until)
            {
                if (due > clock.NowMs) clock.Advance(due - clock.NowMs);
                Map.Actor.Pump();
            }
            if (until > clock.NowMs) clock.Advance(until - clock.NowMs);
            Map.Actor.Pump();
        }

        public Player AddPlayer(int x, int y, short job, out FakeClient client, params string[] prefixes)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            client = new FakeClient();
            var row = new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = "L" + aid, Class = job, BaseLevel = 99, JobLevel = 50,
                LastMap = "test", LastX = (short)x, LastY = (short)y, InventorySlots = 100, Str = 1, Agi = 1, Vit = 1, Int = 1, Dex = 99, Luk = 1,
            };
            var p = new Player(client, aid, 0, row);
            p.Skills[SkillIds.NV_BASIC] = 9;
            foreach (var s in Data.Skills.All.Where(s => prefixes.Any(x => s.Name.StartsWith(x, StringComparison.Ordinal))))
                p.Skills[s.Id] = s.MaxLevel;
            SkillTree.Calc(p, Data);
            p.Status = Data.Status.Calc(p);
            row.MaxHp = row.Hp = p.Status.MaxHp;
            row.MaxSp = row.Sp = p.Status.MaxSp = 2000;
            Assert.True(World.TryAddOnline(p));
            Run(() => Map.Add(p));
            return p;
        }
    }

    // The sweep's SP_SOULDIVISION on a #killable party mate on a @pvpon map: battle.cpp:8014-8017 makes the killable player
    // everybody's enemy (strip_enemy = 0), so skill_castend_id's BCT_ENEMY check for an attack skill passes
    // (skill.cpp: inf & INF_ATTACK_SKILL -> battle_check_target), and souldivision.cpp:16-27 starts the status on the player.
    [Fact]
    public void SoulDivisionLandsOnAKillablePartyMateOnAVersusMap()
    {
        var env = new WorldEnv();
        var sr = env.AddPlayer(10, 10, 4240 /* Soul Reaper */, out var client, "SP_", "SL_");
        var ally = env.AddPlayer(12, 10, 4 /* Acolyte */, out _);
        sr.Character.PartyId = ally.Character.PartyId = 77;
        env.World.MapFlags.Values[("test", MapFlags.Pvp)] = 1;
        ally.Killable = true;
        env.Run(() => SoulBalls.Add(env.Map, sr, 5));
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, sr, SoulReaperSkills.SP_SOULDIVISION, 1, ally.Id)));
        env.Advance(3000);
        Assert.DoesNotContain(client.Of<ZcAckTouseskill>(), a => a.SkillId == SoulReaperSkills.SP_SOULDIVISION);
        Assert.True(ally.Sc.Has(env.Data.Skills.Get(SoulReaperSkills.SP_SOULDIVISION)!.Sc));
    }

    // skill.cpp:853-863 with db/re/skill_nocast_db.txt:43 (2299,1): Manhole is refused on a normal map with
    // MSI_IMPOSSIBLE_SKILL_AREA in cyan and nothing else; on a PvP map that check passes. Found by the M6-3 Shadow
    // Chaser comparison (rAthena answered ZC_MSG_COLOR 1334, ro_server placed the unit).
    [Fact]
    public void ManholeIsRefusedOutsideVersusMaps()
    {
        var env = new WorldEnv();
        var sc = env.AddPlayer(10, 10, 4072 /* Shadow Chaser */, out var client, "SC_");
        sc.Skills.Remove(ShadowChaserSkills.SC_MANHOLE);
        sc.SkillState.Temporary[ShadowChaserSkills.SC_MANHOLE] = 3; // this env's tree leaves it out; a granted level counts
        Assert.Equal(1, env.Data.Skills.Get(ShadowChaserSkills.SC_MANHOLE)!.NoCast);
        Assert.Equal(3, SkillTree.Check(sc, ShadowChaserSkills.SC_MANHOLE));
        Assert.False(env.Run(() => UnitSkill.RequestPos(env.Map, sc, ShadowChaserSkills.SC_MANHOLE, 3, 12, 10)));
        Assert.Contains(client.Of<ZcMsgColor>(), m => m.MsgId == 1334 && m.Color == 0xFFFF00);
        Assert.DoesNotContain(client.Of<ZcUseskillAck>(), a => a.SkillId == ShadowChaserSkills.SC_MANHOLE);
        client.Clear();
        env.World.MapFlags.Values[("test", MapFlags.Pvp)] = 1;
        env.Run(() => UnitSkill.RequestPos(env.Map, sc, ShadowChaserSkills.SC_MANHOLE, 3, 12, 10));
        Assert.DoesNotContain(client.Of<ZcMsgColor>(), m => m.MsgId == 1334);
    }

    // skill_unitsetting: on a versus map, a player's traps, Quagmire and Demonstration hit everyone with the default
    // gvg_traps_target_all BL_PC (skill.cpp:5836-5876, battle.cpp:8273); RL_B_TRAP keeps its target
    [Fact]
    public void TrapsTargetEveryoneOnAVersusMap()
    {
        var env = new WorldEnv();
        var ra = env.AddPlayer(10, 10, 4056 /* Ranger */, out _, "RA_");
        var before = env.Run(() => SkillUnits.Place(env.Map, ra, RangerSkills.RA_ELECTRICSHOCKER, 1, 12, 12, env.Map.Now))!;
        Assert.Equal(SkillFlag.BctEnemy, before.Target);
        env.World.MapFlags.Values[("test", MapFlags.Pvp)] = 1;
        var after = env.Run(() => SkillUnits.Place(env.Map, ra, RangerSkills.RA_ELECTRICSHOCKER, 1, 14, 14, env.Map.Now))!;
        Assert.Equal(SkillFlag.BctAll, after.Target);
        var quag = env.Run(() => SkillUnits.Place(env.Map, ra, SkillIds.WZ_QUAGMIRE, 1, 16, 16, env.Map.Now))!;
        Assert.Equal(SkillFlag.BctAll, quag.Target);
        var bind = env.Run(() => SkillUnits.Place(env.Map, ra, RebellionSkills.RL_B_TRAP, 1, 18, 18, env.Map.Now))!;
        Assert.Equal(SkillUnits.TargetFlag(env.Data.Skills.Get(RebellionSkills.RL_B_TRAP)!), bind.Target);
    }

    // bSPVanishRaceRate: battle_vellum_damage's SP branch makes the normal attack's damage that % of the target's max SP,
    // shown with IsSPDamage (clif.cpp:5285) and only zapping SP (battle.cpp:6962-6974, 323-325)
    [Fact]
    public void SpVanishRaceRateDealsSpDamage()
    {
        var env = new SkillEnv();
        var sd = env.AddPlayer(10, 10, out var client, baseLv: 99, dex: 99);
        var t = env.AddPlayer(11, 10, out _, baseLv: 99, intStat: 99);
        t.Status = env.Data.Status.Calc(t);
        t.Character.MaxSp = t.Status.MaxSp;
        t.Character.Sp = t.Status.MaxSp;
        var race = Combat.Side(t).Race;
        sd.Status.Bonus.SpVanishRace[race] = (1000, 10);
        var hp = t.Character.Hp;
        var sp = t.Character.Sp;
        long dealt = 0;
        for (var i = 0; i < 20 && dealt == 0; i++)
        {
            client.Clear();
            env.Run(() => Combat.BattleWeaponAttack(env.Map, sd, t, env.Map.Now));
            dealt = client.Of<ZcNotifyAct>().Single().Damage;
            env.Advance(2000);
        }
        var act = client.Of<ZcNotifyAct>().Single();
        Assert.Equal(1, act.IsSpDamage);
        Assert.Equal(t.Status.MaxSp * 10 / 100, act.Damage);
        Assert.Equal(hp, t.Character.Hp);
        Assert.Equal(sp - t.Status.MaxSp * 10 / 100, t.Character.Sp);
        // the HP bonus wins over the SP one (they do not stack)
        sd.Status.Bonus.HpVanishRace[race] = (1000, 5);
        Assert.Equal(ItemVanishHp(t), env.Run(() => ItemVanish.Vellum(env.Map, sd, t, out var isSp) is { } d && !isSp ? d : -1));
    }

    private static long ItemVanishHp(Player t) => (long)t.Status.MaxHp * 5 / 100;

    /// <summary>Runs "combo N" scripts and autobonus "ATK n" scripts the way AutoBonusTests does.</summary>
    private sealed class ComboRunner(Action<Player, ItemData, uint>? onCombo = null) : IItemScriptRunner
    {
        public List<(string Name, uint Pos)> Combos { get; } = [];
        public int OtherRuns;

        public void Run(ItemScriptCall call)
        {
            if (call.Item.Name.StartsWith("combo ", StringComparison.Ordinal))
            {
                var pos = StatusCalcPort.BonusOf(call.Player).CurrentEquipPos;
                Combos.Add((call.Item.Name, pos));
                onCombo?.Invoke(call.Player, call.Item, pos);
                return;
            }
            if (call.Item.Name != "autobonus") return;
            if (call.Script == "OTHER") { OtherRuns++; return; }
            Assert.True(StatusCalcPort.ApplyModifier(call.Player, SpType.SP_BASE_ATK, [int.Parse(call.Script[4..])], null));
        }
    }

    private const int DragonSlayer = 1166, DragonBreath = 2527; // the first combo of db/re/item_combos.yml

    // ComboDatabase::parseBodyNode sorts the ids; loadingFinished links each item to its combos (itemdb.cpp:3811-3945)
    [Fact]
    public void ItemCombosLoadAndLinkTheirItems()
    {
        var combos = SkillData_.Data().Items.Combos;
        Assert.True(combos.Count > 500);
        var c = Assert.Single(combos.Of(DragonSlayer), x => x.NameIds.SequenceEqual(new[] { DragonSlayer, DragonBreath }));
        Assert.Equal([DragonSlayer, DragonBreath], c.NameIds);
        Assert.Contains(c, combos.Of(DragonBreath));
        Assert.False(string.IsNullOrWhiteSpace(c.Script));
    }

    // status_calc_pc runs the script of every complete combo with current_equip_combo_pos = the positions of its items
    // (status.cpp:4055-4083, pc_checkcombo pc.cpp:11803-11929); with one item off the combo is gone
    [Fact]
    public void ComboScriptRunsWithTheCombosPositions()
    {
        var env = new SkillEnv();
        var r = new ComboRunner();
        env.Data.Status.Scripts = r;
        var p = env.AddPlayer(10, 10, out _, job: 7 /* Knight */, baseLv: 99);
        var sword = new InventoryItem { NameId = DragonSlayer, Amount = 1, Equip = (uint)EquipPos.Arms, Cards = new int[4] };
        var cape = new InventoryItem { NameId = DragonBreath, Amount = 1, Equip = (uint)EquipPos.Garment, Cards = new int[4] };
        p.Inventory.Add(sword);
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.Empty(r.Combos);
        p.Inventory.Add(cape);
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        var combo = env.Data.Items.Combos.Of(DragonSlayer).Single(x => x.NameIds.SequenceEqual(new[] { DragonSlayer, DragonBreath }));
        Assert.Contains(($"combo {combo.Id}", (uint)(EquipPos.Arms | EquipPos.Garment)), r.Combos);
        r.Combos.Clear();
        cape.Equip = 0;
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.Empty(r.Combos);
    }

    // buildin_autobonus in a combo script takes current_equip_combo_pos (script.cpp:10139-10142); the entry stays while all
    // those positions are worn and goes when one of the items comes off (pc_deleteautobonus, pc.cpp:12289-12317)
    [Fact]
    public void ComboAutobonusUsesTheComboPositions()
    {
        var env = new SkillEnv();
        var r = new ComboRunner((pl, _, pos) => AutoBonus.Add(pl, AutoBonusKind.Attack, "ATK 100", 10000, 5000, 0x1, "OTHER", pos));
        env.Data.Status.Scripts = r;
        var p = env.AddPlayer(10, 10, out _, job: 7, baseLv: 99);
        var sword = new InventoryItem { NameId = DragonSlayer, Amount = 1, Equip = (uint)EquipPos.Arms, Cards = new int[4] };
        var cape = new InventoryItem { NameId = DragonBreath, Amount = 1, Equip = (uint)EquipPos.Garment, Cards = new int[4] };
        p.Inventory.Add(sword);
        p.Inventory.Add(cape);
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        var e = Assert.Single(AutoBonus.Entries(p, AutoBonusKind.Attack));
        Assert.Equal((uint)(EquipPos.Arms | EquipPos.Garment), e.Pos);
        env.Run(() => AutoBonus.OnAttack(env.Map, p, 0x1 | 0x10 | 0x200));
        Assert.Equal(1, r.OtherRuns);
        Assert.Equal(100, p.Status.Eatk);
        env.Run(() => AutoBonus.Unequipped(p, (uint)EquipPos.Garment));
        cape.Equip = 0;
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.Empty(AutoBonus.Entries(p, AutoBonusKind.Attack));
        Assert.Equal(0, p.Status.Eatk);
    }

    // petautobonus: kept with the pet, deduplicated by script, triggered on attack, its bonus script in every status
    // calculation while it lasts, and dropped when the pet is freed (pet.cpp:2367-2475, status.cpp:3898-3902,
    // skill.cpp:1883-1897, unit.cpp:4046-4048)
    [Fact]
    public void PetAutobonusTriggersAndEndsWithThePet()
    {
        var env = new PetEnv();
        var r = new ComboRunner();
        env.Data.Status.Scripts = r;
        var p = env.AddPlayer(10, 10, out _);
        var pd = env.Hatch(p);
        Assert.True(AutoBonus.AddPet(pd, AutoBonusKind.Attack, "ATK 100", 10000, 5000, 0x1, "OTHER"));
        Assert.False(AutoBonus.AddPet(pd, AutoBonusKind.Attack, "ATK 100", 500, 9000, 0x2, null)); // same script
        var e = Assert.Single(AutoBonus.PetEntries(pd, AutoBonusKind.Attack));
        Assert.Equal(0x1 | 0x10 | 0x40 | 0x100 | 0x200, e.AtkType);
        env.Run(() => AutoBonus.OnAttack(env.Map, p, 0x2 | 0x40 | 0x100)); // magic: no match
        Assert.Equal(0, p.Status.Eatk);
        env.Run(() => AutoBonus.OnAttack(env.Map, p, 0x1 | 0x10 | 0x200));
        Assert.Equal(1, r.OtherRuns);
        Assert.Equal(100, p.Status.Eatk);
        env.Advance(5000);
        Assert.Equal(0, p.Status.Eatk);
        Assert.Single(AutoBonus.PetEntries(pd, AutoBonusKind.Attack));
        env.Run(() => AutoBonus.FreePet(pd));
        Assert.Empty(AutoBonus.PetEntries(pd, AutoBonusKind.Attack));
    }
}
