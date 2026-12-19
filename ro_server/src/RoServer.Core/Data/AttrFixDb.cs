// db/attr_fix.yml with its Renewal and import files (db/re/attr_fix.yml,
// db/import/attr_fix.yml). Ported from rathena src/map/status.cpp
// AttributeDatabase::parseBodyNode 15778-15818 and getAttribute 15828-15833,
// table and clear() from status.hpp:158-175 (commit 1c33058), GPL-3.0.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

public sealed class AttrFixDb
{
    /// <summary>map.hpp: MAX_ELE_LEVEL 4, ELE_MAX 11 (ELE_NEUTRAL 0 .. ELE_UNDEAD 9, ELE_ALL 10).</summary>
    public const int MaxEleLevel = 4, EleMax = 11, EleAll = 10;

    /// <summary>map.hpp:409 um_eleid2elename.</summary>
    public static readonly IReadOnlyList<string> ElementNames =
        ["Neutral", "Water", "Earth", "Fire", "Wind", "Poison", "Holy", "Dark", "Ghost", "Undead"];

    private readonly short[,,] _table = new short[MaxEleLevel, EleMax, EleMax];

    public AttrFixDb()
    {
        // AttributeDatabase::clear: every cell 100
        for (var l = 0; l < MaxEleLevel; l++)
            for (var a = 0; a < EleMax; a++)
                for (var d = 0; d < EleMax; d++)
                    _table[l, a, d] = 100;
    }

    public static AttrFixDb Load(RathenaPaths paths)
    {
        var db = new AttrFixDb();
        foreach (var node in Bodies(paths, "db/attr_fix.yml", "ATTRIBUTE_DB"))
        {
            if (!Has(node, "Level")) continue;
            var level = Int(node, "Level");
            if (level < 1 || level > MaxEleLevel) continue; // invalidWarning, skipped
            for (var atk = 0; atk < ElementNames.Count; atk++)
            {
                if (Map(node, ElementNames[atk]) is not { } eleNode) continue;
                for (var def = 0; def < ElementNames.Count; def++)
                {
                    if (!Has(eleNode, ElementNames[def])) continue;
                    db._table[level - 1, atk, def] = (short)Math.Clamp(Int(eleNode, ElementNames[def]), -100, 200);
                }
            }
        }
        return db;
    }

    /// <summary>AttributeDatabase::getAttribute: the % for an attack element against a defense element and level; 100 when out of range.</summary>
    public int Get(int level, int atkEle, int defEle)
    {
        if (atkEle < 0 || atkEle >= EleMax || defEle < 0 || defEle >= EleMax || level < 1 || level > MaxEleLevel) return 100;
        return _table[level - 1, atkEle, defEle];
    }
}
