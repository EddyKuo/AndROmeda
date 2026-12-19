// SC_NOCHAT, the manner system (Core/Status/Manner.cs). Expected values follow rathena (commit 1c33058), GPL-3.0:
// status.cpp:11138-11147 (tick 60000, val1 = manner_system, clif_changemanner), status.cpp:14516-14526 (manner + 1 a
// minute), status.cpp:13658-13664 (a timed end clears a still negative manner), status.cpp:2199 (MANNER_NOSKILL),
// status.cpp:5747-5813 and clif.cpp:12054 (MANNER_NOITEM: no pickup, drop or use). Live batch 44 (emu).
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class MannerTests
{
    private static (SkillEnv Env, Player P, FakeClient C, FakeClient O) Muted(int manner)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var c, job: 1); // a Swordman
        var other = env.AddPlayer(11, 10, out var o);
        p.Character.Manner = (short)manner;
        env.Learn(p, SkillIds.SM_ENDURE, 1);
        c.Clear();
        o.Clear();
        env.Run(() => Manner.OnLogin(env.Map, p));
        return (env, p, c, o);
    }

    [Fact]
    public void ANegativeMannerStartsSc_NochatWithTheMannerSystemBits()
    {
        var (_, p, c, o) = Muted(-2);
        Assert.Equal(15, Manner.Flags(p)); // manner_system default: NOCHAT | NOSKILL | NOCOMMAND | NOITEM
        Assert.True(Manner.Blocks(p, Manner.NoChat | Manner.NoCommand));
        Assert.False(Manner.Blocks(p, Manner.NoRoom));
        Assert.Contains(c.Of<ZcParChange>(), x => x is { VarId: 4, Count: -2 }); // clif_updatestatus(SP_MANNER)
        Assert.Contains(o.Of<ZcParChangeUser>(), x => x.Gid == (uint)p.Id && x.Type == 4 && (int)x.Value == -2); // clif_changemanner
        Assert.Empty(c.Of<ZcParChangeUser>()); // AREA_WOS

        var (_, q, qc, _) = Muted(0);
        Assert.Equal(0, Manner.Flags(q)); // manner 0: nothing starts
        Assert.Empty(qc.Of<ZcParChange>());
    }

    [Fact]
    public void TheMannerGoesUpEveryMinuteAndTheMuteEndsAtZero()
    {
        var (env, p, c, _) = Muted(-2);
        env.Advance(59_000);
        Assert.Equal(-2, p.Character.Manner);
        env.Advance(1_000);
        Assert.Equal(-1, p.Character.Manner);
        Assert.Contains(c.Of<ZcParChange>(), x => x is { VarId: 4, Count: -1 });
        env.Advance(60_000);
        Assert.Equal(0, p.Character.Manner);
        Assert.Equal(0, Manner.Flags(p)); // manner >= 0: status_change_end
        env.Advance(120_000);
        Assert.Equal(0, p.Character.Manner);
    }

    [Fact]
    public void MannerNoSkillAndNoItemBlockSkillsAndItems()
    {
        var (env, p, _, _) = Muted(-5);
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, SkillIds.SM_ENDURE, 1)));
        p.Inventory.Add(new InventoryItem { Index = 5, NameId = 501, Amount = 3 });
        Assert.True(env.Run(() => ItemUse.CantConsume(env.Map, p)));
        Assert.False(env.Run(() => FloorItems.Drop(p, env.Data, 5, 1)));
        Assert.Equal(3, p.Inventory.Single(i => i.Index == 5).Amount);

        env.Run(() => StatusChange.End(env.Map, p, Sc.NoChat)); // a GM's @unmute style end: nothing blocks any more
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, SkillIds.SM_ENDURE, 1)));
        Assert.False(env.Run(() => ItemUse.CantConsume(env.Map, p)));
    }
}
