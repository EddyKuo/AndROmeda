using RoServer.Core.Units;
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;

namespace RoServer.Core.Tests;

/// <summary>Fixes from the 2026-12-16 live comparison against rathena (acceptance batch 23).</summary>
public sealed class LiveCompare23Tests
{
    // skills/archer/clusterbomb.cpp: calculateSkillRatio adds 100 + 100 * lv, so the weapon part battle_calc_misc_attack adds
    // (battle.cpp:6669-6675) runs at 700% for level 5. Live (batches 21 and 23): Ranger 176, STR 5 / DEX 115 / INT 15,
    // on a Knight with VIT 105, rathena hit 9454, ro_server 8528 before this fix.
    [Fact]
    public void ClusterBombsWeaponPartUsesItsSkillRatio()
    {
        var impl = SkillImpls.Get(RangerSkills.RA_CLUSTERBOMB);
        Assert.NotNull(impl);
        var env = new SkillEnv();
        var a = env.AddPlayer(10, 10, out _, job: 4056, baseLv: 176, intStat: 5, dex: 104);
        a.Character.Str = 5; a.Character.Agi = 5; a.Character.Vit = 5; a.Character.Luk = 5;
        a.Skills[RangerSkills.RA_RESEARCHTRAP] = 10;
        var b = env.AddPlayer(13, 10, out _, job: 7, baseLv: 99, intStat: 5, dex: 5);
        b.Character.Str = 5; b.Character.Agi = 5; b.Character.Vit = 104; b.Character.Luk = 5;
        env.Run(() => { StatusNotify.Recalc(a, env.Data); StatusNotify.Recalc(b, env.Data); });
        var (src, tgt) = (BattleUnits.Of(a), BattleUnits.Of(b));
        var ratio = 100;
        impl.CalculateSkillRatio(src, tgt, 5, ref ratio, 0);
        Assert.Equal(700, ratio);
        var weapon = WeaponAttack.Calc(src, tgt, env.Data, SharedBattleRandom.Instance, RangerSkills.RA_CLUSTERBOMB, 5, 0).Total;
        Assert.InRange(weapon, 700, 1200); // 39 at ratio 100
        var total = MiscAttack.Calc(src, tgt, env.Data, SharedBattleRandom.Instance, RangerSkills.RA_CLUSTERBOMB, 5, 0).Damage1;
        Assert.True(total >= weapon + 7000, $"total {total}, weapon part {weapon}");
    }

    // map_quit / unit_free_pc (map.cpp:2269-2335, unit.cpp:4039): after the vanish and the save, status_change_clear(bl, 1)
    // ends every status, and clif_status_change sends each icon off to the area of the cell the player left.
    // Live (batch 23, Lauda Ramus): rathena's party member got ZC_NOTIFY_VANISH (type 2) then EFST_LAUDARAMUS off for the
    // Arch Bishop; ro_server sent only the vanish.
    [Fact]
    public void AQuittingPlayersStatusesEndInFrontOfTheArea()
    {
        var env = new SkillEnv();
        var ab = env.AddPlayer(10, 10, out _, job: 4057, baseLv: 175);
        var b = env.AddPlayer(12, 10, out var seen, job: 7, baseLv: 99);
        Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, ab, ab, ArchBishopSc.LaudaRamus, 10000, 4, 60000)));
        var icon = env.Data.StatusChanges.Get(ArchBishopSc.LaudaRamus)!.Icon;
        seen.Clear();
        env.Run(() =>
        {
            StatusChange.EndOnQuit(env.Map, ab); // not NoSave: stays for the save
            Assert.True(ab.Sc.Has(ArchBishopSc.LaudaRamus));
            env.Map.Remove(ab, World.VanishType.Retired);
            StatusChange.ClearOnQuit(env.Map, ab);
        });
        Assert.False(ab.Sc.Has(ArchBishopSc.LaudaRamus));
        var order = seen.Sent.Select(x => x switch
        {
            RoServer.Protocol.ZcNotifyVanish v when v.Gid == (uint)ab.Id => "vanish",
            RoServer.Protocol.ZcMsgStateChange m when m.Aid == (uint)ab.Id && m.Index == icon && m.State == 0 => "icon-off",
            _ => null,
        }).Where(x => x is not null).ToList();
        Assert.Equal(["vanish", "icon-off"], order);
    }

    // pc_setinvincibletimer (pc.cpp:834-850, clif.cpp:10802): for player_invincible_time (3000 ms) after a player appears on
    // a map, battle_check_target answers -1 (battle.cpp:7916) and a monster drops the player as its target
    // (mob.cpp:1911-1912); walking, attacking or using a skill ends it (clif.cpp:11414, 11730, 12981). Live batch 23
    // (touch, chase): ro_server had no such timer.
    [Fact]
    public void APlayerIsNotATargetRightAfterAppearing()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(18, 20, out _, job: 7, baseLv: 99);
        var md = env.AddMob("ORK_WARRIOR", 21, 20); // Ai 04: aggressive
        env.Run(() => WarpInvincibility.Set(env.Map, p));
        Assert.False(env.Run(() => Combat.IsEnemy(md, p)));
        for (var i = 0; i < 10; i++) { env.Run(() => MobAi.SubHard(env.Map, md, env.Map.Now)); env.Advance(200); }
        Assert.Equal(0, md.TargetId); // 2 s: still invincible
        env.Advance(1100);
        Assert.True(env.Run(() => Combat.IsEnemy(md, p)));
        for (var i = 0; i < 5 && md.TargetId == 0; i++) { env.Run(() => MobAi.SubHard(env.Map, md, env.Map.Now)); env.Advance(200); }
        Assert.Equal(p.Id, md.TargetId);

        // a locked monster that is not walking lets go when the player appears again (mob.cpp:1912-1917); an attack
        // request ends the invincibility (clif.cpp:11730)
        for (var i = 0; i < 20 && md.IsWalking; i++) { env.Advance(200); env.Run(() => MobAi.SubHard(env.Map, md, env.Map.Now)); }
        Assert.False(md.IsWalking);
        env.Run(() => WarpInvincibility.Set(env.Map, p));
        for (var i = 0; i < 5; i++) { env.Advance(200); env.Run(() => MobAi.SubHard(env.Map, md, env.Map.Now)); }
        Assert.Equal(0, md.TargetId);
        env.Run(() => Combat.ActionRequest(env.Map, p, 7, md.Id));
        Assert.Equal(0, p.InvincibleUntil);
        Assert.True(env.Run(() => Combat.IsEnemy(md, p)));
    }

    // status_calc_bl_ (status.cpp:6145-6149): a katar doubles CRI after status_calc_critical. Live batch 23 (Oblivion
    // Curse, Guillotine Cross 175 with Jur): rathena showed CRI 9 after wearing it and critted 8 of 65 hits (287 each);
    // ro_server stayed at 4 and critted none of 70.
    [Fact]
    public void AKatarDoublesCritical()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4059, baseLv: 175);
        p.Status = env.Data.Status.Calc(p);
        var bare = p.Status.Cri;
        BlacksmithSkillTests.Wear(env, p, 1250); // Jur
        p.Status = env.Data.Status.Calc(p);
        Assert.Equal(16, p.Status.Weapon); // W_KATAR
        Assert.Equal(bare * 2, p.Status.Cri); // lv / 10 + 10 + LUK * 3 = 30, doubled
    }
}
