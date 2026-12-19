// A player's own view class (sd->vd.look[LOOK_BASE]) apart from its class, and the script command changebase. Ported
// from rathena (commit 1c33058), GPL-3.0:
//  - src/map/status.cpp:9379-9460 status_set_viewdata, BL_PC: a job class (pcdb_checkid, pc.hpp:1219-1235) becomes
//    look[LOOK_BASE], the mounted sprite for a rider (OPTION_RIDING: JOB_KNIGHT -> JOB_KNIGHT2 ...); another class copies
//    that class's view data (a monster, an NPC sprite, ...)
//  - src/map/script.cpp:12978-13007 BUILDIN_FUNC(changebase)
//  - who sets the view back to the class: intif.cpp:3499 (the login, after the inventory), pc.cpp:3071-3077
//    (pc_disguise: undisguise), 10998 (pc_jobchange: the new job), 11240-11242 (pc_setoption: the flying sprite ends),
//    atcommand.cpp:1131-1135 (@hide off)
// The disguise keeps its own view (Player.Disguise / DisguiseView, Units/Disguise.cs); a disguised player's own view is
// set back to the class when the disguise ends, as status_set_viewdata(sd, sd->status.class_) does in rathena.
// Mounting and dismounting do not call status_set_viewdata (pc_setoption, pc.cpp:11188-11197): the option bit draws the
// mount, so look[LOOK_BASE] only turns into the mounted sprite when it is set again while riding (as in rathena).
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Units;

public static class ViewData
{
    private const int JobWedding = 22; // enum e_job (mmo.hpp)

    /// <summary>pcdb_checkid (pc.hpp:1219-1235): a class the client draws as a player.</summary>
    public static bool PcClass(int c) =>
        (uint)c < 31 // JOB_MAX_BASIC
        || (c >= 4001 && c <= 4052) // JOB_NOVICE_HIGH .. JOB_DARK_COLLECTOR
        || (c >= 4054 && c <= 4087) // JOB_RUNE_KNIGHT .. JOB_MECHANIC_T2
        || (c >= 4096 && c <= 4112) // JOB_BABY_RUNE_KNIGHT .. JOB_BABY_MECHANIC2
        || (c >= 4190 && c <= 4191) // JOB_SUPER_NOVICE_E .. JOB_SUPER_BABY_E
        || (c >= 4211 && c <= 4212) // JOB_KAGEROU .. JOB_OBORO
        || c is 4215 or 4218 or 4220 // JOB_REBELLION, JOB_SUMMONER, JOB_BABY_SUMMONER
        || (c >= 4222 && c <= 4229) // JOB_BABY_NINJA .. JOB_BABY_REBELLION
        || (c >= 4238 && c <= 4244) // JOB_BABY_STAR_GLADIATOR2 .. JOB_BABY_STAR_EMPEROR2
        || (c >= 4252 && c <= 4264) // JOB_DRAGON_KNIGHT .. JOB_TROUVERE
        || (c >= 4278 && c <= 4281) // JOB_WINDHAWK2 .. JOB_IMPERIAL_GUARD2
        || (c >= 4302 && c <= 4308) // JOB_SKY_EMPEROR .. JOB_SPIRIT_HANDLER
        || c == 4316; // JOB_SKY_EMPEROR2

    /// <summary>status_set_viewdata for a job (status.cpp:9400-9423): a rider's class shows the mounted sprite.</summary>
    public static int RidingView(int cls, int option) => (option & OptionRiding) == 0 ? cls : cls switch
    {
        7 => 13, // JOB_KNIGHT -> JOB_KNIGHT2
        14 => 21, // JOB_CRUSADER -> JOB_CRUSADER2
        4008 => 4014, // JOB_LORD_KNIGHT -> JOB_LORD_KNIGHT2
        4015 => 4022, // JOB_PALADIN -> JOB_PALADIN2
        4030 => 4036, // JOB_BABY_KNIGHT -> JOB_BABY_KNIGHT2
        4037 => 4044, // JOB_BABY_CRUSADER -> JOB_BABY_CRUSADER2
        _ => cls,
    };

