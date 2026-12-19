// PC_PERM_SKILL_UNCONDITIONAL comes from the player's group in conf/groups.yml, not from "group 99"
// (rathena src/map/pc_groups.cpp:361-370, conf/groups.yml:227-244, commit 1c33058). rathena's Admin group 99 has
// skill_unconditional: false, so the skill sweep's GM accounts pay SP and items there; ro_server let them pay nothing,
// and AG_ENERGY_CONVERSION (energyconversion.cpp:15-19) failed on full SP although rathena had taken its 10 SP first
// (skill.cpp:5017 skill_consume_requirement before skill_castend_nodamage_id).
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class SkillUnconditionalTests
{
    private static int _nextAid = 2_795_000;

    /// <summary>SkillEnv with conf/groups.yml loaded on its map.</summary>
    private static SkillEnv WithGroups()
    {
        var env = new SkillEnv();
        var d = env.Data;
        env.Map.Data = new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
            AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
            Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, Produce = d.Produce, Abra = d.Abra,
            Spellbook = d.Spellbook, ItemGroups = d.ItemGroups, CreateArrow = d.CreateArrow,
            Groups = PlayerGroupDb.Load(TestData.Paths),
        };
        return env;
    }

    private static Player ArchMage(SkillEnv env, int groupId, out FakeClient client)
    {
        var aid = Interlocked.Increment(ref _nextAid);
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = aid - 2_000_000, AccountId = aid, Name = "U" + aid, Class = 4255, BaseLevel = 200, JobLevel = 1,
            LastMap = "test", LastX = 10, LastY = 10, Str = 1, Agi = 1, Vit = 1, Int = 120, Dex = 120, Luk = 1,
            SaveMap = "test", SaveX = 10, SaveY = 10,
        };
        var p = new Player(client, aid, groupId, row);
        // player_skillup_limit: the Arch Mage tree shows once the earlier trees' points are spent
        p.Skills[SkillIds.NV_BASIC] = 9;
        string[] trees = ["MG_", "WZ_", "HW_", "WL_", "AG_"];
        foreach (var s in env.Data.Skills.All.Where(s => trees.Any(t => s.Name.StartsWith(t, StringComparison.Ordinal))))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => env.Map.Add(p));
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.Hp = p.Character.MaxHp;
        p.Character.Sp = p.Character.MaxSp; // full SP, as after the sweep's @heal
        p.Character.Ap = 200; // ApCost 5 at level 5 (db/re/skill_db.yml AG_ENERGY_CONVERSION), the sweep's @healap
        return p;
    }

    [Fact]
    public void AdminGroupHasNoSkillUnconditional()
    {
        var env = WithGroups();
        Assert.True(env.Map.Data!.Groups.Loaded);
        var admin = ArchMage(env, 99, out _);
        Assert.False(UnitSkill.SkillUnconditional(env.Map, admin)); // groups.yml Admin: skill_unconditional: false
        // Without a groups.yml the old rule stays (unit tests on an empty GameData).
        Assert.True(UnitSkill.SkillUnconditional(null, admin));
    }

    [Fact]
    public void AdminPaysTheSpSoEnergyConversionWorksFromFullSp()
    {
        var env = WithGroups();
        var p = ArchMage(env, 99, out var client);
        env.Advance(5000);
        client.Clear();
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, ArchMageSkills.AG_ENERGY_CONVERSION, 5, p.Id)));
        env.Advance(5000);
        Assert.DoesNotContain(client.Of<ZcAckTouseskill>(), a => a.SkillId == ArchMageSkills.AG_ENERGY_CONVERSION);
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == ArchMageSkills.AG_ENERGY_CONVERSION);
        Assert.Equal(195, p.Character.Ap); // paid like any player
    }
}
