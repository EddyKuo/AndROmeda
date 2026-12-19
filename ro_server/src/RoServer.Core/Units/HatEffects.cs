// Equipment (hat) effects of a unit: the hateffect script command and ZC_EQUIPMENT_EFFECT.
// Ported from rathena src/map/script.cpp:24753-24826 (BUILDIN_FUNC(hateffect), has_hateffect), src/map/clif.cpp:1760
// (clif_spawn), 5138 (clif_getareachar_unit) and 21498-21556 (clif_hat_effects, clif_hat_effect_single), unit.cpp:3495
// and 4214 (the list is new with the unit and emptied by unit_free) (commit 1c33058), GPL-3.0.
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

public static class HatEffects
{
    /// <summary>HAT_EF_MAX (script.hpp:1909-2203): the valid ids are 1 .. HAT_EF_MAX - 1.</summary>
    public const int Max = 267;

    /// <summary>The id is a hat effect hateffect / has_hateffect accept (HAT_EF_MIN &lt; id &lt; HAT_EF_MAX).</summary>
    public static bool Valid(int effect) => effect > 0 && effect < Max;

    private static bool NoCostume(MapInstance? map) => map is { World: { } w } && w.MapFlags.On(map.Name, Battle.Pvp.MfNoCostume);

    /// <summary>
    /// hateffect: adds or removes the effect (nothing when it is already so); a change goes to the area with
    /// clif_hat_effect_single, except for a player who has not loaded a map yet (connect_new): clif_spawn sends the whole
    /// list then. <paramref name="map"/> is the unit's map, null when it is on none.
    /// </summary>
    public static void Set(MapInstance? map, Unit bl, int effect, bool enable)
    {
        var list = bl.HatEffects;
        if (enable)
        {
            if (list.Contains(effect)) return;
            list.Add(effect);
        }
        else if (!list.Remove(effect)) return;
        if (bl is Player { ConnectNew: true } || map is null || NoCostume(map)) return;
        var p = new ZcEquipmentEffect { Aid = (uint)bl.Id, Status = (byte)(enable ? 1 : 0), Effects = [new ZcEquipmentEffectSub { Effect = (ushort)effect }] };
        if (bl is Player { OnMap: false } sp) sp.Send(p); // clif_send AREA: a player out of the blocks gets it SELF (clif.cpp:516-519)
        map.SendArea(bl.X, bl.Y, p);
    }

    /// <summary>clif_hat_effects: the whole list with status 1; null when it is empty or the map has nocostume.</summary>
    public static ZcEquipmentEffect? Packet(MapInstance? map, Unit bl)
    {
        if (bl.HatEffects.Count == 0 || NoCostume(map)) return null;
        return new ZcEquipmentEffect
        {
            Aid = (uint)bl.Id, Status = 1, Effects = [.. bl.HatEffects.Select(e => new ZcEquipmentEffectSub { Effect = (ushort)e })],
        };
    }

    /// <summary>clif_spawn (clif.cpp:1760): clif_hat_effects(bl, AREA, bl), the unit itself included.</summary>
    public static void Spawned(MapInstance map, Unit bl)
    {
        if (Packet(map, bl) is { } p) map.SendArea(bl.X, bl.Y, p);
    }

    /// <summary>clif_getareachar_unit (clif.cpp:5138): clif_hat_effects(bl, SELF, viewer).</summary>
    public static void Seen(MapInstance map, Player viewer, Unit bl)
    {
        if (Packet(map, bl) is { } p) viewer.Send(p);
    }
}
