// Ported from rathena src/map/clif.cpp:11247-11291 (clif_parse_HotkeyRowShift, clif_parse_Hotkey) (commit 1c33058), GPL-3.0
// PACKETVER 20260219 takes the 0x0b21 / 0x0b22 forms: a tab (0 or 1) of MAX_HOTKEYS 38 keys each, MAX_HOTKEYS_DB 76.
// Left out: nothing (HOTKEY_SAVING is on in rathena's default config).
namespace RoServer.Core.Units;

/// <summary>Changes to the shortcut bar the client asks for. Run on the player's map queue.</summary>
public static class HotkeyOps
{
    public const int MaxHotkeys = 38, MaxHotkeysDb = MaxHotkeys * 2; // mmo.hpp

    /// <summary>clif_parse_Hotkey: a key gets an item or skill; id 0 empties it.</summary>
    public static bool Set(Player p, int tab, int index, bool isSkill, int id, int count)
    {
        var idx = index + tab * MaxHotkeys;
        if (idx < 0 || idx >= MaxHotkeysDb) return false;
        p.Hotkeys.RemoveAll(h => h.Slot == idx);
        if (id != 0) // an empty key is the zero row in rathena; keep no row for it here
            p.Hotkeys.Add(new Hotkey { Slot = idx, IsSkill = isSkill, Id = id, Level = count });
        return true;
    }

    /// <summary>clif_parse_HotkeyRowShift: which row of the bar is shown, per tab.</summary>
    public static void RowShift(Player p, int tab, int rowshift)
    {
        if (tab == 0) p.Character.HotkeyRowshift = (short)rowshift;
        else p.Character.HotkeyRowshift2 = (short)rowshift;
    }
}
