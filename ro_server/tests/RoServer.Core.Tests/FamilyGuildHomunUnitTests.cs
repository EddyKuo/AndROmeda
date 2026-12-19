using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>
/// The homunculus S ground units (Skills/HomunSkills.cs), the family call units (Skills/WeddingSkills.cs) and the guild
/// auras (Skills/GuildActiveSkills.cs). Expected values follow rathena (commit 1c33058) as cited in those files.
/// </summary>
public sealed class FamilyGuildHomunUnitTests
{
    [Fact]
    public void HomunculusUnitIdsMatchTheDatabase()
    {
        var env = new SkillEnv();
        foreach (var (id, name, unit) in new[]
                 {
                     (HomunSkills.MH_POISON_MIST, "MH_POISON_MIST", HomunSkills.UntPoisonMist),
                     (HomunSkills.MH_LAVA_SLIDE, "MH_LAVA_SLIDE", HomunSkills.UntLavaSlide),
                     (HomunSkills.MH_VOLCANIC_ASH, "MH_VOLCANIC_ASH", HomunSkills.UntVolcanicAsh),
                 })
        {
            Assert.Equal(id, env.Data.Skills.IdOf(name));
            Assert.Equal(unit, env.Data.Skills.Get(id)!.UnitId);
        }
        Assert.Equal(HomunSkills.MH_BLAST_FORGE, env.Data.Skills.IdOf("MH_BLAST_FORGE"));
        Assert.Equal(HomunSkills.ScAsh, env.Data.StatusChanges.IdOf("ASH"));
        Assert.Equal(HomunSkills.ScPoisonMist, env.Data.StatusChanges.IdOf("POISON_MIST"));
    }

