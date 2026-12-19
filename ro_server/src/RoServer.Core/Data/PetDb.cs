// db/re/pet_db.yml and its imports (PET_DB). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/pet.hpp s_pet_db / s_pet_evo_data, src/map/pet.cpp PetDatabase::parseBodyNode 47-485
//   (defaults and caps), pet_db_search 896-914.
// Scripts stay text: the Host compiles and runs them through the item script runner (PRD §6.4 S4).
// Left out: the "invalidWarning" messages (an entry with an unknown mob or item is skipped silently).
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>s_pet_evo_data: the mob a pet evolves into and the items it costs.</summary>
public sealed class PetEvolution
{
    public int TargetMobId { get; init; }
    public Dictionary<int, int> Requirements { get; } = new();
}

/// <summary>s_pet_db.</summary>
public sealed class PetData
{
    /// <summary>class_: the monster id.</summary>
    public int MobId { get; init; }
    /// <summary>itemID: the lure (TameItem), 0 when the pet cannot be tamed with an item.</summary>
    public int TameItem { get; set; }
    public int EggItem { get; set; }
    /// <summary>AcceID.</summary>
    public int EquipItem { get; set; }
    public int FoodItem { get; set; }
    /// <summary>fullness: hunger lost every HungryDelay.</summary>
    public int Fullness { get; set; }
    /// <summary>hungry_delay in milliseconds.</summary>
    public int HungryDelay { get; set; } = 60000;
    public int HungerIncrease { get; set; } = 20;
    /// <summary>r_hungry.</summary>
    public int IntimacyFed { get; set; } = 50;
    /// <summary>r_full.</summary>
    public int IntimacyOverfed { get; set; } = -100;
    /// <summary>intimate: the intimacy a new pet starts with.</summary>
    public int IntimacyStart { get; set; } = 250;
    /// <summary>die.</summary>
    public int IntimacyOwnerDie { get; set; } = -20;
    /// <summary>hungry_intimacy_dec.</summary>
    public int IntimacyHungry { get; set; } = -5;
    /// <summary>capture: 10000 = 100%.</summary>
    public int CaptureRate { get; set; }
    /// <summary>s_perfor.</summary>
    public bool SpecialPerformance { get; set; } = true;
    public int AttackRate { get; set; } = 10001;
    public int RetaliateRate { get; set; } = 10001;
    public int ChangeTargetRate { get; set; } = 10001;
    public bool AllowAutoFeed { get; set; }
    /// <summary>pet_bonus_script, run by status_calc_pc while the pet is out.</summary>
    public string? Script { get; set; }
    /// <summary>pet_support_script, run when the pet hatches if pet_status_support is on.</summary>
    public string? SupportScript { get; set; }
    public Dictionary<int, PetEvolution> Evolution { get; } = new();
}

public enum PetItemType { Catch, Egg, Equip, Food }

public sealed class PetDb
{
    private readonly Dictionary<int, PetData> _pets = new();
    /// <summary>Load order: pet_db_search walks the database in key order (std::map in TypesafeYamlDatabase).</summary>
    public PetData? Get(int mobId) => _pets.GetValueOrDefault(mobId);
    public IEnumerable<PetData> All => _pets.Values.OrderBy(p => p.MobId);
    public int Count => _pets.Count;

    // Ported from rathena src/map/pet.cpp:896-914 (commit 1c33058), GPL-3.0
    /// <summary>pet_db_search: the first pet (by mob id) whose item of that kind is key.</summary>
    public PetData? Search(int key, PetItemType type)
    {
        foreach (var p in All)
        {
            var v = type switch
            {
                PetItemType.Catch => p.TameItem,
                PetItemType.Egg => p.EggItem,
                PetItemType.Equip => p.EquipItem,
                _ => p.FoodItem,
            };
            if (v == key) return p;
        }
        return null;
    }

    public static PetDb Load(RathenaPaths paths, MobDb mobs, ItemDb items)
    {
        var db = new PetDb();
        foreach (var n in Bodies(paths, "db/pet_db.yml", "PET_DB")) db.Parse(n, mobs, items);
        return db;
    }

    /// <summary>For tests: a database built in code.</summary>
    public void Add(PetData pet) => _pets[pet.MobId] = pet;

