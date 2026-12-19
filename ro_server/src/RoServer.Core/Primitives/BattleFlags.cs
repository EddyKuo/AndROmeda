// Battle flags and battle check targets. Values from rathena src/map/battle.hpp (commit 1c33058):
//   e_battle_flag 43-58, e_battle_check_target 60-80.
// Files that used to declare their own copies read these through "using static".
namespace RoServer.Core.Primitives;

public static class BattleFlags
{
    // ---- e_battle_flag (battle.hpp:43-58) ----
    public const int BfWeapon = 0x0001;
    public const int BfMagic = 0x0002;
    public const int BfMisc = 0x0004;
    public const int BfShort = 0x0010;
    public const int BfLong = 0x0040;
    public const int BfSkill = 0x0100;
    public const int BfNormal = 0x0200;
    /// <summary>BF_WEAPONMASK = BF_WEAPON|BF_MAGIC|BF_MISC.</summary>
    public const int BfWeaponMask = BfWeapon | BfMagic | BfMisc;
    /// <summary>BF_RANGEMASK = BF_SHORT|BF_LONG.</summary>
    public const int BfRangeMask = BfShort | BfLong;
    /// <summary>BF_SKILLMASK = BF_SKILL|BF_NORMAL.</summary>
    public const int BfSkillMask = BfSkill | BfNormal;

    // ---- e_battle_check_target (battle.hpp:60-80) ----
    public const int BctNoOne = 0x000000;
    public const int BctSelf = 0x010000;
    public const int BctEnemy = 0x020000;
    public const int BctParty = 0x040000;
    /// <summary>BCT_GUILDALLY: only allies, not guildmates.</summary>
    public const int BctGuildAlly = 0x080000;
    public const int BctNeutral = 0x100000;
    /// <summary>BCT_SAMEGUILD: guildmates, not guild allies.</summary>
    public const int BctSameGuild = 0x200000;
    public const int BctAll = 0x3F0000;
    /// <summary>BCT_WOS: except self and your master.</summary>
    public const int BctWos = 0x400000;
    /// <summary>BCT_GUILD = BCT_SAMEGUILD|BCT_GUILDALLY.</summary>
    public const int BctGuild = BctSameGuild | BctGuildAlly;
    /// <summary>BCT_NOENEMY = BCT_ALL&amp;~BCT_ENEMY.</summary>
    public const int BctNoEnemy = BctAll & ~BctEnemy;
}
