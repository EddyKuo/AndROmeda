// rules47a: the pc_cant_act / pc_cant_act2 checks of the skill packets. Expected behaviour follows rathena (commit 1c33058),
// GPL-3.0: clif.cpp:12915-12919 (clif_parse_skill_toid: pc_cant_act2 or a chat room drops the request, a self skill goes
// on with the storage open) and clif.cpp:13167-13171 (clif_parse_UseSkillMap: pc_cant_act clears the menu unless the
// storage is open or the skill is AL_TELEPORT); pc.hpp:1156-1168.
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class Rules47aSkillTests
{
    private const int BlueGemstone = 717;

    /// <summary>As WarpMenuTests: AL_TELEPORT needs AL_RUWACH 1, AL_WARP needs AL_TELEPORT 2.</summary>
    private static Player Acolyte(SkillEnv env, out FakeClient client)
    {
        var p = env.AddPlayer(10, 10, out client, job: 4);
        p.Skills[SkillIds.AL_RUWACH] = 1;
        p.Skills[SkillIds.AL_TELEPORT] = 2;
        p.Character.Sp = 500;
        p.Character.SaveMap = "prontera";
        return p;
    }

    [Fact]
    public void ATargetSkillIsDroppedWhileAWindowIsOpen()
    {
        var env = new SkillEnv();
        var p = Acolyte(env, out var client);
        env.Learn(p, SkillIds.AL_TELEPORT, 2);
        RefineState.Of(p).UiOpen = true; // state.refineui_open: pc_cant_act2
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_TELEPORT, 2, p.Id)));
        env.Advance(1000);
        Assert.Empty(client.Of<ZcWarplist>());
        Assert.Equal(0, p.SkillState.MenuSkillId);

        RefineState.Of(p).UiOpen = false;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_TELEPORT, 2, p.Id)));
        env.Advance(1000);
        Assert.Single(client.Of<ZcWarplist>());
    }

    [Fact]
    public void ASelfSkillGoesOnWithTheStorageOpen()
    {
        var env = new SkillEnv();
        var p = Acolyte(env, out var client);
        env.Learn(p, SkillIds.AL_TELEPORT, 2);
        StorageState.Of(p).Open = true; // pc_cant_act2, but INF_SELF_SKILL with storage_flag goes on (issue 8027)
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_TELEPORT, 2, p.Id)));
        env.Advance(1000);
        Assert.Single(client.Of<ZcWarplist>());
    }

    private static Player WarpCaster(SkillEnv env, out FakeClient client)
    {
        var p = Acolyte(env, out client);
        env.Learn(p, SkillIds.AL_WARP, 4);
        p.SkillState.Memo[0].Map = "geffen";
        p.SkillState.Memo[0].X = 120;
        p.SkillState.Memo[0].Y = 60;
        p.Inventory.Add(new InventoryItem { Index = 2, NameId = BlueGemstone, Amount = 2 });
        Assert.True(env.Run(() => UnitSkill.RequestPos(env.Map, p, SkillIds.AL_WARP, 4, 12, 10)));
        env.Advance(3000);
        Assert.Equal(SkillIds.AL_WARP, p.SkillState.MenuSkillId);
        ((Dictionary<string, Data.MapCells>)env.Data.Maps)["geffen"] = env.Map.Cells;
        return p;
    }

    [Fact]
    public void TheWarpMenuAnswerIsClearedWhileAWindowIsOpen()
    {
        var env = new SkillEnv();
        var p = WarpCaster(env, out _);
        RefineState.Of(p).UiOpen = true;
        env.Run(() => WarpMenu.Select(env.Map, p, SkillIds.AL_WARP, "geffen"));
        Assert.Equal(0, p.SkillState.MenuSkillId); // clif_menuskill_clear
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.AL_WARP);
        Assert.Equal(2, p.Inventory.Single().Amount);
    }

    [Fact]
    public void TheWarpMenuAnswerGoesOnWithTheStorageOpen()
    {
        var env = new SkillEnv();
        var p = WarpCaster(env, out _);
        StorageState.Of(p).Open = true;
        env.Run(() => WarpMenu.Select(env.Map, p, SkillIds.AL_WARP, "geffen"));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.AL_WARP);
        Assert.Equal(1, p.Inventory.Single().Amount);
    }
}
