// Monster.Template (getmonsterinfo's mob_db read) and World.BattleFlag (battle_get_value), Core/Api/MonsterApiService.cs and WorldApiService.cs;
// World.GetSkillDamageMapFlag (getmapflag MF_SKILL_DAMAGE), Core/Api/WorldApiService.cs.
// Player.CharOfAccount (0.44): map_id2sd(account id) for attachrid / isloggedin / bindatcmd, Core/Api/PlayerApiService.cs.
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class ScriptReadsApiTests : IDisposable
{
    private const int Poring = 1002;
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();
    private static readonly CallContext Sys = new(Caller.System);

    [Fact]
    public void CharOfAccountFindsTheOnlineCharacter()
    {
        var a = _w.AddPlayer("AcctA");
        var b = _w.AddPlayer("AcctB");
        Assert.Equal(a.CharId, _w.Api.Player.CharOfAccount(Sys, a.AccountId).Value);
        Assert.Equal(b.CharId, _w.Api.Player.CharOfAccount(Sys, b.AccountId).Value);
        Assert.Equal(ResultCode.NotFound, _w.Api.Player.CharOfAccount(Sys, 1).Code);
        _w.World.RemoveOnline(b);
        Assert.Equal(ResultCode.NotFound, _w.Api.Player.CharOfAccount(Sys, b.AccountId).Code);
        // a read like Player.Online: any caller
        Assert.True(_w.Api.Player.CharOfAccount(new CallContext(Caller.McpTool(McpLevel.Observe)), a.AccountId).Ok);
    }

    [Fact]
    public void TemplateReadsTheMobDbById()
    {
        var t = _w.Api.Monster.Template(Sys, Poring).Value!;
        var db = _w.World.Data.Mobs.Get(Poring)!;
        Assert.Equal((Poring, db.JapaneseName, db.Level, db.Status.MaxHp, db.BaseExp), (t.Id, t.Name, t.Level, t.MaxHp, t.BaseExp));
        Assert.Equal((db.Race, db.Element, db.ElementLevel, (int)db.Mode), (t.Race, t.Element, t.ElementLevel, t.Mode));
    }

    [Fact]
    public void TemplateFindsAnAegisNameIgnoringCase()
    {
        Assert.Equal(Poring, _w.Api.Monster.Template(Sys, 0, "poring").Value!.Id);
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.Template(Sys, 0, "NO_SUCH_MOB").Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.Template(Sys, 65000).Code);
    }

    [Fact]
    public void BattleFlagReadsTheConfig()
    {
        // a setting no test changes: LookRepairMiscApiTests doubles base_exp_rate for a moment on the shared GameData,
        // and a read between the two reads here saw 200 against 100 (local batch 35, full run 3)
        var bc = _w.World.Data.Battle;
        Assert.True(bc.Has("max_parameter"));
        Assert.Equal(bc["max_parameter"], _w.Api.World.BattleFlag(Sys, "max_parameter").Value);
        Assert.Equal(ResultCode.NotFound, _w.Api.World.BattleFlag(Sys, "no_such_setting").Code);
    }
    [Fact]
    public void SkillDamageMapFlagReadsTheRatesAndRemovingClearsThem()
    {
        // map_getmapflag_sub MF_SKILL_DAMAGE (map.cpp:4705-4718); map_setmapflag_sub false (map.cpp:4963-4965) clears
        // damage_adjust and the single-skill list. The rates come from a 'skill_damage' mapflag line (npc_parse_mapflag).
        var flags = _w.World.MapFlags;
        Assert.Null(RoServer.Core.Battle.SkillDamageAdjust.ParseMapflag(flags, _w.World.Data.Skills, "prontera", "all,3,10,20,30,40", true));
        Assert.Null(RoServer.Core.Battle.SkillDamageAdjust.ParseMapflag(flags, _w.World.Data.Skills, "prontera", "MG_FIREBOLT,BL_PC,50", true));
        Assert.True(_w.Api.World.SetMapFlag(Sys, "prontera", MapFlagIds.SkillDamage, 1).Ok);
        int Get(int type) => _w.Api.World.GetSkillDamageMapFlag(Sys, "prontera", type).Value;
        Assert.Equal((10, 20, 30, 40), (Get(0), Get(1), Get(2), Get(3)));
        Assert.Equal(0x1 | 0x2, Get(5)); // SKILLDMG_CASTER: BL_PC|BL_MOB
        Assert.Equal(1, Get(4)); // SKILLDMG_MAX: the flag
        Assert.Equal(ResultCode.NotFound, _w.Api.World.GetSkillDamageMapFlag(Sys, "nowhere_map", 0).Code);
        Assert.True(_w.Api.World.SetMapFlag(Sys, "prontera", MapFlagIds.SkillDamage, 0).Ok);
        Assert.Equal((0, 0, 0), (Get(0), Get(5), Get(4)));
        Assert.DoesNotContain(flags.SkillDamageBySkill.Keys, k => k.Map == "prontera");
    }
    [Fact]
    public void HasPermissionReadsTheGroupsPermissions()
    {
        // pc_has_permission (pc_groups.cpp:361-370) with conf/groups.yml: group 0 (Player) has no any_warp, group 3
        // (Script Manager) has it, group 99 (Admin) inherits it from Law Enforcement. Since 0.37 (local batch 24).
        const int WarpAnywhere = 10, AllCommands = 15;
        var player = _w.AddPlayer("perm0", group: 0);
        var script = _w.AddPlayer("perm3", group: 3);
        var admin = _w.AddPlayer("perm99", group: 99);
        var npc = TestWorld.Npc(player);
        Assert.False(_w.Api.Player.HasPermission(npc, player.CharId, WarpAnywhere).Value);
        Assert.True(_w.Api.Player.HasPermission(npc, script.CharId, WarpAnywhere).Value);
        Assert.False(_w.Api.Player.HasPermission(npc, script.CharId, AllCommands).Value);
        Assert.True(_w.Api.Player.HasPermission(npc, admin.CharId, WarpAnywhere).Value);
        Assert.True(_w.Api.Player.HasPermission(npc, admin.CharId, AllCommands).Value);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Player.HasPermission(npc, player.CharId, 31).Code); // PC_PERM_MAX
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Player.HasPermission(npc, player.CharId, -1).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Player.HasPermission(npc, 999_999, WarpAnywhere).Code);
    }

    [Fact]
    public void SetPermissionChangesOnlyThatCharactersCopy()
    {
        // permission_add / permission_remove (script.cpp:27775-27795): sd->permissions.set / reset; pc_has_permission
        // (pc.cpp:13170-13172) reads that copy, so the group and other characters of the group keep theirs. Since 0.38
        // (local batch 25).
        const int Trade = 0, WarpAnywhere = 10;
        var a = _w.AddPlayer("permA", group: 0);
        var b = _w.AddPlayer("permB", group: 0);
        var npc = TestWorld.Npc(a);
        Assert.True(_w.Api.Player.SetPermission(npc, a.CharId, WarpAnywhere, true).Ok);
        Assert.True(_w.Api.Player.HasPermission(npc, a.CharId, WarpAnywhere).Value);
        Assert.False(_w.Api.Player.HasPermission(npc, b.CharId, WarpAnywhere).Value);
        Assert.True(_w.Api.Player.HasPermission(npc, a.CharId, Trade).Value); // group 0 has can_trade
        Assert.True(_w.Api.Player.SetPermission(npc, a.CharId, Trade, false).Ok);
        Assert.False(_w.Api.Player.HasPermission(npc, a.CharId, Trade).Value);
        Assert.True(_w.Api.Player.HasPermission(npc, b.CharId, Trade).Value);
        // pc_can_give_items reads the same copy (pc.cpp:1319-1321): can_trade removed, trade_unconditional not there
        var pa = _w.World.OnlineByChar(a.CharId)!;
        Assert.False(pa.CanGiveItems(_w.World.Data.Groups));
        Assert.True(_w.World.OnlineByChar(b.CharId)!.CanGiveItems(_w.World.Data.Groups));
        // add after remove, remove after add
        Assert.True(_w.Api.Player.SetPermission(npc, a.CharId, Trade, true).Ok);
        Assert.True(_w.Api.Player.HasPermission(npc, a.CharId, Trade).Value);
        Assert.True(_w.Api.Player.SetPermission(npc, a.CharId, WarpAnywhere, false).Ok);
        Assert.False(_w.Api.Player.HasPermission(npc, a.CharId, WarpAnywhere).Value);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Player.SetPermission(npc, a.CharId, 31, true).Code);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Player.SetPermission(npc, a.CharId, -1, true).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Player.SetPermission(npc, 999_999, Trade, true).Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Player.SetPermission(new CallContext(Caller.Gm(1, 0), a.CharId), a.CharId, Trade, true).Code);
    }

    [Fact]
    public async Task MemoChecksNoMemoAndNoWarpToUnlessAnyWarp()
    {
        // pc_memo (pc.cpp:7241-7245): MF_NOMEMO or MF_NOWARPTO without PC_PERM_WARP_ANYWHERE answers
        // NOTIFY_MAPINFO_CANT_MEMO; sd->permissions, so permission_add lets the character memo. Local batch 25.
        const int MfNoMemo = 0, MfNoWarpTo = 34, WarpAnywhere = 10;
        var p = _w.AddPlayer("memo0", map: "geffen", x: 119, y: 59, group: 0);
        var map = _w.World.Map("geffen")!;
        var client = (FakeClient)p.Client;
        Task<bool> Memo() => map.Actor.Ask(() =>
        {
            p.Skills[RoServer.Core.Skills.SkillIds.AL_WARP] = 4; // pc_checkskill reads it as it is (no skill tree built)
            return RoServer.Core.Skills.WarpMenu.Memo(map, p, -1);
        });
        short? LastMapinfo() { lock (client.Sent) return client.Sent.OfType<RoServer.Protocol.ZcNotifyMapinfo>().LastOrDefault()?.Type; }
        try
        {
            Assert.True(_w.Api.World.SetMapFlag(Sys, "geffen", MfNoMemo, 1).Ok);
            Assert.False(await Memo());
            Assert.Equal(RoServer.Core.Skills.WarpMenu.CantMemo, LastMapinfo());
            Assert.True(_w.Api.World.SetMapFlag(Sys, "geffen", MfNoMemo, 0).Ok);
            Assert.True(_w.Api.World.SetMapFlag(Sys, "geffen", MfNoWarpTo, 1).Ok);
            lock (client.Sent) client.Sent.Clear();
            Assert.False(await Memo());
            Assert.Equal(RoServer.Core.Skills.WarpMenu.CantMemo, LastMapinfo());
            Assert.True(_w.Api.Player.SetPermission(Sys, p.CharId, WarpAnywhere, true).Ok);
            Assert.True(await Memo());
            Assert.Equal("geffen", p.SkillState.Memo[0].Map);
        }
        finally
        {
            _w.Api.World.SetMapFlag(Sys, "geffen", MfNoMemo, 0);
            _w.Api.World.SetMapFlag(Sys, "geffen", MfNoWarpTo, 0);
        }
    }

    [Fact]
    public async Task PartyInviteNeedsCanPartyOnBothSides()
    {
        // party_invite (party.cpp:443-447): !pc_has_permission(sd, PC_PERM_PARTY) || !pc_has_permission(tsd, PC_PERM_PARTY)
        // answers msg 81. Local batch 25.
        const int CanParty = 1;
        var a = _w.AddPlayer("ptyA", group: 0);
        var b = _w.AddPlayer("ptyB", group: 0);
        Assert.True(await _w.World.Social.Parties.CreateAsync(a, "perm party 25", 0, 0) > 0);
        Assert.True(_w.Api.Player.SetPermission(Sys, b.CharId, CanParty, false).Ok);
        Assert.False(_w.World.Social.Parties.Invite(a, b.Character.Name));
        var client = (FakeClient)a.Client;
        lock (client.Sent)
            Assert.Contains(client.Sent.OfType<RoServer.Protocol.ZcNotifyPlayerchat>(),
                c => System.Text.Encoding.Latin1.GetString(c.Message).TrimEnd('\0') == _w.World.Data.Msg(81));
        Assert.True(_w.Api.Player.SetPermission(Sys, b.CharId, CanParty, true).Ok);
        Assert.True(_w.World.Social.Parties.Invite(a, b.Character.Name));
    }

    [Fact]
    public void CompositeMapFlagsSetTheirPartsAndExpRatesStartAt100()
    {
        // map_setmapflag_sub (map.cpp:4830-4962) / map_getmapflag_sub (4696-4721), map_flags_init (3773-3779).
        // @mapflag on izlude listed noexppenalty, nozenypenalty, jexp and bexp on rAthena only (live batch 22).
        const int NoPenalty = 4, NoZenyPenalty = 5, NoBaseExp = 29, NoJobExp = 30, NoMobLoot = 31, Jexp = 39, Bexp = 40,
            NoExpPenalty = 44, NoLoot = 65;
        int Get(int f) => _w.Api.World.GetMapFlag(Sys, "prontera", f).Value;
        Assert.Equal((100, 100), (Get(Bexp), Get(Jexp)));
        Assert.True(_w.Api.World.SetMapFlag(Sys, "prontera", NoPenalty, 1).Ok);
        Assert.Equal((1, 1, 1), (Get(NoPenalty), Get(NoExpPenalty), Get(NoZenyPenalty)));
        Assert.True(_w.Api.World.SetMapFlag(Sys, "prontera", NoZenyPenalty, 0).Ok);
        Assert.Equal((0, 1), (Get(NoPenalty), Get(NoExpPenalty))); // the composite reads both parts
        Assert.True(_w.Api.World.SetMapFlag(Sys, "prontera", NoLoot, 1).Ok);
        Assert.Equal((1, 1), (Get(NoLoot), Get(NoMobLoot)));
        Assert.True(_w.Api.World.SetMapFlag(Sys, "prontera", Bexp, 150).Ok);
        Assert.True(_w.Api.World.SetMapFlag(Sys, "prontera", NoBaseExp, 1).Ok);
        Assert.Equal((0, 1), (Get(Bexp), Get(NoBaseExp))); // nobaseexp drops a bexp that is not 100
        Assert.True(_w.Api.World.SetMapFlag(Sys, "prontera", Bexp, 200).Ok);
        Assert.Equal((200, 0), (Get(Bexp), Get(NoBaseExp))); // and bexp drops nobaseexp
        Assert.True(_w.Api.World.SetMapFlag(Sys, "prontera", NoJobExp, 1).Ok);
        Assert.Equal((100, 1), (Get(Jexp), Get(NoJobExp))); // jexp 100 stays
    }

    [Fact]
    public async Task PlayerHealApHealsUpToTheMaximumAndTakesWithANegativeAmount()
    {
        // status_heal(sd, 0, 0, ap, 1) for the healap script command (script.cpp:6024-6033, status.cpp:1848-1868)
        var p = _w.AddPlayer("HealAp");
        var ctx = new CallContext(Caller.System, p.CharId);
        await p.Map!.Actor.Ask(() => { p.Character.Hp = p.Character.MaxHp = 100; p.Character.MaxAp = 100; p.Character.Ap = 40; return 0; }); // alive: !status->hp heals nothing
        Assert.Equal(30, _w.Api.Player.HealAp(ctx, 30).Value);
        Assert.Equal(70, await p.Map!.Actor.Ask(() => p.Character.Ap));
        Assert.Equal(30, _w.Api.Player.HealAp(ctx, 500).Value); // capped at max_ap - ap
        Assert.Equal(0, _w.Api.Player.HealAp(ctx, -25).Value);
        Assert.Equal(75, await p.Map!.Actor.Ask(() => p.Character.Ap));
    }
}
