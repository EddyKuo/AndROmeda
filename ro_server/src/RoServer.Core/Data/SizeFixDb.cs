// db/size_fix.yml with its Renewal and import files. Ported from rathena
// src/map/status.cpp SizeFixDatabase::parseBodyNode 501-583 and struct
// s_sizefix_db (status.hpp:142-145) (commit 1c33058), GPL-3.0.
using static RoServer.Core.Data.RathenaYaml;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Data;

/// <summary>Weapon attack % against SZ_SMALL, SZ_MEDIUM, SZ_BIG.</summary>
public sealed record SizeFix(int Small, int Medium, int Large)
{
    public int this[int size] => size switch { 0 => Small, 1 => Medium, 2 => Large, _ => 100 };
}

public sealed class SizeFixDb
{
    private readonly Dictionary<int, SizeFix> _byWeapon = new();

    /// <summary>The entry for a W_* type, or null when the file has none (rathena leaves atkmods unchanged).</summary>
    public SizeFix? Find(int weaponType) => _byWeapon.GetValueOrDefault(weaponType);

    public static SizeFixDb Load(RathenaPaths paths) => Load(paths, RathenaConstants.WeaponTypes(paths));

    public static SizeFixDb Load(RathenaPaths paths, IReadOnlyDictionary<string, int> weaponTypes)
    {
        var db = new SizeFixDb();
        foreach (var node in Bodies(paths, "db/size_fix.yml", "SIZE_FIX_DB"))
        {
            if (Str(node, "Weapon") is not { } name) continue;
            if (!weaponTypes.TryGetValue("W_" + name, out var w) || w < WFist || w > W2hStaff) continue; // invalidWarning, skipped
            var old = db._byWeapon.GetValueOrDefault(w);
            // A missing size keeps the earlier value, or 100 for a new entry; values above 100 become 100.
            int Size(string key, int? prev) => Has(node, key) ? Math.Min(Int(node, key), 100) : prev ?? 100;
            db._byWeapon[w] = new SizeFix(Size("Small", old?.Small), Size("Medium", old?.Medium), Size("Large", old?.Large));
        }
        return db;
    }
}
