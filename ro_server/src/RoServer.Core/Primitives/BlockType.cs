// enum bl_type, rathena src/map/map.hpp:292-309 (commit 1c33058): the block list types battle_config masks and the
// skill_damage map flag's caster list use. Battle/BattleContract.cs BlType takes its values from here.
namespace RoServer.Core.Primitives;

public static class BlockType
{
    public const int BlPc = 0x001, BlMob = 0x002, BlPet = 0x004, BlHom = 0x008, BlMer = 0x010, BlItem = 0x020,
        BlSkill = 0x040, BlNpc = 0x080, BlChat = 0x100, BlElem = 0x200;
    public const int BlAll = 0xFFF;
    /// <summary>BL_CHAR = BL_PC|BL_MOB|BL_HOM|BL_MER|BL_ELEM.</summary>
    public const int BlChar = BlPc | BlMob | BlHom | BlMer | BlElem;
}
