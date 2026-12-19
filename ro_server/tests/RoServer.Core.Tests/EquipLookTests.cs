// look59: what the client draws for a player's equipment (2026-12-19). The user's characters copied from rAthena showed
// no costume headgear, no weapon and no Full Bloom Cherry Tree effect on ro_server. rathena commit 1c33058:
// pc_set_costume_view (pc.cpp:15490-15563), map_session_data::update_look (pc.cpp:623-700), pc_calcweapontype
// (pc.cpp:1513-1560), clif_changelook LOOK_SHOES (clif.cpp:4041-4054), clif_parse_LoadEndAck (clif.cpp:10770-10776),
// clif_spawn / clif_getareachar_unit / clif_hat_effect* (clif.cpp:1760, 5138, 21498-21556), BUILDIN_FUNC(hateffect)
// (script.cpp:24753-24793).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class EquipLookTests
{
    private const int Hat = 2220, CostumeStar = 19777, Guard = 2101, Sandals = 2401;
    private const int HelmTopMid = 5151; // Head_Top + Head_Mid, View 220
    private const int SaintRod = 550130; // Dimensions Saint Rod: Priest, fourth classes, level 250
    private const short JobCardinal = 4256;

    private static InventoryItem Give(Player p, int nameId)
    {
        var it = new InventoryItem { Index = p.Inventory.Count == 0 ? 0 : p.Inventory.Max(i => i.Index) + 1, NameId = nameId, Amount = 1, Identify = true };
        p.Inventory.Add(it);
        return it;
    }

    private static InventoryItem Wear(SkillEnv env, Player p, int nameId, EquipPos pos)
    {
        var it = Give(p, nameId);
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, it.Index, (uint)pos)));
        return it;
    }

    private static ZcNotifyStandentry Idle(SkillEnv env, Player p) => Assert.IsType<ZcNotifyStandentry>(p.AppearPacket(env.Map.Now, false));

    private static (int Type, int Val)[] Looks(FakeClient c) => [.. c.Of<ZcSpriteChange2>().Select(x => ((int)x.Type, (int)x.Val))];

    [Fact]
    public void ACostumeHeadgearIsDrawnOverTheNormalOne()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var me, baseLv: 99);
        env.AddPlayer(11, 10, out var other);
        Wear(env, p, Hat, EquipPos.HeadTop);
        Assert.Equal(16, Idle(env, p).Accessory2);
        me.Clear();
        other.Clear();
        var star = Wear(env, p, CostumeStar, EquipPos.CostumeHeadTop);
        // pc_set_costume_view: LOOK_HEAD_TOP becomes the costume's view, to the area
        Assert.Equal(1005, Idle(env, p).Accessory2);
        Assert.Equal(1005, p.Character.HeadTop);
        Assert.Contains((4, 1005), Looks(other));
        other.Clear();
        env.Run(() => InventoryOps.Unequip(p, env.Data, star));
        Assert.Equal(16, Idle(env, p).Accessory2);
        Assert.Equal([(4, 16)], Looks(other));
    }

    [Fact]
    public void AnItemOverTwoHeadSlotsIsDrawnOnTheHigherOneOnly()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, baseLv: 99);
        env.AddPlayer(11, 10, out var other);
        Wear(env, p, HelmTopMid, EquipPos.HeadTop | EquipPos.HeadMid);
        var idle = Idle(env, p);
        Assert.Equal(220, idle.Accessory2);
        Assert.Equal(0, idle.Accessory3); // !(id->equip & EQP_HEAD_TOP) is false: head_mid 0
        Assert.Equal([(4, 220)], Looks(other)); // only the slot that changed
    }

    [Fact]
    public void AWeaponIsSentByItsFullIdAndStoredAsItsType()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobCardinal, baseLv: 275);
        env.AddPlayer(11, 10, out var other);
        Wear(env, p, SaintRod, EquipPos.HandR);
        // update_look: no view_id, so the item id; 550130 does not fit a short (ro_server sent 25842)
        Assert.Equal(550130u, Idle(env, p).Weapon);
        Assert.Contains((2, 550130), Looks(other));
        Assert.Equal(10, p.Character.Weapon); // sd->status.weapon: W_STAFF, what the character list shows
    }

    [Fact]
    public void AShieldIsSentByItsItemIdNotItsView()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, baseLv: 99);
        env.AddPlayer(11, 10, out var other);
        Wear(env, p, Guard, EquipPos.HandL);
        Assert.Equal(2101u, Idle(env, p).Shield);
        Assert.Equal(2101, (int)other.Of<ZcSpriteChange2>().Last(x => x.Type == 2).Val2);
        Assert.Equal(1, p.Character.Shield); // status.shield = id->look
    }

    [Fact]
    public void ShoesSendTheirLook()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, baseLv: 99);
        env.AddPlayer(11, 10, out var other);
        var shoes = Wear(env, p, Sandals, EquipPos.Shoes);
        Assert.Contains((9, Sandals), Looks(other)); // clif_changelook(sd, LOOK_SHOES, 0): the shoes' id
        other.Clear();
        env.Run(() => InventoryOps.Unequip(p, env.Data, shoes));
        Assert.Contains((9, 0), Looks(other));
    }

    [Fact]
    public void LoadingAMapSendsTheHeadgearsThatDifferFromTheStoredOnes()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var me, baseLv: 99);
        var star = Give(p, CostumeStar);
        star.Equip = (uint)EquipPos.CostumeHeadTop;
        p.Character.HeadTop = 2592; // the look an older ro_server stored: the normal headgear's
        me.Clear();
        env.Run(() => EnterSequence.LoadEnd(p, env.Data, connectNew: false));
        // clif_changelook(LOOK_WEAPON) then pc_set_costume_view (clif.cpp:10773-10776)
        Assert.Equal([(2, 0), (4, 1005)], Looks(me).Take(2).ToArray());
        Assert.Equal(1005, p.Character.HeadTop);
    }

    [Fact]
    public void HatEffectsShowOnSpawnToWhoeverSeesTheUnitAndOnChange()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var me, baseLv: 99);
        env.AddPlayer(11, 10, out var near);
        p.ConnectNew = false; // the map has been loaded (clif.cpp:11181)
        env.Run(() => HatEffects.Set(env.Map, p, 79, true));
        var single = Assert.Single(near.Of<ZcEquipmentEffect>());
        Assert.Equal((1, 79), (single.Status, single.Effects.Single().Effect));
        Assert.Single(me.Of<ZcEquipmentEffect>());
        env.Run(() => HatEffects.Set(env.Map, p, 79, true)); // already on: nothing
        Assert.Single(near.Of<ZcEquipmentEffect>());

        // a player who comes into sight gets the whole list (clif_getareachar_unit)
        env.AddPlayer(12, 10, out var later);
        var all = later.Of<ZcEquipmentEffect>().Single(x => x.Aid == (uint)p.Id);
        Assert.Equal((1, 79), (all.Status, all.Effects.Single().Effect));

        near.Clear();
        env.Run(() => HatEffects.Set(env.Map, p, 79, false));
        Assert.Equal((0, 79), (near.Of<ZcEquipmentEffect>().Single().Status, near.Of<ZcEquipmentEffect>().Single().Effects.Single().Effect));
        Assert.Empty(p.HatEffects);
    }

    [Fact]
    public void AHatEffectSetBeforeTheFirstMapGoesOutWithTheSpawn()
    {
        var env = new SkillEnv();
        env.AddPlayer(11, 10, out var near);
        var row = new CharacterRow { CharId = 590_001, AccountId = 2_590_001, Name = "Hat", LastMap = "test", LastX = 10, LastY = 10, BaseLevel = 99, JobLevel = 1 };
        var client = new FakeClient();
        var p = new Player(client, row.AccountId, 0, row);
        p.Status = env.Data.Status.Calc(p);
        HatEffects.Set(null, p, 79, true); // the equip script at login (connect_new): kept, nothing sent
        Assert.Empty(client.Of<ZcEquipmentEffect>());
        env.Run(() => env.Map.Add(p));
        // clif_spawn: clif_hat_effects(bl, AREA, bl), the player and the others around
        Assert.Equal(79, client.Of<ZcEquipmentEffect>().Single().Effects.Single().Effect);
        Assert.Equal(79, near.Of<ZcEquipmentEffect>().Single().Effects.Single().Effect);
    }
}
