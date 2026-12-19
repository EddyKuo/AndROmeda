// One item stack in a container (table item + item_card + item_option, db/migrations/0001 D1, D2).
namespace RoServer.Core.Items;

public sealed class ItemOption
{
    public short Id { get; set; }
    public short Value { get; set; }
    public byte Param { get; set; }
}

public sealed class InventoryItem
{
    /// <summary>item.id; 0 until saved.</summary>
    public long DbId { get; set; }
    /// <summary>Server-side inventory index; the client sees Index + 2 (clif.cpp client_index).</summary>
    public int Index { get; set; }
    public int NameId { get; set; }
    public int Amount { get; set; }
    /// <summary>Equipped position bits (EquipPos), 0 when not worn.</summary>
    public uint Equip { get; set; }
    public bool Identify { get; set; } = true;
    public byte Refine { get; set; }
    public byte Attribute { get; set; }
    public int[] Cards { get; set; } = new int[4];
    public int? CrafterCharId { get; set; }
    public ItemOption[] Options { get; set; } = [];
    public DateTime? ExpireTime { get; set; }
    public bool Favorite { get; set; }
    public byte Bound { get; set; }
    public long UniqueId { get; set; }
    public uint EquipSwitch { get; set; }
    public byte EnchantGrade { get; set; }

    public InventoryItem Clone()
    {
        var c = (InventoryItem)MemberwiseClone();
        c.Cards = (int[])Cards.Clone();
        c.Options = Options.Select(o => new ItemOption { Id = o.Id, Value = o.Value, Param = o.Param }).ToArray();
        return c;
    }
}
