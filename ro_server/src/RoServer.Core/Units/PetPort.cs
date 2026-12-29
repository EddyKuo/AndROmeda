// Pets: taming, eggs, hatching, the pet that follows its owner, hunger and intimacy, feeding, names, accessories
// and evolution. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/pet.cpp: pet_hungry_val 596-610, pet_get_card3_intimacy 612-632, pet_set_intimate 639-660,
//    pet_create_egg 668-688, pet_unlocktarget 694-700, pet_hungry 830-889, pet_hungry_timer_delete 919-930,
//    pet_performance 937-945, pet_return_egg 952-976, pet_data_init 982-1070, pet_birth_process 1077-1120,
//    pet_recv_petdata 1130-1177, pet_select_egg 1185-1206, pet_catch_process_start 1214-1235,
//    pet_catch_process_end 1241-1360, pet_get_egg 1368-1408, pet_menu 1422-1452, pet_change_name 1460-1482,
//    pet_change_name_ack 1487-1518, pet_equipitem 1523-1570, pet_unequipitem 1575-1628, pet_food 1634-1689,
//    pet_randomwalk 1694-1745, pet_ai_sub_hard 1753-1878 (no attack or loot targets), pet_egg_search 2200-2207,
//    pet_evolution_requirements_check 2215-2240, pet_evolution 2247-2350.
//  - src/map/clif.cpp: clif_catch_process 8214-8220, clif_pet_roulette 8227-8234, clif_sendegg 8239-8268,
//    clif_send_petdata 8280-8331, clif_send_petstatus 8336-8352, clif_pet_emotion 8358-8366, clif_pet_food 8374-8382,
//    clif_pet_autofeed_status 8385-8404, clif_parse_SelectEgg 14727-14734, clif_parse_configuration 17726-17764
//    (CONFIG_PET_AUTOFEED), clif_parse_LoadEndAck 10851-10864 and 10938-10939, clif_parse_pet_evolution 21920-21933.
//  - src/map/status.cpp status_calc_pet_ 3068-3125 (pet_lv_rate 0) and status_set_viewdata BL_PET 9475-9491;
//    src/map/unit.cpp unit_calc_pos 3106-3177 (keeps rathena's "y = tx"), unit_remove_map BL_PET 3748-3759 and
//    unit_free BL_PET 4042-4068; src/map/pc.cpp pc_setpos 7134-7140 and pc_dead 9839-9847; src/map/mob.cpp:3338-3341.
// Left out: MF_NOPETCAPTURE (msg 669) and pet_no_gvg (msg 666), the hide check of
// pet_catch_process_end, pet_lv_rate other than 0, pet attacks, looting, support and
// recovery skills, feeding and pick logs, the special effect EF_HO_UP of an
// evolution, CHARSAVE_PET character saves, the masterteleport timer (unit_walktoxy teleporting a pet that is far away).
using System.Runtime.CompilerServices;
using System.Text;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Units;

/// <summary>e_pet_catch_flag (pet.hpp).</summary>
public enum PetCatchFlag { Normal = 0, UniversalNoBoss = 1, UniversalAll = 2 }

/// <summary>e_changestate_pet (clif.hpp): ZC_CHANGESTATE_PET types.</summary>
public enum ChangeStatePet : byte { Init = 0, Intimacy = 1, Hunger = 2, Accessory = 3, Performance = 4, HairStyle = 5, UpdateEgg = 6 }

/// <summary>e_pet_evolution_result (clif.hpp:709-717).</summary>
public enum PetEvolutionResult : uint
{
    FailUnknown = 0, FailNotExistCallPet = 1, FailNotPetEgg = 2, FailRecipe = 3, FailMaterial = 4, FailRgFamiliar = 5, Success = 6,
}

/// <summary>The pet menu entries of CZ_COMMAND_PET (pet_menu).</summary>
public enum PetMenuCommand { Status = 0, Feed = 1, Performance = 2, ReturnToEgg = 3, Unequip = 4 }

public static class PetPort
{
    /// <summary>CARD0_PET (itemdb.hpp): card[0] of an egg that holds a pet.</summary>
    private const long MinPetThinkTime = 100;     // pet.cpp:41
    private const long MinRandomWalkTime = 4000;  // mob.hpp:39
    private const ushort MsiCantGetItemBecauseCount = 220; // clif.hpp:543
    private const uint ColorRed = 0x0000FF;       // color_table[COLOR_RED]: 0xFF0000 as BGR (clif.cpp:25858-25872)
    private const byte EtBest = 21;               // emotion_type ET_BEST
    private const uint ConfigPetAutofeed = 2;     // e_config_type CONFIG_PET_AUTOFEED

    private static int Conf(GameData d, string key, int fallback) => d.Battle.Get(key, fallback);

    /// <summary>sd->pd.</summary>
    public static Pet? PetOf(Player p) => PetOwnerState.Of(p).Pet;

    // ------------------------------------------------------------------ helpers