    [Fact]
    public void HomunculusRatios()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 11, 10);
        var side = Combat.Side(mob);
        int Ratio(int id, int lv)
        {
            var r = 100;
            SkillImpls.Get(id)!.CalculateSkillRatio(side, side, lv, ref r, 0);
            return r;
        }
        Assert.Equal(100 - 100 + 50 * 3, Ratio(HomunSkills.MH_LAVA_SLIDE, 3));
        Assert.Equal(100 - 100 + 200 * 2 * side.Level / 100 + side.Status.Dex, Ratio(HomunSkills.MH_POISON_MIST, 2));
        Assert.Equal(100 - 100 + 70 * 4 * side.Level / 100 + side.Status.Str, Ratio(HomunSkills.MH_BLAST_FORGE, 4));
    }

    [Fact]
    public void VolcanicAshHalvesTheHitOfAnEnemy()
    {
        var env = new SkillEnv();
        var caster = env.AddMob("ORK_WARRIOR", 30, 30);
        var p = env.AddPlayer(10, 10, out _);
        p.Character.MaxHp = p.Character.Hp = 50000;
        var hit = Combat.StatusOf(p).Hit;
        env.Run(() => SkillUnits.Place(env.Map, caster, HomunSkills.MH_VOLCANIC_ASH, 1, 10, 10, env.Clock.NowMs));
        env.Advance(500);
        Assert.NotNull(p.Sc.Get(HomunSkills.ScAsh));
        // val2 50: hit -50% (status.cpp:7577-7578); flee only drops for water (val4, 7701-7702)
        Assert.Equal(hit - hit * 50 / 100, Combat.StatusOf(p).Hit);
    }

    [Fact]
    public void WeddingIdsMatchTheDatabase()
    {
        var env = new SkillEnv();
        Assert.Equal(WeddingSkills.WE_CALLPARTNER, env.Data.Skills.IdOf("WE_CALLPARTNER"));
        Assert.Equal(WeddingSkills.WE_CALLPARENT, env.Data.Skills.IdOf("WE_CALLPARENT"));
        Assert.Equal(WeddingSkills.WE_CALLBABY, env.Data.Skills.IdOf("WE_CALLBABY"));
        foreach (var id in new[] { WeddingSkills.WE_CALLPARTNER, WeddingSkills.WE_CALLPARENT, WeddingSkills.WE_CALLBABY })
            Assert.Equal(WeddingSkills.UntCallFamily, env.Data.Skills.Get(id)!.UnitId);
    }

    [Fact]
    public void CallParentKeepsBothParentsAndTheUnitGoesWhenItExpires()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        p.Character.Father = 501;
        p.Character.Mother = 502;
        env.Run(() => SkillImpls.Get(WeddingSkills.WE_CALLPARENT)!.CastEndPos2(env.Map, p, 12, 12, 1, env.Clock.NowMs, 0));
        var g = Assert.Single(SkillUnits.Groups(env.Map), g => g.UnitId == WeddingSkills.UntCallFamily);
        Assert.Equal((501, 502), (g.Val1, g.Val2));
        env.Advance(env.Data.Skills.Get(WeddingSkills.WE_CALLPARENT)!.GetTime(1) + 500);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.UnitId == WeddingSkills.UntCallFamily);
    }

    [Fact]
    public void GuildAuraIdsMatchTheDatabase()
    {
        var env = new SkillEnv();
        foreach (var (id, name, unit, sc, scName) in new[]
                 {
                     (GuildActiveSkills.GD_LEADERSHIP, "GD_LEADERSHIP", GuildActiveSkills.UntGdLeadership, GuildActiveSkills.ScLeadership, "LEADERSHIP"),
                     (GuildActiveSkills.GD_GLORYWOUNDS, "GD_GLORYWOUNDS", GuildActiveSkills.UntGdGlorywounds, GuildActiveSkills.ScGlorywounds, "GLORYWOUNDS"),
                     (GuildActiveSkills.GD_SOULCOLD, "GD_SOULCOLD", GuildActiveSkills.UntGdSoulcold, GuildActiveSkills.ScSoulcold, "SOULCOLD"),
                     (GuildActiveSkills.GD_HAWKEYES, "GD_HAWKEYES", GuildActiveSkills.UntGdHawkeyes, GuildActiveSkills.ScHawkeyes, "HAWKEYES"),
                 })
        {
            Assert.Equal(id, env.Data.Skills.IdOf(name));
            Assert.Equal(unit, env.Data.Skills.Get(id)!.UnitId);
            Assert.Equal(sc, env.Data.StatusChanges.IdOf(scName));
            Assert.Equal(sc, env.Data.Skills.Get(id)!.Sc);
        }
    }

    [Fact]
    public void AuraGivesGuildMatesTheStatusUntilTheyLeaveIt()
    {
        var env = new SkillEnv();
        var master = env.AddPlayer(10, 10, out _);
        var mate = env.AddPlayer(11, 10, out _);
        var other = env.AddPlayer(10, 11, out _);
        master.Character.GuildId = mate.Character.GuildId = 7;
        other.Character.GuildId = 8;
        var str = Combat.StatusOf(mate).Str;
        env.Run(() =>
        {
            var g = SkillUnits.Place(env.Map, master, GuildActiveSkills.GD_LEADERSHIP, 1, 10, 10, env.Clock.NowMs)!;
            StatusChange.Start(env.Map, null, master, GuildActiveSkills.ScLeadership, 10000, 1, 0, 0, g.GroupId, StatusChange.Infinite);
        });
        env.Advance(300);
        Assert.Equal(0, mate.Sc.Get(GuildActiveSkills.ScLeadership)!.Val4);
        Assert.Null(other.Sc.Get(GuildActiveSkills.ScLeadership));
        Assert.Equal(str + 1, Combat.StatusOf(mate).Str); // status_calc_str +val1
        // a member's copy cannot replace the master's (status.cpp:10788-10794)
        Assert.False(GuildActiveSkills.CanStart(master, GuildActiveSkills.ScLeadership, 0));
        Assert.True(GuildActiveSkills.CanStart(mate, GuildActiveSkills.ScLeadership, 0));
        // off the aura (Layout 2: 5x5 around the master) the member's status ends
        env.Run(() => env.Map.Relocate(mate, 20, 20));
        env.Advance(300);
        Assert.Null(mate.Sc.Get(GuildActiveSkills.ScLeadership));
        // the master's status ending takes the unit with it (status.cpp:13758-13767)
        env.Run(() => StatusChange.End(env.Map, master, GuildActiveSkills.ScLeadership));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == GuildActiveSkills.GD_LEADERSHIP);
    }

    // map_moveblock's Guild Aura Moving (map.cpp:618-627) into skill_unit_move_unit_group (skill.cpp:12663-12753): the
    // cells move in the master's own step, a guild mate the aura now reaches gets the status at once (skill_unit_effect
    // flag 1), and a player who loses sight of a moved cell gets ZC_SKILL_DISAPPEAR (clif_outsight has no aura check).
    // Before order46 the cells followed on the next 100 ms unit timer and nothing was sent.
    [Fact]
    public void TheAuraMovesWithTheMasterInHisStep()
    {
        var env = new SkillEnv();
        var master = env.AddPlayer(25, 20, out _);
        var mate = env.AddPlayer(28, 20, out _); // one column east of the 5x5
        var viewer = env.AddPlayer(10, 20, out var vc); // sees column 23, not column 28
        master.Character.GuildId = mate.Character.GuildId = 7;
        typeof(RoServer.Core.Social.GuildSession).GetProperty("MasterFlag")!.SetValue(master.GuildState, true); // internal set (guild_request_info sets it)
        SkillUnitGroup g = null!;
        env.Run(() =>
        {
            g = SkillUnits.Place(env.Map, master, GuildActiveSkills.GD_LEADERSHIP, 1, 25, 20, env.Clock.NowMs)!;
            StatusChange.Start(env.Map, null, master, GuildActiveSkills.ScLeadership, 10000, 1, 0, 0, g.GroupId, StatusChange.Infinite);
        });
        env.Advance(300);
        Assert.Null(mate.Sc.Get(GuildActiveSkills.ScLeadership));
        var west = g.Units.Where(u => u.X == 23).Select(u => (uint)u.Id).ToHashSet();
        Assert.Equal(5, west.Count);
        vc.Clear();
        env.Run(() =>
        {
            env.Map.MoveBlock(master, 26, 20);
            // no unit timer has run yet
            Assert.Equal(0, mate.Sc.Get(GuildActiveSkills.ScLeadership)!.Val4);
        });
        Assert.Equal(Enumerable.Range(24, 5), g.Units.Select(u => u.X).Distinct().Order());
        // m_flag 1: column 23 takes the place column 27 would have moved to (28)
        Assert.All(g.Units.Where(u => west.Contains((uint)u.Id)), u => Assert.Equal(28, u.X));
        Assert.Equal(west, vc.Of<RoServer.Protocol.ZcSkillDisappear>().Select(d => d.Gid).ToHashSet());
        Assert.Empty(vc.Of<RoServer.Protocol.ZcSkillEntry>()); // auras are not shown
        // stepping back leaves the mate off the aura: skill_unit_onleft ends the member's copy at once
        env.Run(() =>
        {
            env.Map.MoveBlock(master, 25, 20);
            Assert.Null(mate.Sc.Get(GuildActiveSkills.ScLeadership));
        });
    }
}

