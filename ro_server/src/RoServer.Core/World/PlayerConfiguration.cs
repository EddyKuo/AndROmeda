// CZ_CONFIG (0x02d8): the configuration checkboxes of the client. Ported from rathena clif_parse_configuration
// (src/map/clif.cpp:17726-17764, e_config_type clif.hpp:719-726, commit 1c33058), GPL-3.0.
// CONFIG_OPEN_EQUIPMENT_WINDOW and CONFIG_CALL go to the char row (show_equip, disable_call), the autofeeds to the pet
// and the homunculus. Every accepted change is answered with ZC_CONFIG (clif_configuration).
// Left out: CONFIG_DISABLE_SHOWCOSTUMES (no disable_showcostumes column and no pc_set_costume_view yet; the request
// is ignored, so the client keeps seeing it off as the login sends it).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.World;

public static class PlayerConfiguration
{
    public const uint OpenEquipmentWindow = 0, Call = 1, PetAutofeed = 2, HomunculusAutofeed = 3, DisableShowcostumes = 5;

    /// <summary>clif_parse_configuration. False when the request is refused or unknown (nothing is sent back).</summary>
    public static bool Set(Player p, uint type, bool flag, GameData data)
    {
        switch (type)
        {
            case OpenEquipmentWindow:
                p.Character.ShowEquip = flag;
                break;
            case Call:
                p.Character.DisableCall = flag;
                break;
            case PetAutofeed:
                return PetPort.SetAutofeed(p, flag, data); // sends its own ZC_CONFIG
            case HomunculusAutofeed:
                // no homunculus, or a vaporized one (clif.cpp:17745-17748)
                if (p.Homun is not { } hd || hd.Vaporize != HomState.Active || data.Battle.Get("feature.homunculus_autofeed", 1) == 0)
                    return false;
                hd.Autofeed = flag;
                break;
            default:
                return false; // ShowWarning: unknown configuration type
        }
        p.Send(new ZcConfig { ConfigType = type, Enabled = flag ? 1u : 0u });
        return true;
    }
}