    /// <summary>The answer of an inter-server request comes back on the owner's map queue (or now, when already there).</summary>
    private static void Then<T>(Player p, Task<T> task, Action<MapInstance, T> job)
    {
        void Run(T value)
        {
            var map = p.Map ?? p.PendingMap;
            if (map is null) return; // the owner left: rathena drops the reply too (map_id2sd == nullptr)
            if (map.Actor.IsCurrent) job(map, value);
            else map.Actor.Post(() => { if ((p.Map ?? p.PendingMap) == map) job(map, value); });
        }
        if (task.IsCompletedSuccessfully) { Run(task.Result); return; }
        task.ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully) Run(t.Result);
            else Console.Error.WriteLine($"pet: {p.Character.Name}: {t.Exception?.GetBaseException().Message}");
        }, TaskScheduler.Default);
    }

    private static void Forget(Player p, Task task, string what) =>
        task.ContinueWith(t => Console.Error.WriteLine($"pet: {p.Character.Name}: {what}: {t.Exception?.GetBaseException().Message}"),
            TaskContinuationOptions.OnlyOnFaulted);

    /// <summary>intif_save_petdata.</summary>
    private static void Save(Player p, PetRecord rec) => Forget(p, PetOwnerState.Of(p).Storage.SaveAsync(rec.ForWrite()), "save");

    // Ported from rathena src/map/pet.cpp:2200-2207 (commit 1c33058), GPL-3.0
    /// <summary>pet_egg_search: the egg (lowest index) that holds pet petId.</summary>
    public static InventoryItem? EggSearch(Player p, int petId) =>
        p.Inventory.Where(i => i.Cards[0] == Card0Pet && PetIdOf(i) == petId).OrderBy(i => i.Index).FirstOrDefault();

    /// <summary>MakeDWord(card[1], card[2]).</summary>
    public static int PetIdOf(InventoryItem egg) => (egg.Cards[1] & 0xFFFF) | ((egg.Cards[2] & 0xFFFF) << 16);

    /// <summary>pc_inventoryblank: free slots below inventory_slots.</summary>
    private static int InventoryBlank(Player p)
    {
        var used = p.Inventory.Where(i => i.Index < p.Character.InventorySlots).Select(i => i.Index).Distinct().Count();
        return Math.Max(0, p.Character.InventorySlots - used);
    }

    /// <summary>pc_search_inventory: the lowest index holding nameId.</summary>
    private static InventoryItem? SearchInventory(Player p, int nameId) =>
        p.Inventory.Where(i => i.NameId == nameId && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault();

    // Ported from rathena src/map/pet.cpp:596-610 (commit 1c33058), GPL-3.0
    public static int HungryVal(Pet pd) => pd.Record.Hungry switch
    {
        > PetLevels.HungrySatisfied => 4,
        > PetLevels.HungryNeutral => 3,
        > PetLevels.HungryHungry => 2,
        > PetLevels.HungryVeryHungry => 1,
        _ => 0,
    };

    // Ported from rathena src/map/pet.cpp:612-632 (commit 1c33058), GPL-3.0
    /// <summary>pet_get_card3_intimacy: the intimacy bits of an egg's card[3] (bit 0 is the rename flag).</summary>
    public static int Card3Intimacy(int intimacy) => intimacy switch
    {
        < PetLevels.IntimateShy => 1 << 1,
        < PetLevels.IntimateNeutral => 2 << 1,
        < PetLevels.IntimateCordial => 3 << 1,
        < PetLevels.IntimateLoyal => 4 << 1,
        <= PetLevels.IntimateMax => 5 << 1,
        _ => 0,
    };

    /// <summary>pet_data::get_pet_walk_speed.</summary>
    private static int WalkSpeed(Pet pd, GameData data) => Conf(data, "pet_walk_speed", 1) switch
    {
        2 => 150, // DEFAULT_WALK_SPEED
        3 => pd.Mob.Status.Speed,
        _ => pd.Master.Status.Speed,
    };

    // ------------------------------------------------------------------ packets

    // Ported from rathena src/map/clif.cpp:8280-8331 (commit 1c33058), GPL-3.0
    /// <summary>clif_send_petdata: to the owner only (self) or to everyone around the pet.</summary>
    public static void SendPetData(MapInstance? map, Player? self, Pet pd, ChangeStatePet type, GameData data, IRandom? rnd = null)
    {
        int value;
        switch (type)
        {
            case ChangeStatePet.Init: value = 0; break;
            case ChangeStatePet.Intimacy: value = pd.Record.Intimate; break;
            case ChangeStatePet.Hunger: value = pd.Record.Hungry; break;
            case ChangeStatePet.Accessory: value = pd.AccessoryLook; break;
            case ChangeStatePet.Performance:
            {
                // data = 1~3: normal, 4: special
                int num;
                if (pd.Record.Intimate > PetLevels.IntimateLoyal) num = pd.Db.SpecialPerformance ? 4 : 3;
                else if (pd.Record.Intimate > PetLevels.IntimateCordial) num = 2;
                else num = 1;
                value = (rnd ?? map?.Random ?? new SeededRandom(Environment.TickCount)).Between(1, num);
                break;
            }
            case ChangeStatePet.HairStyle: value = Conf(data, "pet_hair_style", 100); break;
            case ChangeStatePet.UpdateEgg: value = pd.Record.Intimate == 1 ? 0 : 1; break;
            default: return;
        }
        var packet = new ZcChangestatePet { Type = (byte)type, Gid = pd.Id, Data = value };
        if (self is not null) self.Send(packet);
        else map?.SendArea(pd.X, pd.Y, packet);
    }

    // Ported from rathena src/map/clif.cpp:8336-8352 (commit 1c33058), GPL-3.0
    /// <summary>clif_send_petstatus (ZC_PROPERTY_PET).</summary>
    public static void SendPetStatus(Player p, Pet pd, GameData data) => p.Send(new ZcPropertyPet
    {
        Name = Name24(pd.Record.Name),
        Modified = (byte)(Conf(data, "pet_rename", 0) != 0 ? 0 : pd.Record.RenameFlag ? 1 : 0),
        Level = (short)pd.Record.Level,
        Fullness = (short)pd.Record.Hungry,
        Relationship = (short)pd.Record.Intimate,
        Itid = (short)pd.Record.Equip,
        Job = (short)pd.Record.Class,
    });

    /// <summary>A name as the client gets it: its bytes (Latin-1 keeps them), at most NAME_LENGTH-1.</summary>
    private static byte[] Name24(string name)
    {
        var b = Encoding.Latin1.GetBytes(name);
        return b.Length > 23 ? b[..23] : b;
    }

    // Ported from rathena src/map/clif.cpp:8358-8366 (commit 1c33058), GPL-3.0
    /// <summary>clif_pet_emotion (ZC_PET_ACT) to everyone around the pet.</summary>
    public static void Emotion(MapInstance map, Pet pd, int param) =>
        map.SendArea(pd.X, pd.Y, new ZcPetAct { Gid = (uint)pd.Id, Data = param });

    // Ported from rathena src/map/clif.cpp:8385-8404 (commit 1c33058), GPL-3.0
    /// <summary>clif_pet_autofeed_status.</summary>
    public static void SendAutofeedStatus(Player p, GameData data, bool force)
    {
        var pd = PetOf(p);
        var feature = Conf(data, "feature.petautofeed", 1) != 0;
        if (force || Conf(data, "pet_autofeed_always", 1) != 0)
            p.Send(new ZcConfig { ConfigType = ConfigPetAutofeed, Enabled = (uint)(pd is not null && feature && pd.Record.Autofeed ? 1 : 0) });
        else if (pd is not null && feature && pd.Record.Autofeed)
            p.Send(new ZcConfig { ConfigType = ConfigPetAutofeed, Enabled = 1 });
    }

    /// <summary>clif_pet_roulette.</summary>
    private static void Roulette(Player p, bool success) => p.Send(new ZcTrycaptureMonster { Result = (byte)(success ? 1 : 0) });

    // ------------------------------------------------------------------ intimacy

    // Ported from rathena src/map/pet.cpp:639-660 (commit 1c33058), GPL-3.0
    /// <summary>pet_set_intimate: caps the value, keeps the egg's card[3] in step (or deletes the egg at 0), recalculates the owner.</summary>
    public static void SetIntimate(Pet pd, int value, GameData data)
    {
        pd.Record.Intimate = Math.Clamp(value, PetLevels.IntimateNone, PetLevels.IntimateMax);
        var sd = pd.Master;
        var egg = EggSearch(sd, pd.Record.PetId);
        if (pd.Record.Intimate <= PetLevels.IntimateNone)
        {
            if (egg is not null) InventoryOps.Delete(sd, data, egg.Index, 1);
        }
        else if (egg is not null)
        {
            egg.Cards[3] &= 1; // everything except the rename flag
            egg.Cards[3] |= Card3Intimacy(pd.Record.Intimate);
        }
        StatusNotify.Recalc(sd, data);
    }

    // Ported from rathena src/map/status.cpp:3068-3125 (commit 1c33058), GPL-3.0
    /// <summary>status_calc_pet with pet_lv_rate 0: the monster's status, walking only, the level of the monster.</summary>
    public static void CalcPet(Pet pd, GameData data, bool first)
    {
        if (first)
        {
            pd.Status = pd.Mob.Status; // read only: the pet's own stats are the monster's (no pet_lv_rate)
            pd.Speed = WalkSpeed(pd, data);
            if (Conf(data, "pet_lv_rate", 0) == 0 && pd.Record.Level != pd.Mob.Level) pd.Record.Level = pd.Mob.Level;
        }
        // Support rate modifier (1000 = 100%)
        var minFriendly = Conf(data, "pet_support_min_friendly", 900);
        var rateFix = Math.Min(1000 * (pd.Record.Intimate - minFriendly) / (1000 - minFriendly) + 500, ushort.MaxValue);
        pd.RateFix = Math.Min(rateFix * Conf(data, "pet_support_rate", 100) / 100, ushort.MaxValue);
    }

    /// <summary>status_set_viewdata BL_PET: hair style and the accessory's view (else its id) on the lower headgear.</summary>
    private static void SetViewData(Pet pd, GameData data)
    {
        pd.HairStyle = Conf(data, "pet_hair_style", 100);
        pd.AccessoryLook = pd.Record.Equip == 0 ? 0 : data.Items.Get(pd.Record.Equip)?.View is { } v and not 0 ? v : pd.Record.Equip;
    }

    // ------------------------------------------------------------------ taming

    // Ported from rathena src/map/pet.cpp:1214-1235 (commit 1c33058), GPL-3.0
    /// <summary>pet_catch_process_start: remembers the lure and opens the target cursor (ZC_START_CAPTURE).</summary>
    public static void CatchStart(Player p, int lureItemId, PetCatchFlag flag)
    {
        PetOwnerState.Of(p).Catch = (lureItemId, (int)flag);
        p.Send(new ZcStartCapture());
    }

    // Ported from rathena src/map/pet.cpp:1314-1325 (commit 1c33058), GPL-3.0
    /// <summary>The capture chance out of 10000 (pet_catch_process_end), before the roll.</summary>
    public static int CaptureRate(PetData pet, long hp, long maxHp, int baseLevel, int mobLevel, int luk, BattleConfig bc)
    {
        var hpPercent = maxHp == 0 ? int.MaxValue : (int)Math.Floor(100 * ((double)hp / maxHp)); // get_percentage
        int rate;
        if (bc.Get("pet_legacy_formula", 0) != 0)
            rate = (pet.CaptureRate + (baseLevel - mobLevel) * 30 + luk * 20) * (200 - hpPercent) / 100;
        else
            rate = pet.CaptureRate + (100 - hpPercent) * pet.CaptureRate / 100;
        if (rate < 1) rate = 1;
        var catchRate = bc.Get("pet_catch_rate", 100);
        if (catchRate != 100) rate = rate * catchRate / 100;
        return rate;
    }

    // Ported from rathena src/map/pet.cpp:1241-1360 (commit 1c33058), GPL-3.0
    /// <summary>pet_catch_process_end (CZ_TRYCAPTURE_MONSTER): checks the target, rolls, and asks for the egg on success.</summary>
    public static void CatchEnd(MapInstance map, Player p, int targetId, GameData data)
    {
        var st = PetOwnerState.Of(p);
        if (st.Catch is not { } process)
        {
            Roulette(p, false);
            return;
        }
        st.Catch = null; // pet_catchprocesses.erase on every path below
        if (map.Find(targetId) is not Mob md || md.IsDead)
        {
            Roulette(p, false);
            return;
        }
        if (data.Pets.Get(md.Data.Id) is not { } pet)
        {
            Roulette(p, false);
            return;
        }
        switch ((PetCatchFlag)process.Flag)
        {
            case PetCatchFlag.Normal:
                if (process.Item != pet.TameItem) { Roulette(p, false); return; }
                break;
            case PetCatchFlag.UniversalNoBoss:
                if ((md.Mode & MobMode.StatusImmune) != 0) { Roulette(p, false); return; }
                break;
        }
        var distanceCheck = Conf(data, "pet_distance_check", 5);
        if (distanceCheck != 0 && Combat.Distance(p, md) > distanceCheck)
        {
            Roulette(p, false);
            return;
        }
        if (InventoryBlank(p) == 0)
        {
            Roulette(p, false);
            p.Send(new ZcMsgColor { MsgId = MsiCantGetItemBecauseCount, Color = ColorRed });
            return;
        }
        var rate = CaptureRate(pet, md.Hp, md.MaxHp, p.Character.BaseLevel, md.Level, p.Status.Luk, data.Battle);
        if (map.Random.Between(1, 10000) <= rate) // rnd_chance(rate, 10000)
        {
            Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.Taming, md.Data.Id); // pet.cpp:1342
            map.Remove(md, VanishType.OutOfSight); // unit_remove_map(md, CLR_OUTSIGHT)
            Combat.StatusDamage(map, null, md, md.Hp, 0, 3); // status_kill: flag&4, no exp and no loot
            Roulette(p, true);
            var mdb = data.Mobs.Get(pet.MobId)!;
            CreatePet(p, data, pet, mdb);
        }
        else Roulette(p, false);
    }

    /// <summary>intif_create_pet(..., class, mdb->lv, EggID, 0, intimate, 100, 0, 1, jname) and pet_get_egg on the answer.</summary>
    private static void CreatePet(Player p, GameData data, PetData pet, MobData mdb)
    {
        var rec = new PetRecord
        {
            AccountId = p.AccountId, CharId = p.CharId, Class = pet.MobId, Level = mdb.Level, EggId = pet.EggItem, Equip = 0,
            Intimate = pet.IntimacyStart, Hungry = 100, RenameFlag = false, Incubate = true, Name = mdb.JapaneseName,
        };
        Then(p, PetOwnerState.Of(p).Storage.CreateAsync(rec), (_, petId) => GetEgg(p, data, pet.MobId, petId));
    }

    // Ported from rathena src/map/pet.cpp:668-688 (commit 1c33058), GPL-3.0
    /// <summary>pet_create_egg: a pet for the egg item (monster drops, makepet-like scripts). False when not an egg or no room.</summary>
    public static bool CreateEgg(Player p, GameData data, int eggItemId)
    {
        if (data.Pets.Search(eggItemId, PetItemType.Egg) is not { } pet) return false;
        if (data.Mobs.Get(pet.MobId) is not { } mdb) return false;
        if (InventoryBlank(p) == 0) return false;
        CreatePet(p, data, pet, mdb);
        return true;
    }

    // Ported from rathena src/map/script.cpp:11115-11133 (BUILDIN_FUNC(makepet)) (commit 1c33058), GPL-3.0
    /// <summary>makepet: an egg of the pet of monster mobId, without the inventory check. False when the monster is no pet.</summary>
    public static bool MakePet(Player p, GameData data, int mobId)
    {
        if (data.Pets.Get(mobId) is not { } pet || data.Mobs.Get(pet.MobId) is not { } mdb) return false;
        CreatePet(p, data, pet, mdb);
        return true;
    }

    // Ported from rathena src/map/pet.cpp:1368-1408 (commit 1c33058), GPL-3.0
    /// <summary>pet_get_egg: puts the egg of the new pet into the inventory; deletes the pet when that fails.</summary>
    public static bool GetEgg(Player p, GameData data, int petClass, int petId)
    {
        var storage = PetOwnerState.Of(p).Storage;
        if (petId == 0 || petClass == 0) return false;
        if (data.Pets.Get(petClass) is not { } pet)
        {
            Forget(p, storage.DeleteAsync(petId), "delete");
            return false;
        }
        var egg = new InventoryItem
        {
            NameId = pet.EggItem, Identify = true,
            Cards = [Card0Pet, petId & 0xFFFF, (petId >> 16) & 0xFFFF, Card3Intimacy(pet.IntimacyStart)], // new pets are not named
        };
        var r = InventoryOps.Add(p, data, egg, 1);
        if (r != AddItemResult.Success)
        {
            if (data.Items.Get(pet.EggItem) is { } d) p.Send(InventoryOps.PickupAck(new InventoryItem { Index = 0 }, d, 0, (byte)r));
            Forget(p, storage.DeleteAsync(petId), "delete");
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ hatching

    // Ported from rathena src/map/clif.cpp:8239-8268 (commit 1c33058), GPL-3.0
    /// <summary>clif_sendegg (ZC_PETEGG_LIST): the eggs in the inventory; opens the egg menu (SA_TAMINGMONSTER, -1).</summary>
    public static void SendEggList(Player p, GameData data)
    {
        var list = new ZcPeteggList();
        foreach (var it in p.Inventory.OrderBy(i => i.Index))
        {
            if (it.NameId == 0 || it.Amount <= 0 || data.Items.Get(it.NameId) is not { Type: ItemType.PetEgg }) continue;
            list.Eggs.Add(new ZcPeteggListSub { Index = (ushort)(it.Index + 2) });
        }
        p.Send(list);
        PetOwnerState.Of(p).EggMenuOpen = true;
    }

    // Ported from rathena src/map/script.cpp:12873-12886 (BUILDIN_FUNC(birthpet)) (commit 1c33058), GPL-3.0
    /// <summary>birthpet / bpet: the egg list, unless a pet is out already. False when nothing was sent.</summary>
    public static bool BirthPet(Player p, GameData data)
    {
        if (PetOwnerState.Of(p).PetId != 0) return false; // do not send egg list, when you already have a pet
        SendEggList(p, data);
        return true;
    }

    // Ported from rathena src/map/clif.cpp:14727-14734 and src/map/pet.cpp:1185-1206 (commit 1c33058), GPL-3.0
    /// <summary>CZ_SELECT_PETEGG: index is the server index. Reads the pet of the egg and hatches it.</summary>
    public static void SelectEgg(Player p, int index, GameData data, Func<int> newId)
    {
        var st = PetOwnerState.Of(p);
        if (!st.EggMenuOpen) return;
        st.EggMenuOpen = false; // clif_menuskill_clear
        if (index < 0 || index >= InventoryOps.MaxInventory) return; // Forged packet!
        if (TradeState.Of(p).Trading) return; // The player have trade in progress.
        if (p.Inventory.FirstOrDefault(i => i.Index == index) is not { } egg) return;
        if (data.Pets.Search(egg.NameId, PetItemType.Egg) is null)
        {
            Console.Error.WriteLine($"pet does not exist, egg id {egg.NameId}");
            return;
        }
        if (egg.Cards[0] != Card0Pet)
        {
            Console.Error.WriteLine($"wrong egg item inventory {index}");
            return;
        }
        // intif_request_petdata -> mapif_load_pet: an egg's pet loads for anyone, a hatched one only for its owner
        var petId = PetIdOf(egg);
        Then(p, st.Storage.LoadAsync(petId), (map, rec) =>
        {
            if (rec is null || (!rec.Incubate && rec.CharId != p.CharId))
            {
                st.PetId = 0; // pet_recv_petdata flag 1
                return;
            }
            RecvPetData(map, p, rec, data, newId);
        });
    }

    // Ported from rathena src/map/pet.cpp:1130-1177 (commit 1c33058), GPL-3.0
    /// <summary>pet_recv_petdata: hatches a pet in its egg, or brings back the pet that was out at login.</summary>
    public static void RecvPetData(MapInstance? map, Player p, PetRecord rec, GameData data, Func<int> newId)
    {
        var st = PetOwnerState.Of(p);
        if (rec.Incubate)
        {
            var egg = EggSearch(p, rec.PetId);
            if (egg is null)
            {
                Console.Error.WriteLine($"pet_recv_petdata: Hatching pet ({rec.PetId}:{rec.Name}) aborted, couldn't find egg in inventory!");
                st.PetId = 0;
                return;
            }
            egg.Attribute = 1; // hide the egg: set it broken before the inventory gets saved
            BirthProcess(map, p, rec, data, newId);
        }
        else
        {
            DataInit(p, rec, data, newId);
            if (st.Pet is { } pd && p.OnMap && map is not null) Spawn(map, p, pd, data, hatched: false);
        }
    }

    // Ported from rathena src/map/pet.cpp:1077-1120 (commit 1c33058), GPL-3.0
    private static void BirthProcess(MapInstance? map, Player p, PetRecord rec, GameData data, Func<int> newId)
    {
        var st = PetOwnerState.Of(p);
        if (st.PetId != 0 && rec.Incubate)
        {
            st.PetId = 0;
            return;
        }
        rec.Incubate = false;
        rec.AccountId = p.AccountId;
        rec.CharId = p.CharId;
        st.PetId = rec.PetId;
        if (!DataInit(p, rec, data, newId)) return;
        Save(p, rec);
        if (p.OnMap && map is not null && st.Pet is { } pd) Spawn(map, p, pd, data, hatched: true);
    }

    /// <summary>map_addblock + clif_spawn and the packets pet_birth_process / pet_recv_petdata send.</summary>
    private static void Spawn(MapInstance map, Player p, Pet pd, GameData data, bool hatched)
    {
        map.Add(pd, spawned: true);
        SendPetData(map, p, pd, ChangeStatePet.Init, data);
        SendPetData(map, p, pd, ChangeStatePet.HairStyle, data);
        if (hatched) SendPetData(map, p, pd, ChangeStatePet.UpdateEgg, data); // PACKETVER >= 20180704
        SendPetData(map, null, pd, ChangeStatePet.Accessory, data);
        SendPetStatus(p, pd, data);
        if (hatched) SendAutofeedStatus(p, data, force: true);
        StartTimers(map, pd, data);
    }

    // Ported from rathena src/map/pet.cpp:982-1070 (commit 1c33058), GPL-3.0
    /// <summary>pet_data_init: makes the pet unit beside its owner and starts the hunger clock. False when it cannot.</summary>
    public static bool DataInit(Player p, PetRecord rec, GameData data, Func<int> newId)
    {
        var st = PetOwnerState.Of(p);
        if (p.AccountId != rec.AccountId || p.CharId != rec.CharId)
        {
            st.PetId = 0;
            return false;
        }
        if (st.PetId != rec.PetId)
        {
            if (st.PetId != 0)
            {
                // Wrong pet?? Set incubate to no and send it back for saving.
                rec.Incubate = true;
                Save(p, rec);
                st.PetId = 0;
                return false;
            }
            st.PetId = rec.PetId; // The pet_id value was lost? odd... restore it.
        }
        if (data.Pets.Get(rec.Class) is not { } db || data.Mobs.Get(rec.Class) is not { } mob)
        {
            st.PetId = 0;
            return false;
        }
        var pd = new Pet(newId(), p, rec, mob, db) { Dir = p.Dir, X = p.X, Y = p.Y };
        st.Pet = pd;
        SetViewData(pd, data);
        if (p.Map is { } map) CalcPos(map, pd, p.X, p.Y, p.Dir);
        else { pd.ToX = p.X; pd.ToY = p.Y; }
        pd.X = pd.ToX;
        pd.Y = pd.ToY;
        CalcPet(pd, data, first: true);
        var now = (p.Map ?? p.PendingMap)?.Now ?? 0;
        pd.LastThinkTime = now;
        // pet_status_support (off by default) would run the support script here
        if (!string.IsNullOrWhiteSpace(db.Script)) StatusNotify.Recalc(p, data);
        var interval = Conf(data, "pet_hungry_delay_rate", 100) != 100
            ? db.HungryDelay * Conf(data, "pet_hungry_delay_rate", 100) / 100
            : db.HungryDelay;
        if (pd.Record.Hungry <= PetLevels.HungryNone) interval = 20000; // While starving, it's every 20 seconds
        pd.HungryDue = now + Math.Max(interval, 1);
        if (!rec.RenameFlag) rec.Name = mob.JapaneseName;
        return true;
    }

    // ------------------------------------------------------------------ the pet on the map

    /// <summary>The hunger timer and the AI on the pet's map (rathena's are global; these move with the pet).</summary>
    private static void StartTimers(MapInstance map, Pet pd, GameData data)
    {
        StopTimers(pd);
        pd.HungryTimer = map.Actor.AddTimer(pd.HungryDue, tick => Hungry(map, pd, data, tick));
        pd.AiTimer = map.Actor.AddTimer(map.Now + MinPetThinkTime, tick => AiHard(map, pd, data, tick), MinPetThinkTime);
    }

    private static void StopTimers(Pet pd)
    {
        pd.HungryTimer?.Cancel();
        pd.HungryTimer = null;
        pd.AiTimer?.Cancel();
        pd.AiTimer = null;
    }

    // Ported from rathena src/map/clif.cpp:10851-10864 and 10938-10939 (commit 1c33058), GPL-3.0
    /// <summary>
    /// clif_parse_LoadEndAck, after the owner was placed: the pet read at login is set up (pet_recv_petdata),
    /// the pet follows to the new map (pc_setpos put it on the owner's cell), and a loyal pet greets on login.
    /// </summary>
    /// <param name="changeMap">sd->state.changemap (Player.ChangeMap, or the first load of the session).</param>
    public static void LoadEnd(MapInstance map, Player p, GameData data, bool connectNew, bool changeMap, Func<int> newId)
    {
        var st = PetOwnerState.Of(p);
        var fresh = false;
        if (st.Pending is { } rec)
        {
            st.Pending = null;
            st.PetId = rec.PetId;
            fresh = DataInit(p, rec, data, newId);
        }
        if (st.Pet is { } pd && pd.Map is null)
        {
            if (!fresh)
            {
                // pc_setpos: the pet moves with its owner
                pd.X = pd.ToX = p.X;
                pd.Y = pd.ToY = p.Y;
                pd.Dir = p.Dir;
            }
            map.Add(pd, spawned: true);
            SendPetData(map, p, pd, ChangeStatePet.Init, data);
            SendPetStatus(p, pd, data);
            if (fresh)
            {
                // pet_recv_petdata also sends these when the owner is on the map already
                SendPetData(map, p, pd, ChangeStatePet.HairStyle, data);
                SendPetData(map, null, pd, ChangeStatePet.Accessory, data);
            }
            StartTimers(map, pd, data);
            if (connectNew && pd.Record.Intimate > 900)
                Emotion(map, pd, (pd.Record.Class - 100) * 100 + 50 + HungryVal(pd));
        }
        // clif.cpp:11014-11019: clif_pet_autofeed_status only when sd->state.changemap, which pc_setpos sets when the
        // map index changes (pc.cpp:6951) and a rewarp's LoadEnd does not clear (clif.cpp:10761-10765): back on the
        // map left during the load, it is still a map change (live batch 44, bgl). It is sent by
        // EnterSequence.ChangeMapConfig after ZC_PARTY_CONFIG and ZC_CONFIG_NOTIFY (order46).
    }

    // Ported from rathena src/map/unit.cpp:3748-3759, 3872-3873 and 4042-4068 (commit 1c33058), GPL-3.0
    /// <summary>
    /// unit_remove_map_pc: the pet leaves the map with its owner. A pet with no intimacy left is freed and deleted
    /// (unit_free); otherwise it waits for the owner's next map. On logout the owner's save writes it.
    /// </summary>
    public static void OwnerLeft(MapInstance map, Player p, VanishType how)
    {
        var st = PetOwnerState.Of(p);
        if (st.Pet is not { } pd) return;
        StopTimers(pd);
        if (pd.Map == map) map.Remove(pd, how);
        if (pd.Record.Intimate <= PetLevels.IntimateNone) Free(p, pd);
    }

    /// <summary>unit_free BL_PET: saves the pet, or deletes it when its intimacy is gone.</summary>
    private static void Free(Player p, Pet pd)
    {
        var st = PetOwnerState.Of(p);
        StopTimers(pd);
        Status.AutoBonus.FreePet(pd); // pet_delautobonus without restore (unit.cpp:4046-4048)
        if (pd.Map is { } m) m.Remove(pd, VanishType.OutOfSight);
        if (pd.Record.Intimate > PetLevels.IntimateNone) Save(p, pd.Record);
        else
        {
            Forget(p, st.Storage.DeleteAsync(pd.Record.PetId), "delete");
            st.PetId = 0;
        }
        st.Pet = null;
    }

    // Ported from rathena src/map/pc.cpp:9839-9847 (commit 1c33058), GPL-3.0
    /// <summary>pc_dead: the pet loses intimacy when its owner dies.</summary>
    public static void OwnerDied(MapInstance map, Player p, GameData data)
    {
        var st = PetOwnerState.Of(p);
        if (st.PetId == 0 || st.Pet is not { } pd) return;
        if (map.World?.MapFlags.On(map.Name, MapFlags.NoExpPenalty) != true)
        {
            SetIntimate(pd, pd.Record.Intimate + pd.Db.IntimacyOwnerDie, data);
            SendPetData(map, p, pd, ChangeStatePet.Intimacy, data);
        }
        if (pd.TargetId != 0) UnlockTarget(map, pd);
    }

    // Ported from rathena src/map/pet.cpp:694-700 (commit 1c33058), GPL-3.0
    private static void UnlockTarget(MapInstance map, Pet pd)
    {
        pd.TargetId = 0;
        Combat.StopAttack(map, pd);
        Combat.StopWalking(map, pd, StopFlag.FixPos);
    }

    // Ported from rathena src/map/pet.cpp:830-889 (commit 1c33058), GPL-3.0
    /// <summary>pet_hungry: hunger goes down every HungryDelay; a starving pet loses intimacy every 20 seconds.</summary>
    public static void Hungry(MapInstance map, Pet pd, GameData data, long tick)
    {
        var sd = pd.Master;
        var st = PetOwnerState.Of(sd);
        if (st.PetId == 0 || st.Pet != pd) return;
        pd.HungryTimer = null;
        if (pd.Record.Intimate <= PetLevels.IntimateNone) return; // You lost the pet already, the rest is irrelevant.
        var db = pd.Db;
        var rate = Conf(data, "pet_hungry_delay_rate", 100);
        var interval = rate != 100 ? db.HungryDelay * rate / 100 : db.HungryDelay;
        pd.Record.Hungry -= db.Fullness;
        if (pd.Record.Hungry < PetLevels.HungryNone)
        {
            Combat.StopAttack(map, pd);
            pd.Record.Hungry = PetLevels.HungryNone;
            SetIntimate(pd, pd.Record.Intimate + db.IntimacyHungry, data);
            if (pd.Record.Intimate <= PetLevels.IntimateNone) pd.Speed = WalkSpeed(pd, data);
            CalcPet(pd, data, first: false);
            SendPetData(map, sd, pd, ChangeStatePet.Intimacy, data);
            interval = 20000; // While starving, it's every 20 seconds
        }
        SendPetData(map, sd, pd, ChangeStatePet.Hunger, data);
        if (Conf(data, "feature.petautofeed", 1) != 0 && pd.Record.Autofeed && pd.Record.Hungry <= Conf(data, "feature.pet_autofeed_rate", 89))
            Food(map, sd, pd, data);
        interval = Math.Max(interval, 1);
        pd.HungryDue = tick + interval;
        if (pd.Map == map) pd.HungryTimer = map.Actor.AddTimer(pd.HungryDue, t => Hungry(map, pd, data, t));
    }

    // Ported from rathena src/map/pet.cpp:1753-1835 (commit 1c33058), GPL-3.0
    /// <summary>pet_ai_sub_hard without attack or loot targets: follow the owner, else walk around.</summary>
    public static void AiHard(MapInstance map, Pet pd, GameData data, long tick)
    {
        var sd = pd.Master;
        if (pd.Map != map || sd.Map != map) return;
        if (tick - pd.LastThinkTime < MinPetThinkTime) return;
        pd.LastThinkTime = tick;
        if (pd.IsAttacking) return;
        if (pd.IsWalking && pd.PathPos <= 2) return; // No thinking when you just started to walk.
        if (pd.Record.Intimate <= PetLevels.IntimateNone)
        {
            RandomWalk(map, pd, tick); // Pet should just... well, random walk.
            return;
        }
        if (!Combat.CheckDistance(sd, pd, pd.Mob.ChaseRange))
        {
            // Master too far, chase.
            if (pd.TargetId != 0) UnlockTarget(map, pd);
            if (pd.IsWalking && pd.TargetTo == sd.Id) return; // Already walking to him
            if (tick - pd.CanMoveTick < 0) return; // Can't move yet.
            pd.Speed = sd.Status.Speed / 2;
            if (pd.Speed == 0) pd.Speed = 1;
            if (!map.WalkToBl(pd, sd, 3, 0)) RandomWalk(map, pd, tick);
            return;
        }
        // Return speed to normal.
        var walk = WalkSpeed(pd, data);
        if (pd.Speed != walk)
        {
            if (pd.IsWalking) return; // Wait until the pet finishes walking back to master.
            pd.Speed = walk;
        }
        // Just walk around.
        if (Combat.CheckDistance(sd, pd, 3)) return; // Already next to master.
        if (pd.IsWalking && Combat.Distance(sd.X - pd.ToX, sd.Y - pd.ToY) <= 3) return; // Already walking to him
        CalcPos(map, pd, sd.X, sd.Y, sd.Dir);
        if (!map.WalkTo(pd, pd.ToX, pd.ToY)) RandomWalk(map, pd, tick);
    }

    // Ported from rathena src/map/pet.cpp:1694-1745 (commit 1c33058), GPL-3.0
    private static bool RandomWalk(MapInstance map, Pet pd, long tick)
    {
        if (pd.NextWalkTime - tick >= 0 || !Combat.CanMove(pd, tick)) return false;
        const int retrycount = 20;
        var d = Math.Max(12 - pd.MoveFailCount, 5);
        for (var i = 0; i < retrycount; i++)
        {
            var x = pd.X + map.Random.Between(-d, d);
            var y = pd.Y + map.Random.Between(-d, d);
            if (map.Cells.Walkable(x, y) && map.WalkTo(pd, x, y))
            {
                pd.MoveFailCount = 0;
                break;
            }
            if (i + 1 >= retrycount)
            {
                pd.MoveFailCount++;
                if (pd.MoveFailCount > 1000)
                {
                    Console.Error.WriteLine($"Pet can't move. Holding position {pd.Id}, class = {pd.Record.Class}");
                    pd.MoveFailCount = 0;
                    pd.CanMoveTick = tick + 60000;
                    return false;
                }
            }
        }
        var c = 0;
        if (pd.Path is { } path)
            foreach (var dir in path)
                c += PathSearchPort.IsDiagonal(dir) ? pd.Speed * PathSearchPort.MoveDiagonalCost / PathSearchPort.MoveCost : pd.Speed;
        pd.NextWalkTime = tick + MinRandomWalkTime + c + map.Random.Between(0, 999);
        return true;
    }

    /// <summary>unit_can_reach_pos(bl, x, y, 0).</summary>
    private static bool CanReachPos(MapInstance map, Unit u, int x, int y)
    {
        if (u.X == x && u.Y == y) return true;
        if (!map.Cells.InBounds(x, y)) return false;
        return PathSearchPort.Search(map.Cells, u.X, u.Y, x, y) is { Count: > 0 };
    }

    // Ported from rathena src/map/unit.cpp:3106-3177 (commit 1c33058), GPL-3.0
    /// <summary>unit_calc_pos: two cells behind the owner (ToX/ToY), with rathena's fallbacks.</summary>
    public static void CalcPos(MapInstance map, Unit u, int tx, int ty, Dir dir)
    {
        var di = (int)dir;
        if (di is < 0 or > 7) return;
        u.ToX = tx;
        u.ToY = ty;
        // 2 cells from Master Position
        var dx = -PathSearchPort.DirX[di] * 2;
        var dy = -PathSearchPort.DirY[di] * 2;
        var x = tx + dx;
        var y = ty + dy;
        if (!CanReachPos(map, u, x, y))
        {
            if (dx > 0) x--; else if (dx < 0) x++;
            if (dy > 0) y--; else if (dy < 0) y++;
            if (!CanReachPos(map, u, x, y))
            {
                int i;
                for (i = 0; i < 12; i++)
                {
                    var k = map.Random.Between(0, 7); // Pick a Random Dir
                    dx = -PathSearchPort.DirX[k] * 2;
                    dy = -PathSearchPort.DirY[k] * 2;
                    x = tx + dx;
                    y = ty + dy;
                    if (CanReachPos(map, u, x, y)) break;
                    if (dx > 0) x--; else if (dx < 0) x++;
                    if (dy > 0) y--; else if (dy < 0) y++;
                    if (CanReachPos(map, u, x, y)) break;
                }
                if (i == 12)
                {
                    x = tx;
                    y = tx; // Exactly Master Position (rathena's typo kept)
                    if (!CanReachPos(map, u, x, y)) return;
                }
            }
        }
        u.ToX = x;
        u.ToY = y;
    }

    // ------------------------------------------------------------------ the pet menu

    // Ported from rathena src/map/pet.cpp:1422-1452 (commit 1c33058), GPL-3.0
    /// <summary>pet_menu (CZ_COMMAND_PET). False when there is no pet to command.</summary>
    public static bool Menu(MapInstance map, Player p, int menu, GameData data)
    {
        var st = PetOwnerState.Of(p);
        if (st.Pet is not { } pd) return false;
        if (st.PetId == 0 || pd.Record.Intimate <= PetLevels.IntimateNone || pd.Record.Incubate) return false; // You lost the pet already.
        switch ((PetMenuCommand)menu)
        {
            case PetMenuCommand.Status: SendPetStatus(p, pd, data); break;
            case PetMenuCommand.Feed: Food(map, p, pd, data); break;
            case PetMenuCommand.Performance: Performance(map, pd, data); break;
            case PetMenuCommand.ReturnToEgg: ReturnEgg(map, p, pd, data); break;
            case PetMenuCommand.Unequip: UnequipItem(map, p, pd, data); break;
        }
        return true;
    }

    // Ported from rathena src/map/pet.cpp:937-945 (commit 1c33058), GPL-3.0
    private static void Performance(MapInstance map, Pet pd, GameData data)
    {
        // unit_stop_walking(pd, USW_NONE, 2000): stop and wait 2 seconds
        Combat.StopWalking(map, pd, StopFlag.None);
        pd.CanMoveTick = Math.Max(pd.CanMoveTick, map.Now + 2000);
        SendPetData(map, null, pd, ChangeStatePet.Performance, data);
    }

    // Ported from rathena src/map/pet.cpp:952-976 (commit 1c33058), GPL-3.0
    /// <summary>pet_return_egg: the egg shows again, the pet is saved in its egg and leaves. False when the egg is gone.</summary>
    public static bool ReturnEgg(MapInstance map, Player p, Pet pd, GameData data)
    {
        var st = PetOwnerState.Of(p);
        var egg = EggSearch(p, pd.Record.PetId);
        if (egg is null) return false;
        egg.Attribute = 0;
        pd.Record.Incubate = true;
        EnterSequence.SendInventory(p, data.Items); // clif_inventorylist (PACKETVER >= 20180704)
        SendPetData(map, p, pd, ChangeStatePet.UpdateEgg, data);
        Free(p, pd); // unit_free(pd, CLR_OUTSIGHT) saves the pet
        StatusNotify.Recalc(p, data);
        st.PetId = 0;
        return true;
    }

    // Ported from rathena src/map/pet.cpp:1634-1689 (commit 1c33058), GPL-3.0
    /// <summary>pet_food: eats one food item; intimacy goes up (down when overfed) and hunger is refilled.</summary>
    public static bool Food(MapInstance map, Player p, Pet pd, GameData data)
    {
        var db = pd.Db;
        var food = SearchInventory(p, db.FoodItem);
        if (food is null)
        {
            p.Send(new ZcFeedPet { Result = 0, ItemId = (uint)db.FoodItem });
            return false;
        }
        InventoryOps.Delete(p, data, food.Index, 1);
        if (pd.Record.Hungry > PetLevels.HungrySatisfied)
        {
            SetIntimate(pd, pd.Record.Intimate + db.IntimacyOverfed, data);
            if (pd.Record.Intimate <= PetLevels.IntimateNone)
            {
                Combat.StopAttack(map, pd);
                pd.Speed = WalkSpeed(pd, data);
            }
        }
        else
        {
            var rate = Conf(data, "pet_friendly_rate", 100);
            var k = rate != 100 ? db.IntimacyFed * rate / 100 : db.IntimacyFed;
            if (pd.Record.Hungry > PetLevels.HungryNeutral)
            {
                k /= 2;
                k = Math.Max(k, 1);
            }
            SetIntimate(pd, pd.Record.Intimate + k, data);
        }
        CalcPet(pd, data, first: false);
        pd.Record.Hungry = Math.Min(pd.Record.Hungry + db.HungerIncrease, PetLevels.HungryStuffed);
        if (pd.Record.Hungry > 100) pd.Record.Hungry = 100;
        SendPetData(map, p, pd, ChangeStatePet.Hunger, data);
        SendPetData(map, p, pd, ChangeStatePet.Intimacy, data);
        p.Send(new ZcFeedPet { Result = 1, ItemId = (uint)db.FoodItem });
        return true;
    }

    // ------------------------------------------------------------------ names and accessories

    // Ported from rathena src/map/pet.cpp:1460-1518, src/char/inter.cpp:1352-1385 and src/common/strlib.cpp:59-91 (commit 1c33058), GPL-3.0
    /// <summary>
    /// pet_change_name + the char server's name check (char_name_option 0 accepts every name) + pet_change_name_ack.
    /// name is the client's bytes as Latin-1. False when the name was refused.
    /// </summary>
    public static bool ChangeName(MapInstance map, Player p, string name, GameData data)
    {
        var pd = PetOf(p);
        if (pd is null || (pd.Record.RenameFlag && Conf(data, "pet_rename", 0) == 0)) return false;
        var nul = name.IndexOf('\0');
        if (nul >= 0) name = name[..nul];
        if (name.Length > 24) name = name[..24];
        foreach (var ch in name)
            if ((ch & 0xe0) == 0 || ch == 0x7f) return false;
        // pet_change_name_ack(sd, name, 1)
        name = string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries)); // normalize_name(name, " ")
        if (name.Length == 0)
        {
            p.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes("Invalid name.") }); // msg_txt 280 (conf/msg_conf/map_msg.conf)
            SendPetStatus(p, pd, data); // so the client knows the change got rejected
            return false;
        }
        pd.Record.Name = name.Length > 23 ? name[..23] : name;
        map.SendArea(pd.X, pd.Y, new ZcAckReqnameallNpc { Gid = pd.Id, UnitName = Name24(pd.Record.Name) }); // clif_name_area
        pd.Record.RenameFlag = true;
        SendPetData(map, null, pd, ChangeStatePet.Accessory, data);
        SendPetStatus(p, pd, data);
        if (EggSearch(p, pd.Record.PetId) is { } egg) egg.Cards[3] |= 1;
        return true;
    }

    // Ported from rathena src/map/clif.cpp:12142-12145 and src/map/pet.cpp:1523-1570 (commit 1c33058), GPL-3.0
    /// <summary>
    /// clif_parse_EquipItem for an IT_PETARMOR item: pet_equipitem. False when the item is no pet accessory (the
    /// normal equip path runs then); true when this path answered.
    /// </summary>
    public static bool TryEquipItem(MapInstance map, Player p, int index, GameData data)
    {
        if (p.Inventory.FirstOrDefault(i => i.Index == index) is not { } it) return false;
        if (data.Items.Get(it.NameId) is not { Type: ItemType.PetArmor }) return false;
        if (!it.Identify) return false; // the normal path sends the failure for unidentified items
        var pd = PetOf(p);
        if (pd is null) return true;
        var db = pd.Db;
        if (db.EquipItem == 0 || it.NameId != db.EquipItem || pd.Record.Equip != 0)
        {
            p.Send(new ZcReqWearEquipAck { Index = (ushort)(index + 2), WearLocation = 0, WItemSpriteNumber = 0, Result = (byte)EquipAck.Fail });
            return true;
        }
        InventoryOps.Delete(p, data, index, 1);
        pd.Record.Equip = it.NameId;
        SetViewData(pd, data);
        SendPetData(map, null, pd, ChangeStatePet.Accessory, data);
        return true;
    }

    // Ported from rathena src/map/pet.cpp:1575-1628 (commit 1c33058), GPL-3.0
    private static bool UnequipItem(MapInstance map, Player p, Pet pd, GameData data)
    {
        if (pd.Record.Equip == 0) return false;
        var nameId = pd.Record.Equip;
        var r = InventoryOps.Add(p, data, new InventoryItem { NameId = nameId, Identify = true }, 1);
        if (r != AddItemResult.Success)
        {
            if (data.Items.Get(nameId) is { } d) p.Send(InventoryOps.PickupAck(new InventoryItem { Index = 0 }, d, 0, (byte)r));
            // On official servers the item is destroyed if you don't have enough space
            if (Conf(data, "pet_unequip_destroy", 1) == 0) return false;
        }
        pd.Record.Equip = 0;
        SetViewData(pd, data);
        SendPetData(map, null, pd, ChangeStatePet.Accessory, data);
        return true;
    }

    // ------------------------------------------------------------------ evolution and autofeed

    // Ported from rathena src/map/clif.cpp:21920-21933 and src/map/pet.cpp:2215-2350 (commit 1c33058), GPL-3.0
    /// <summary>CZ_PET_EVOLUTION: the egg id of the evolved pet. Returns the result sent to the client.</summary>
    public static PetEvolutionResult Evolve(MapInstance map, Player p, int evolvedEggId, GameData data)
    {
        PetEvolutionResult Result(PetEvolutionResult r)
        {
            p.Send(new ZcPetEvolutionResult { Result = (uint)r });
            return r;
        }
        if (data.Pets.Search(evolvedEggId, PetItemType.Egg) is not { } target) return Result(PetEvolutionResult.FailNotPetEgg);
        var petId = target.MobId;
        var st = PetOwnerState.Of(p);
        if (st.Pet is not { } pd) return Result(PetEvolutionResult.FailUnknown);
        if (Conf(data, "feature.petevolution", 1) == 0) return Result(PetEvolutionResult.FailUnknown);
        if (pd.Record.Intimate < PetLevels.IntimateLoyal) return Result(PetEvolutionResult.FailRgFamiliar);
        if (pd.Record.Equip != 0) return Result(PetEvolutionResult.FailRgFamiliar);
        if (!pd.Db.Evolution.TryGetValue(petId, out var evo)) return Result(PetEvolutionResult.FailNotExistCallPet);
        foreach (var (item, amount) in evo.Requirements)
            if (p.Inventory.Where(i => i.NameId == item).Sum(i => i.Amount) < amount)
                return Result(PetEvolutionResult.FailMaterial);
        foreach (var (item, amount) in evo.Requirements)
        {
            var count = amount;
            foreach (var slot in p.Inventory.OrderBy(i => i.Index).ToList())
            {
                var deduction = Math.Min(amount, slot.Amount);
                if (slot.NameId != item) continue;
                InventoryOps.Delete(p, data, slot.Index, deduction);
                count -= deduction;
                if (count == 0) break;
            }
        }
        if (data.Pets.Get(petId) is not { } newData || data.Mobs.Get(petId) is not { } mdb) return PetEvolutionResult.FailUnknown;
        if (EggSearch(p, pd.Record.PetId) is not { } egg) return Result(PetEvolutionResult.FailNotExistCallPet);
        // Virtually delete the old egg, change it, and virtually add it back
        p.Send(new ZcDeleteItemFromBody { DeleteType = 0, Index = (ushort)(egg.Index + 2), Count = 1 });
        egg.NameId = newData.EggItem;
        if (data.Items.Get(egg.NameId) is { } eggData) p.Send(InventoryOps.PickupAck(egg, eggData, 1, 0));
        // Remove the old pet from sight
        StopTimers(pd);
        if (pd.Map == map) map.Remove(pd, VanishType.OutOfSight);
        // Prepare the new pet
        pd.Record.Class = petId;
        pd.Record.EggId = newData.EggItem;
        pd.Mob = mdb;
        pd.Db = newData;
        SetIntimate(pd, newData.IntimacyStart, data);
        if (!pd.Record.RenameFlag) pd.Record.Name = mdb.JapaneseName;
        SetViewData(pd, data);
        Save(p, pd.Record);
        // Spawn it
        map.Add(pd, spawned: true);
        SendPetData(map, p, pd, ChangeStatePet.Init, data);
        SendPetData(map, p, pd, ChangeStatePet.HairStyle, data);
        SendPetData(map, null, pd, ChangeStatePet.Accessory, data);
        SendPetStatus(p, pd, data);
        map.SendArea(p.X, p.Y, new ZcEmotion { Gid = p.Id, Type = EtBest }); // clif_emotion(*sd, ET_BEST)
        StartTimers(map, pd, data);
        Result(PetEvolutionResult.Success);
        EnterSequence.SendInventory(p, data.Items);
        return PetEvolutionResult.Success;
    }

    // Ported from rathena src/map/clif.cpp:17726-17764 (commit 1c33058), GPL-3.0
    /// <summary>CZ_CONFIG CONFIG_PET_AUTOFEED. False when the player cannot use it (nothing is sent then).</summary>
    public static bool SetAutofeed(Player p, bool flag, GameData data)
    {
        var pd = PetOf(p);
        if (pd is null || Conf(data, "feature.petautofeed", 1) == 0 || !pd.Db.AllowAutoFeed) return false;
        pd.Record.Autofeed = flag;
        p.Send(new ZcConfig { ConfigType = ConfigPetAutofeed, Enabled = (uint)(flag ? 1 : 0) });
        return true;
    }

    // ------------------------------------------------------------------ status calculation

    private static readonly ConditionalWeakTable<PetData, ItemData> BonusItems = new();

    /// <summary>
    /// status_calc_pc's pet bonus (status.cpp:4203-4209): the pet_db Script of the pet that is out, as an item script
    /// with no item behind it (run_script(pet_bonus_script, 0, sd->id, 0)). Null when there is none.
    /// </summary>
    public static ItemData? BonusScript(Player p) =>
        PetOf(p) is { Db.Script: { } s } pd && !string.IsNullOrWhiteSpace(s)
            ? BonusItems.GetValue(pd.Db, db => new ItemData { Id = 0, AegisName = "", Name = $"pet {db.MobId}", Script = db.Script })
            : null;
}
