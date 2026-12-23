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

    /// <summary>
    /// The saved fields are equal: every column of item, item_card and item_option. DbId and Index are left out (the row's
    /// own id; the slot is not stored). A field added to this class belongs here too (SavedFieldsTests).
    /// </summary>
    public bool SameSavedFields(InventoryItem o) =>
        NameId == o.NameId && Amount == o.Amount && Equip == o.Equip && Identify == o.Identify && Refine == o.Refine
        && Attribute == o.Attribute && CrafterCharId == o.CrafterCharId && ExpireTime == o.ExpireTime && Favorite == o.Favorite
        && Bound == o.Bound && UniqueId == o.UniqueId && EquipSwitch == o.EquipSwitch && EnchantGrade == o.EnchantGrade
        && Cards.AsSpan().SequenceEqual(o.Cards) && SameOptions(Options, o.Options);

    private static bool SameOptions(ItemOption[] a, ItemOption[] b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
            if (a[i].Id != b[i].Id || a[i].Value != b[i].Value || a[i].Param != b[i].Param) return false;
        return true;
    }

    /// <summary>Puts every field of a Clone back (EconomyCommit's roll-back keeps the objects others hold).</summary>
    internal void CopyFrom(InventoryItem o)
    {
        DbId = o.DbId; Index = o.Index; NameId = o.NameId; Amount = o.Amount; Equip = o.Equip; Identify = o.Identify;
        Refine = o.Refine; Attribute = o.Attribute; Cards = (int[])o.Cards.Clone(); CrafterCharId = o.CrafterCharId;
        Options = o.Options.Select(x => new ItemOption { Id = x.Id, Value = x.Value, Param = x.Param }).ToArray();
        ExpireTime = o.ExpireTime; Favorite = o.Favorite; Bound = o.Bound; UniqueId = o.UniqueId; EquipSwitch = o.EquipSwitch;
        EnchantGrade = o.EnchantGrade;
    }
}
