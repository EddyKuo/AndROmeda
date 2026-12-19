// ItemDatabase::create_item_link for a plain item (refine 0, grade 0, no cards, no options): the item link the client
// draws from a chat line. Ported from rathena (commit 1c33058), GPL-3.0: src/map/itemdb.cpp:1283-1382 (the
// PACKETVER >= 20200724 separators and the <ITEML> tag of PACKETVER >= 20160113), 3253-3264 itemdb_isequip2;
// src/common/utilities.cpp:125-128 string_left_pad, 146-163 base62_encode.
using System.Text;
using RoServer.Core.Data;

namespace RoServer.Core.Items;

public static class ItemLink
{
    private const string Base62 = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";

    /// <summary>util::base62_encode: 0 gives "".</summary>
    public static string Base62Encode(uint val)
    {
        var sb = new StringBuilder();
        while (val != 0)
        {
            sb.Insert(0, Base62[(int)(val % 62)]);
            val /= 62;
        }
        return sb.ToString();
    }

    /// <summary>util::string_left_pad.</summary>
    private static string Pad(string s, int num) => s.Length >= num ? s : new string('0', num - s.Length) + s;

    /// <summary>MAX_SLOTS (mmo.hpp): the card slots a link lists.</summary>
    private const int MaxSlots = 4;

    /// <summary>create_item_link(data): feature.itemlink (default on) gives the tag, else "name[slots]" for equipment.</summary>
    public static string Create(ItemData d, BattleConfig bc)
    {
        if (bc.Get("feature.itemlink", 1) != 0)
        {
            var sb = new StringBuilder("<ITEML>");
            sb.Append(Pad(Base62Encode((uint)d.Locations), 5));
            sb.Append(d.IsEquip ? '1' : '0');
            sb.Append(Base62Encode((uint)d.Id));
            // refine 0: no "%" part
            if (d.IsEquip) sb.Append('&').Append(Pad(Base62Encode((uint)d.View), 2)); // PACKETVER >= 20161116: id->look
            sb.Append('\'').Append(Pad(Base62Encode(0), 2)); // PACKETVER >= 20200724: enchantgrade
            for (var i = 0; i < MaxSlots; i++) sb.Append(')').Append(Pad(Base62Encode(0), 2)); // card_sep ")"
            // no random options
            sb.Append("</ITEML>");
            if (d.IsEquip && d.Slots == 0) sb.Append(" [0]");
            return sb.ToString();
        }
        // itemlinks disabled: the name, then the slots of equipment (no refine)
        return d.IsEquip ? $"{d.Name}[{d.Slots}]" : d.Name;
    }
}