    /// <summary>
    /// status_set_viewdata(sd, class_) for the player's own view: a job becomes ViewClass (mounted for a rider), another
    /// class copies its view (Disguise.View). The headgear, hair and colours are read from the character when the view
    /// is a job, so only the class is kept here.
    /// </summary>
    public static void Set(Player sd, GameData data, int cls)
    {
        if (PcClass(cls))
        {
            sd.ViewClass = RidingView(cls, sd.Character.Option);
            sd.BaseView = null;
        }
        else if (Disguise.View(data, cls) is { } vd)
        {
            sd.BaseView = vd;
            sd.ViewClass = vd.Look[MobView.LookBase];
        }
        // else: "status_set_viewdata (PC): No view data for class %d" and nothing changes
    }

    /// <summary>status_set_viewdata(sd, sd->status.class_): the class is always a job.</summary>
    public static void Reset(Player sd)
    {
        sd.ViewClass = RidingView(sd.Character.Class, sd.Character.Option);
        sd.BaseView = null;
    }

    // Ported from rathena src/map/script.cpp:12978-13007 (commit 1c33058), GPL-3.0
    /// <summary>changebase &lt;view class&gt;: shows the player as another class until something sets the view back.</summary>
    public static void ChangeBase(MapInstance? map, Player sd, GameData data, int vclass)
    {
        if (vclass == JobWedding)
        {
            if (data.Battle.Get("wedding_modifydisplay", 0) == 0 // Do not show the wedding sprites
                || (data.Jobs.Get(sd.Character.Class) is { } job && (job.MapId & Primitives.GameConstants.JoblBaby) != 0))
                return;
        }
        if (sd.Disguise != 0 || vclass == sd.ViewClass) return;
        Set(sd, data, vclass);
        // Updated client view. Base, Weapon and Cloth Colors.
        var c = sd.Character;
        Look(map, sd, PlayerLook.LookBase, sd.ViewClass);
        Look(map, sd, PlayerLook.LookWeapon, sd.WeaponLook, sd.ShieldLook); // clif_changelook(LOOK_WEAPON): weapon and shield
        var clothes = sd.BaseView is { } bv ? Palette(data, sd, bv.Look[MobView.LookClothesColor]) : ClothesColor(sd, data);
        if (clothes != 0) Look(map, sd, PlayerLook.LookClothesColor, clothes);
        var body = sd.BaseView is { } bv2 ? bv2.Look[MobView.LookBody2] : BodyLook(sd);
        if (body != 0) Look(map, sd, PlayerLook.LookBody2, body);
        Skills.SkillTree.SendList(sd, data); // clif_skillinfoblock
    }

    /// <summary>
    /// vd.look[LOOK_CLOTHES_COLOR] of a job view: the capped colour (status.cpp:9431), 0 under a costume option that
    /// ignores the palette (status.cpp:9436-9447, clif.cpp:4006-4017).
    /// </summary>
    private static int ClothesColor(Player sd, GameData data)
    {
        var (min, max) = PlayerLook.ClothColors(data);
        var color = Math.Clamp((int)sd.Character.ClothesColor, min, Math.Max(min, max));
        return Palette(data, sd, color);
    }

    private static int Palette(GameData data, Player sd, int color) =>
        color != 0 && PlayerLook.IgnoresPalette(data, sd.Character.Option) ? 0 : color;

    /// <summary>
    /// vd.look[LOOK_BODY2] of a job view after clif_changelook(LOOK_BASE): the body style; under OPTION_COSTUME
    /// status_set_viewdata puts the class there and clif_changelook(LOOK_BASE) clears it (status.cpp:9432, 9448-9450,
    /// clif.cpp:4019-4021).
    /// </summary>
    private static int BodyLook(Player sd) => (sd.Character.Option & OptionCostume) != 0 ? 0 : sd.Character.Body;

    /// <summary>clif_changelook: AREA (SELF while hidden), AREA_WOS and the copy while disguised (clif.cpp:3964-4105).</summary>
    private static void Look(MapInstance? map, Player sd, int type, int val, int val2 = 0)
    {
        var packet = new ZcSpriteChange2 { Aid = (uint)sd.Id, Type = (byte)type, Val = (uint)val, Val2 = (uint)val2 };
        if (map is null || !sd.OnMap || (sd.Character.Option & OptionInvisible) != 0) sd.Send(packet);
        else Disguise.SendAreaWos(map, sd, sd.X, sd.Y, packet, x => x.Aid = Disguise.SelfId(sd));
    }
}
