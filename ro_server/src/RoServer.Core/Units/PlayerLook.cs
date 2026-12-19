// A player's look (hair, colours, headgear sprites, body style): pc_changelook and the player part of clif_changelook.
// Ported from rathena src/map/pc.cpp:11112-11173 (pc_changelook) and src/map/clif.cpp:3964-4089 (clif_changelook (the LOOK_*
// cases for a player and the AREA / SELF choice)), commit 1c33058, GPL-3.0.
// Left out: the guild window update of a new hair style or colour (intif_guild_change_memberinfo GMI_HAIR /
// GMI_HAIR_COLOR); sd->setlook_head_* / setlook_robe, which keep a script-set headgear look through status_calc_pc
// (the headgear look here is recomputed from the equipment, Player.RefreshLook); LOOK_BASE and disguises.
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Units;

public static class PlayerLook
{
    /// <summary>enum _look (map.hpp:594-612); the values live in Primitives/LookType.cs.</summary>
    public const int LookBase = LookType.LookBase, LookHair = LookType.LookHair, LookWeapon = LookType.LookWeapon,
        LookHeadBottom = LookType.LookHeadBottom, LookHeadTop = LookType.LookHeadTop, LookHeadMid = LookType.LookHeadMid,
        LookHairColor = LookType.LookHairColor, LookClothesColor = LookType.LookClothesColor, LookShield = LookType.LookShield,
        LookShoes = LookType.LookShoes, LookBody = LookType.LookBody, LookResetCostumes = LookType.LookResetCostumes,
        LookRobe = LookType.LookRobe, LookBody2 = LookType.LookBody2;

    /// <summary>battle_config min/max_hair_style, min/max_hair_color, min/max_cloth_color (battle.cpp:8544-8549).</summary>
    public static (int Min, int Max) HairStyles(GameData data) => (data.Battle.Get("min_hair_style", 0), data.Battle.Get("max_hair_style", 23));
    public static (int Min, int Max) HairColors(GameData data) => (data.Battle.Get("min_hair_color", 0), data.Battle.Get("max_hair_color", 9));
    public static (int Min, int Max) ClothColors(GameData data) => (data.Battle.Get("min_cloth_color", 0), data.Battle.Get("max_cloth_color", 4));

    /// <summary>getlook: the stored value of a look type; -1 for one that is not kept (LOOK_BASE, LOOK_SHOES, ...).</summary>
    public static int Get(Player sd, int type)
    {
        var c = sd.Character;
        return type switch
        {
            LookHair => c.Hair,
            LookWeapon => c.Weapon,
            LookHeadBottom => c.HeadBottom,
            LookHeadTop => c.HeadTop,
            LookHeadMid => c.HeadMid,
            LookHairColor => c.HairColor,
            LookClothesColor => c.ClothesColor,
            LookShield => c.Shield,
            LookRobe => c.Robe,
            LookBody2 => c.Body,
            _ => -1,
        };
    }

    /// <summary>
    /// pc_changelook (store) or clif_changelook alone (changelook: the look is shown, not stored). Runs on the player's
    /// map actor.
    /// </summary>
    public static void Change(Player sd, GameData data, int type, int val, bool store = true)
    {
        var c = sd.Character;
        if (store)
        {
            switch (type)
            {
                case LookHair: // Use the battle_config limits! [Skotlex]
                {
                    var (min, max) = HairStyles(data);
                    val = Math.Clamp(val, min, Math.Max(min, max));
                    c.Hair = (short)val;
                    break;
                }
                case LookWeapon: c.Weapon = (short)val; break;
                case LookHeadBottom: c.HeadBottom = (short)val; break;
                case LookHeadTop: c.HeadTop = (short)val; break;
                case LookHeadMid: c.HeadMid = (short)val; break;
                case LookHairColor:
                {
                    var (min, max) = HairColors(data);
                    val = Math.Clamp(val, min, Math.Max(min, max));
                    c.HairColor = (short)val;
                    break;
                }
                case LookClothesColor:
                {
                    var (min, max) = ClothColors(data);
                    val = Math.Clamp(val, min, Math.Max(min, max));
                    c.ClothesColor = (short)val;
                    break;
                }
                case LookShield: c.Shield = (short)val; break;
                case LookShoes: break;
                case LookRobe: c.Robe = (short)val; break;
                case LookBody2:
                    if (data.Jobs.Get(val) is null) return; // !job_db.exists( val )
                    c.Body = (short)val;
                    break;
            }
        }
        Send(sd, data, type, val);
    }

    /// <summary>clif_changelook for a player: ZC_SPRITE_CHANGE2 to the area (only the player itself while invisible).</summary>
    public static void Send(Player sd, GameData data, int type, int val)
    {
        var c = sd.Character;
        var option = c.Option;
        var val2 = 0;
        switch (type)
        {
            case LookWeapon:
            case LookShield:
                type = LookWeapon;
                val = sd.WeaponLook; // update_look (pc.cpp:623-700), not status.weapon
                val2 = sd.ShieldLook;
                break;
            case LookShoes:
                // clif.cpp:4041-4054: the worn shoes' view_id, else their id; 0 without shoes
                val = sd.EquippedAt(EquipPos.Shoes) is { } shoes && data.Items.Get(shoes.NameId) is { } sdata
                    ? (sdata.ViewId > 0 ? sdata.ViewId : shoes.NameId) : 0;
                break;
            case LookClothesColor:
                if (val != 0 && IgnoresPalette(data, option)) val = 0;
                break;
            case LookBody:
            case LookBase: // the job sprite goes with the job change packets
                return;
            case LookBody2:
                if ((option & OptionCostume) != 0) val = c.Class;
                break;
        }
        var pkt = new ZcSpriteChange2 { Aid = (uint)sd.Id, Type = (byte)type, Val = (uint)val, Val2 = (uint)val2 };
        // a disguised player: AREA_WOS and its copy, hidden or not (clif.cpp:4101-4103)
        if (sd.Disguise != 0 && sd.Map is { } dmap) Disguise.SendAreaWos(dmap, sd, sd.X, sd.Y, pkt, x => x.Aid = Disguise.SelfId(sd));
        // prevent leaking the presence of GM-hidden objects
        else if ((option & OptionInvisible) != 0 || sd.Map is not { } map) sd.Send(pkt);
        else map.SendArea(sd.X, sd.Y, pkt);
    }

    /// <summary>The *_ignorepalette settings: a costume option hides the clothes colour.</summary>
    internal static bool IgnoresPalette(GameData data, int option) =>
        (option & OptionWedding) != 0 && data.Battle.Get("wedding_ignorepalette", 0) != 0
        || (option & OptionXmas) != 0 && data.Battle.Get("xmas_ignorepalette", 0) != 0
        || (option & (OptionSummer | OptionSummer2)) != 0 && data.Battle.Get("summer_ignorepalette", 0) != 0
        || (option & OptionHanbok) != 0 && data.Battle.Get("hanbok_ignorepalette", 0) != 0
        || (option & OptionOktoberfest) != 0 && data.Battle.Get("oktoberfest_ignorepalette", 0) != 0;
}
