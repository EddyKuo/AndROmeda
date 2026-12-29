// The flags and states of db/re/status.yml: statuses that end with the weapon, a weaker potion over a stronger one, who
// may not pick up or drop, and the angels of the Super Novice and the Taekwon line. Expectations from rathena
// (commit 1c33058): src/map/status.cpp 5740-5793, 10764-10804, src/map/pc.cpp 8279-8292, 9777-9793, 12457-12489.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public class StatusFlagTests
{
    private const short SuperNovice = 23, Taekwon = 4046, Knight = 7;

    private static int Sc(SkillEnv env, string name) => env.Data.StatusChanges.IdOf(name);

    private static bool Start(SkillEnv env, Player p, string name, int val1, int val4 = 0) =>
        env.Run(() => StatusChange.Start(env.Map, p, p, Sc(env, name), 10000, val1, 0, 0, val4, 60000, ScStart.NoAvoid));

    private static Player Add(SkillEnv env, short job, params (int Item, EquipPos Pos)[] worn)
    {
        var p = env.AddPlayer(10, 10, out _, job: job, baseLv: 50);
        foreach (var (item, pos) in worn)
            p.Inventory.Add(new InventoryItem { Index = p.Inventory.Count, NameId = item, Amount = 1, Identify = true, Equip = (uint)pos });
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        return p;
    }

    [Fact]
    public void AnEndowmentEndsWithTheWeapon()
    {
        var env = new SkillEnv();
        var p = Add(env, Knight, (1201, EquipPos.HandR), (2301, EquipPos.Armor));
        Assert.True(Start(env, p, "SC_FIREWEAPON", 5));
        Assert.True(Start(env, p, "SC_ARMOR_RESIST", 1));
        Assert.True(Start(env, p, "SC_BLESSING", 5));
        env.Run(() => InventoryOps.Unequip(p, env.Data, p.Inventory[1]));
        Assert.True(p.Sc.Has(Sc(env, "SC_FIREWEAPON")));
        Assert.False(p.Sc.Has(Sc(env, "SC_ARMOR_RESIST"))); // the armour's alone
        env.Run(() => InventoryOps.Unequip(p, env.Data, p.Inventory[0]));
        Assert.False(p.Sc.Has(Sc(env, "SC_FIREWEAPON")));
        Assert.True(p.Sc.Has(Sc(env, "SC_BLESSING")));
    }

    [Fact]
    public void AWeakerAttackPotionTakesTheOthersPlace()
    {
        var env = new SkillEnv();
        var p = Add(env, 0);
        Assert.True(Start(env, p, "SC_ATKPOTION", 30));
        Assert.True(Start(env, p, "SC_ATKPOTION", 5)); // OverlapIgnoreLevel
        Assert.Equal(5, p.Sc.Get(Sc(env, "SC_ATKPOTION"))!.Val1);
        Assert.True(Start(env, p, "SC_BLESSING", 10));
        Assert.True(Start(env, p, "SC_BLESSING", 1)); // the stronger one stays
        Assert.Equal(10, p.Sc.Get(Sc(env, "SC_BLESSING"))!.Val1);
    }

    [Fact]
    public void WhoIsHiddenPicksNothingUp()
    {
        var env = new SkillEnv();
        var p = Add(env, 0);
        var item = env.Run(() => FloorItems.Add(env.Map, env.Data, new InventoryItem { NameId = 909, Identify = true }, 1, 10, 10, 0, 0, 0, 0, null, false, null, 0, null));
        Assert.NotNull(item);
        Assert.True(Start(env, p, "SC_HIDING", 1));
        Assert.False(env.Run(() => FloorItems.TakeItem(p, env.Data, item)));
        env.Run(() => StatusChange.End(env.Map, p, Sc(env, "SC_HIDING")));
        Assert.True(env.Run(() => FloorItems.TakeItem(p, env.Data, item)));
    }

    [Theory]
    [InlineData(SuperNovice, new[] { "SC_IMPOSITIO", "SC_SUFFRAGIUM", "SC_KYRIE", "SC_MAGNIFICAT", "SC_GLORIA" })]
    [InlineData(Taekwon, new[] { "SC_BLESSING", "SC_INCREASEAGI" })]
    [InlineData(Knight, new string[0])]
    public void ALevelUpBlessesTwoLines(short job, string[] expected)
    {
        var env = new SkillEnv();
        var p = Add(env, job);
        p.Character.BaseExp = Experience.NextBaseExp(p, env.Data);
        Assert.True(env.Run(() => Experience.CheckBaseLevelUp(p, env.Data)));
        Assert.Equal(expected.Select(n => Sc(env, n)).Order(), p.Sc.All.Select(e => e.Type).Order());
    }

    [Fact]
    public void TheAngelSavesASuperNoviceOnceALevel()
    {
        var env = new SkillEnv();
        var p = Add(env, SuperNovice);
        p.Character.MaxHp = 500;
        var next = Experience.NextBaseExp(p, env.Data);
        void Die() { p.Character.Hp = 1; p.InvincibleUntil = 0; env.Run(() => Combat.StatusDamage(env.Map, null, p, 1000, 0, 0)); }
        p.Character.BaseExp = next * 99 / 100 + 1;
        Die();
        Assert.False(p.IsDead);
        Assert.Equal(p.Character.MaxHp, p.Character.Hp);
        Assert.True(p.Sc.Has(MonkSc.SteelBody));
        Assert.True(WarpInvincibility.Active(p));
        Assert.Equal(next * 99 / 100 + 1, p.Character.BaseExp); // no death penalty
        Die();
        Assert.True(p.IsDead);

        var q = Add(env, SuperNovice);
        q.Character.BaseExp = next / 2;
        q.Character.Hp = 1;
        env.Run(() => Combat.StatusDamage(env.Map, null, q, 1000, 0, 0));
        Assert.True(q.IsDead);
    }
}