    // Ported from rathena src/map/pet.cpp:47-485 (commit 1c33058), GPL-3.0
    private void Parse(YamlMappingNode n, MobDb mobs, ItemDb items)
    {
        if (Str(n, "Mob") is not { } mobName || mobs.Get(mobName) is not { } mob) return;
        var exists = _pets.TryGetValue(mob.Id, out var pet);
        if (!exists)
        {
            if (!Has(n, "EggItem") || !Has(n, "Fullness") || !Has(n, "CaptureRate")) return;
            pet = new PetData { MobId = mob.Id };
        }
        int? ItemId(string key)
        {
            if (!Has(n, key)) return null;
            return items.Get(Str(n, key) ?? "")?.Id ?? -1;
        }
        if (ItemId("TameItem") is { } tame) { if (tame < 0) return; pet!.TameItem = tame; }
        if (ItemId("EggItem") is { } egg) { if (egg < 0) return; pet!.EggItem = egg; }
        if (ItemId("EquipItem") is { } equip) { if (equip < 0) return; pet!.EquipItem = equip; }
        if (ItemId("FoodItem") is { } food) { if (food < 0) return; pet!.FoodItem = food; }
        if (Has(n, "Fullness")) pet!.Fullness = Math.Min(Int(n, "Fullness"), 100);
        if (Has(n, "HungryDelay")) pet!.HungryDelay = Int(n, "HungryDelay") * 1000;
        if (Has(n, "HungerIncrease")) pet!.HungerIncrease = Int(n, "HungerIncrease");
        if (Has(n, "IntimacyStart")) pet!.IntimacyStart = Math.Min(Int(n, "IntimacyStart"), 10000);
        if (Has(n, "IntimacyFed")) pet!.IntimacyFed = Int(n, "IntimacyFed");
        if (Has(n, "IntimacyOverfed")) pet!.IntimacyOverfed = Int(n, "IntimacyOverfed");
        if (Has(n, "IntimacyHungry")) pet!.IntimacyHungry = Int(n, "IntimacyHungry");
        if (Has(n, "IntimacyOwnerDie")) pet!.IntimacyOwnerDie = Int(n, "IntimacyOwnerDie");
        if (Has(n, "CaptureRate")) pet!.CaptureRate = Math.Min(Int(n, "CaptureRate"), 10000);
        if (Has(n, "SpecialPerformance")) pet!.SpecialPerformance = Bool(n, "SpecialPerformance");
        if (Has(n, "AttackRate")) pet!.AttackRate = Math.Min(Int(n, "AttackRate"), 10000);
        if (Has(n, "RetaliateRate")) pet!.RetaliateRate = Math.Min(Int(n, "RetaliateRate"), 10000);
        if (Has(n, "ChangeTargetRate")) pet!.ChangeTargetRate = Math.Min(Int(n, "ChangeTargetRate"), 10000);
        if (Has(n, "AllowAutoFeed")) pet!.AllowAutoFeed = Bool(n, "AllowAutoFeed");
        if (Has(n, "Script")) pet!.Script = Str(n, "Script");
        if (Has(n, "SupportScript")) pet!.SupportScript = Str(n, "SupportScript");
        if (n.Children.TryGetValue(new YamlScalarNode("Evolution"), out var evoNode) && evoNode is YamlSequenceNode evos)
        {
            foreach (var e in evos.Children.OfType<YamlMappingNode>())
            {
                if (Str(e, "Target") is not { } target || mobs.Get(target) is not { } tmob) return;
                if (!e.Children.TryGetValue(new YamlScalarNode("ItemRequirements"), out var reqNode) || reqNode is not YamlSequenceNode reqs) return;
                if (!pet!.Evolution.TryGetValue(tmob.Id, out var evo)) evo = new PetEvolution { TargetMobId = tmob.Id };
                foreach (var r in reqs.Children.OfType<YamlMappingNode>())
                {
                    if (items.Get(Str(r, "Item") ?? "") is not { } item) return;
                    var amount = Int(r, "Amount");
                    if (amount > 30000) return; // MAX_AMOUNT
                    evo.Requirements[item.Id] = amount;
                }
                pet.Evolution[tmob.Id] = evo;
            }
        }
        if (!exists) _pets[mob.Id] = pet!;
    }
}
