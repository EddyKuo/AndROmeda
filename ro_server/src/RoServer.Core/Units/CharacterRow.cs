// A character's saved state, one row of the "char" table (db/migrations/0001).
// Field meanings follow rathena's `char` table (upstream/rathena/sql-files/main.sql:209-300).
namespace RoServer.Core.Units;

public sealed class CharacterRow
{
    public int CharId { get; set; }
    public int AccountId { get; set; }
    public short CharNum { get; set; }
    public string Name { get; set; } = "";
    public short Class { get; set; }
    public short BaseLevel { get; set; } = 1;
    public short JobLevel { get; set; } = 1;
    public long BaseExp { get; set; }
    public long JobExp { get; set; }
    public int Zeny { get; set; }
    public short Str { get; set; } = 1;
    public short Agi { get; set; } = 1;
    public short Vit { get; set; } = 1;
    public short Int { get; set; } = 1;
    public short Dex { get; set; } = 1;
    public short Luk { get; set; } = 1;
    public short Pow { get; set; }
    public short Sta { get; set; }
    public short Wis { get; set; }
    public short Spl { get; set; }
    public short Con { get; set; }
    public short Crt { get; set; }
    public int MaxHp { get; set; }
    public int Hp { get; set; }
    public int MaxSp { get; set; }
    public int Sp { get; set; }
    public int MaxAp { get; set; }
    public int Ap { get; set; }
    public int StatusPoint { get; set; }
    public int SkillPoint { get; set; }
    public int TraitPoint { get; set; }
    public int Option { get; set; }
    public short Karma { get; set; }
    public short Manner { get; set; }
    public int? PartyId { get; set; }
    public int? GuildId { get; set; }
    public short Hair { get; set; }
    public short HairColor { get; set; }
    public short ClothesColor { get; set; }
    public short Body { get; set; }
    public short Weapon { get; set; }
    public short Shield { get; set; }
    public short HeadTop { get; set; }
    public short HeadMid { get; set; }
    public short HeadBottom { get; set; }
    public short Robe { get; set; }
    public string LastMap { get; set; } = "";
    public short LastX { get; set; }
    public short LastY { get; set; }
    public string SaveMap { get; set; } = "";
    public short SaveX { get; set; }
    public short SaveY { get; set; }
    public short Rename { get; set; }
    public DateTime? DeleteDate { get; set; }
    public int Moves { get; set; }
    public short Font { get; set; }
    public string Sex { get; set; } = "M";
    public short HotkeyRowshift { get; set; }
    public short HotkeyRowshift2 { get; set; }
    public int TitleId { get; set; }
    public bool ShowEquip { get; set; }
    /// <summary>disable_call (main.sql:287): /call is off, the call skills pass this character by.</summary>
    public bool DisableCall { get; set; }
    public short InventorySlots { get; set; } = 100;
    public short BodyDirection { get; set; }
    // M5: marriage, adoption and clan (char partner_id, father, mother, child, clan_id; null or 0 = none)
    public int? PartnerId { get; set; }
    public int? Father { get; set; }
    public int? Mother { get; set; }
    public int? Child { get; set; }
    public int? ClanId { get; set; }
    /// <summary>status.fame: Blacksmith / Alchemist / Taekwon fame points (Social/Fame.cs).</summary>
    public int Fame { get; set; }

    public CharacterRow Clone() => (CharacterRow)MemberwiseClone();
}
