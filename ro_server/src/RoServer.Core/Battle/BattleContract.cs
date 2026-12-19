// Shared contract for the M2 combat work, written before the work was split
// between agents. Owners:
//  - WeaponAttack.Calc ............ Battle agent (Battle/WeaponAttack.cs, Data/AttrFixDb.cs, Data/SizeFixDb.cs)
//  - Mob, spawns, AI, unit_attack . Mob agent (Units/Mob*.cs, World/Spawner.cs, Battle/Combat.cs)
//  - Experience, floor items ...... Reward agent (Status/Experience.cs, Items/FloorItems.cs)
// Change a signature here only with the orchestrator; adding members is fine.
using RoServer.Core.Data;
using RoServer.Core.Units;

using RoServer.Core.Primitives;

namespace RoServer.Core.Battle;

/// <summary>map.hpp e_bl_type values used by battle_config masks.</summary>
public enum BlType
{
    Pc = BlockType.BlPc, Mob = BlockType.BlMob, Pet = BlockType.BlPet, Hom = BlockType.BlHom, Mer = BlockType.BlMer,
    Item = BlockType.BlItem, Skill = BlockType.BlSkill, Npc = BlockType.BlNpc, Chat = BlockType.BlChat, Elem = BlockType.BlElem,
}

/// <summary>clif.hpp e_damage_type.</summary>
public enum DamageType : byte { Normal = 0, PickupItem, SitDown, StandUp, Endure, Splash, Single, Repeat, MultiHit, MultiHitEndure, Critical, LuckyDodge, Touch, MultiHitCritical, SplashEndure }

/// <summary>battle.hpp damage_lv.</summary>
public enum DamageLevel : byte { None, Lucky, Flee, Miss, Block, Def }

/// <summary>
/// What battle formulas need to know about one side (rathena status_data plus block_list type and level).
/// Built by BattleUnit.Of(Player) (battle agent) and BattleUnit.Of(Mob) (mob agent).
/// </summary>
public sealed record BattleUnit(
    Unit Unit, BlType Type, StatusData Status, int Level, int Race, int DefElement, int ElementLevel, int Size,
    int TargetedCount = 0, Player? Player = null)
{
    /// <summary>status_data.mode (e_mode bits, same values as Data.MobMode); players have none of the MD_IGNORE* bits.</summary>
    public uint Mode { get; init; }
    /// <summary>mob_data.damagetaken (mob_db DamageTaken, %); 100 for anything that is not a monster.</summary>
    public int DamageTaken { get; init; } = 100;
}

/// <summary>rathena struct Damage, the parts a normal attack fills.</summary>
public sealed record Damage(long Damage1, long Damage2, DamageType Type, DamageLevel Level, int Div, int Amotion, int Dmotion)
{
    public long Total => Damage1 + Damage2;
    /// <summary>e_battle_flag bits (BF_WEAPON, BF_SKILL, BF_SHORT / BF_LONG...): skills need them (M6-1).</summary>
    public int Flag { get; init; }
    /// <summary>struct Damage blewcount (skill_get_blewcount, changed by modifyDamageData).</summary>
    public int Blewcount { get; init; }
}

/// <summary>Random source for battle rolls; tests pass a scripted one.</summary>
public interface IBattleRandom
{
    /// <summary>rnd() % n, 0 &lt;= result &lt; n.</summary>
    int Next(int n);
}

public sealed class SharedBattleRandom : IBattleRandom
{
    public static readonly SharedBattleRandom Instance = new();
    public int Next(int n) => n <= 0 ? 0 : Random.Shared.Next(n);
}
