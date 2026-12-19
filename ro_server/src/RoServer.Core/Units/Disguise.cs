// @disguise / @undisguise: a player shown as a monster or NPC (sd->disguise). Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/pc.cpp:3053-3096 pc_disguise; src/map/status.cpp:9379-9460 status_set_viewdata (the class's view data:
//    mob_get_viewdata, npc_get_viewdata npc.cpp:898-909, a job class keeps the player's own look)
//  - src/map/npc.hpp:249-1583, 1595 npcdb_checkid (the NPC class ranges of enum e_job_types); src/map/mob.cpp:355-362 mobdb_checkid
//  - src/map/clif.cpp:137-140 disguised_bl_id, 251-254 disguised, 344-346 clif_bl_type (BL_PC), and the "send to self"
//    copies with the negative id: 978-981 clif_clearunit_area, 1196-1208 clif_set_unit_idle, 1342-1361 clif_spawn_unit,
//    1452-1464 clif_set_unit_walking, 4401-4411 clif_changeoption, 5291-5305 clif_damage, 5337-5359 clif_sitting /
//    clif_standing, 11595-11598 clif_changed_dir, 11477 / 11712 / 12930 (a request for -id is for the player itself);
//    gm49: 2204-2218 clif_fixpos, 4101-4103 clif_changelook, 4436-4462 clif_changeoption2, 5958-5964 clif_skillcasting,
//    6084-6102 clif_skill_damage, 6175-6189 clif_skill_nodamage, 6207-6215 clif_skill_poseffect, 6854-6866
//    clif_resurrection, 6938-6939 clif_pvpset, 9717-9720 / 9771-9775 clif_specialeffect / _remove, 10111-10115
//    clif_slide, 19947-19953 clif_snap; macro50: 5889-5911 clif_skill_scale (Skills/UnitSkill.cs), 9739-9754
//    clif_specialeffect_value (Skills/NpcStatusSkills.cs EffectValue)
//  - src/map/pc.cpp:10993-10996 (pc_jobchange undisguises), src/map/status.cpp:1674-1676 (status_damage stops a disguised
//    player's walk), src/map/script.cpp:23834-23837 (montransform refuses a disguised player)
//
// What the disguised player sees: the others get the player as the disguise; the player gets its own character made
// invisible (OPTION_INVISIBLE in ZC_STATE_CHANGE) and a second unit with the negative id that looks like the disguise.
// clif_skill_damage2 (clif.cpp:6106-6150) is commented out in rathena, so there is nothing to copy.
// pc_setoption's Star Gladiator flying look (pc.cpp:11231-11252) skips a disguised player (ScriptUnits.Player.cs).
// The player's own view apart from the class (sd->vd.look[LOOK_BASE], changebase) is Units/ViewData.cs; undisguising
// sets it back to the class. clif_refresh's re-disguise is Units/Refresh.cs.
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Units;

public static class Disguise
{
    // enum e_job_types (npc.hpp, commit 1c33058)
    private const int NpcRange1Start = 44, NpcRange1End = 126, HiddenWarpNpc = 139, NpcRange2Start = 400, NpcRange2End = 1000,
        NpcRange3Start = 10000, NpcRange3End = 20000;

    /// <summary>JT_INVISIBLE (npc.hpp): a disguise with this class has no visible view (MapInstance.GmHidden).</summary>
    public const int JtInvisible = 32767;

    /// <summary>npcdb_checkid (npc.hpp:1595).</summary>
    public static bool NpcClass(int id) =>
        (id > NpcRange1Start && id < NpcRange1End) || id == HiddenWarpNpc || (id > NpcRange2Start && id < NpcRange2End)
        || id == JtInvisible || (id > NpcRange3Start && id < NpcRange3End);

    /// <summary>mobdb_checkid (no clones) || npcdb_checkid: an id @disguise takes.</summary>
    public static bool IsClass(GameData data, int id) => data.Mobs.Get(id) is { IsClone: false } || NpcClass(id);

    /// <summary>pc_isriding: OPTION_RIDING (Peco).</summary>
    public static bool Riding(Player p) => (p.Character.Option & OptionRiding) != 0;

    /// <summary>SC_MONSTER_TRANSFORM or SC_ACTIVE_MONSTER_TRANSFORM (atcommand.cpp:5762-5765).</summary>
    public static bool Transformed(Player p, GameData data)
    {
        foreach (var name in new[] { "SC_MONSTER_TRANSFORM", "SC_ACTIVE_MONSTER_TRANSFORM" })
            if (data.StatusChanges.IdOf(name) is var id and >= 0 && p.Sc.Has(id)) return true;
        return false;
    }

    /// <summary>
    /// status_set_viewdata for a class other than a job: a monster's view (mob_avail.yml included), an NPC sprite
    /// (look[LOOK_BASE] = class, JT_INVISIBLE gives npc_viewdb[0]), else a homunculus, mercenary or elemental class with
    /// only its class. Null for a job: the player keeps its own look with that job.
    /// </summary>
    public static MobView? View(GameData data, int classId)
    {
        if (data.Mobs.Get(classId) is { } mob) return mob.View; // mobdb_checkid || mob_is_clone
        if (NpcClass(classId)) return MobView.Of(classId == JtInvisible ? 0 : classId); // npc_get_viewdata
        if (data.Jobs.Get(classId) is not null) return null; // pcdb_checkid: the BL_PC branch
        return MobView.Of(classId);
    }

    /// <summary>disguised_bl_id: the id of the player's copy, as the client sees it.</summary>
    public static uint SelfId(Unit bl) => unchecked((uint)-bl.Id);

    /// <summary>
    /// The "send to self" copy of an appear packet (clif_set_unit_idle, clif_spawn_unit, clif_set_unit_walking): objecttype
    /// PC_TYPE or NPC_MOB_TYPE and the negative id. Null when the player is not disguised.
    /// </summary>
    public static IPacket? SelfCopy(Player p, IPacket appear)
    {
        if (p.Disguise == 0) return null;
        var type = (byte)(p.DisguiseView is { PcSprite: false } ? 0x5 : 0x0); // pcdb_checkid(vd->look[LOOK_BASE]) ? PC_TYPE : NPC_MOB_TYPE
        switch (appear)
        {
            case ZcNotifyStandentry s: return With(s, x => { x.Objecttype = type; x.Aid = SelfId(p); });
            case ZcNotifyNewentry n: return With(n, x => { x.Objecttype = type; x.Aid = SelfId(p); });
            case ZcNotifyMoveentry m: return With(m, x => { x.Objecttype = type; x.Aid = SelfId(p); });
            default: return null;
        }
    }

    private static T With<T>(T packet, Action<T> change) where T : IPacket => Copy(packet, change);

    /// <summary>A copy of a packet with <paramref name="change"/> applied (the packet already sent stays as it was).</summary>
    public static T Copy<T>(T packet, Action<T> change) where T : IPacket
    {
        var copy = (T)packet.GetType().GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(packet, null)!;
        change(copy);
        return copy;
    }

    /// <summary>disguised(bl): a player with a disguise.</summary>
    public static bool Disguised(Unit? bl) => bl is Player { Disguise: not 0 };

    /// <summary>
    /// The pattern of clif_skillcasting, clif_skill_poseffect, clif_changelook, clif_changeoption2, clif_snap: AREA when
    /// bl is not disguised, else AREA_WOS and the copy (<paramref name="self"/>, the -id) to bl itself.
    /// </summary>
    public static void SendAreaWos<T>(MapInstance map, Unit bl, int x, int y, T packet, Action<T> self) where T : IPacket
    {
        if (bl is not Player { Disguise: not 0 } p)
        {
            map.SendArea(x, y, packet);
            return;
        }
        map.SendArea(x, y, packet, bl);
        p.Send(Copy(packet, self));
    }

    /// <summary>
    /// The pattern of clif_specialeffect*, clif_slide, clif_fixpos: the packet went out (AREA or another target), then the
    /// copy (<paramref name="self"/>, the -id) to bl itself when it is disguised.
    /// </summary>
    public static void SendCopy<T>(Unit bl, T packet, Action<T> self) where T : IPacket
    {
        if (bl is Player { Disguise: not 0 } p) p.Send(Copy(packet, self));
    }

    /// <summary>clif_specialeffect(bl, type, AREA): ZC_NOTIFY_EFFECT2 to the area, then a disguised player's copy (clif.cpp:9703-9721).</summary>
    public static void SpecialEffect(MapInstance map, Unit bl, int type)
    {
        var p = new ZcNotifyEffect2 { Aid = (uint)bl.Id, EffectId = (uint)type };
        map.SendArea(bl.X, bl.Y, p);
        SendCopy(bl, p, c => c.Aid = SelfId(bl));
    }

    /// <summary>The appear packet's self copy goes to the disguised player (after the packet went to the others).</summary>
    public static void SendSelfCopy(Unit unit, IPacket appear)
    {
        if (unit is Player { OnMap: true } p && SelfCopy(p, appear) is { } copy) p.Send(copy);
    }

    /// <summary>clif_clearunit_area's "send to self": ZC_NOTIFY_VANISH with the negative id.</summary>
    public static void SendSelfVanish(Unit unit, VanishType how)
    {
        if (unit is Player { Disguise: not 0 } p) p.Send(new ZcNotifyVanish { Gid = SelfId(p), Type = (byte)how });
    }

    /// <summary>
    /// The id a request names, with a disguised player's own copy (-id) turned back into the player (clif.cpp:11477,
    /// 11712, 12930: "for disguises [Valaris]").
    /// </summary>
    public static int RequestTarget(Player sd, int targetId) => targetId < 0 && -targetId == sd.Id ? sd.Id : targetId;

    /// <summary>
    /// clif_spawn for a player: clif_spawn_unit (the others unless the disguise is the player's own class, then the copy),
    /// the spheres, shields and balls (clif.cpp:1342-1361, 1700-1730).
    /// </summary>
    public static void Spawn(MapInstance map, Player sd)
    {
        if (MapInstance.GmHidden(sd)) return; // clif_spawn: look[LOOK_BASE] == JT_INVISIBLE (clif.cpp:1684-1686)
        var appear = sd.AppearPacket(map.Now, true);
        if (sd.Disguise == 0 || sd.Character.Class != sd.Disguise) map.SendArea(sd.X, sd.Y, appear, sd);
        SendSelfCopy(sd, appear);
        Skills.SpiritCounters.Spawned(map, sd); // clif_spawn BL_PC: spheres, shields, soul / servant / abyss balls
        Status.ScDisplay.Spawned(map, sd); // clif_spawn BL_PC: clif_efst_status_change_sub(bl, bl, AREA) (clif.cpp:1725)
        HatEffects.Spawned(map, sd); // clif_spawn: clif_hat_effects(bl, AREA, bl) (clif.cpp:1760)
    }

    // Ported from rathena src/map/pc.cpp:3053-3096 (commit 1c33058), GPL-3.0
    /// <summary>pc_disguise(sd, class_): class 0 undisguises. Map queue.</summary>
    public static void Set(MapInstance map, Player sd, int classId, GameData data)
    {
        if (classId == 0 && sd.Disguise == 0) return;
        if (classId != 0 && sd.Disguise == classId) return;
        if ((sd.Character.Option & OptionInvisible) != 0)
        {
            // Character is invisible. Stealth class-change: the view comes back with @hide off
            sd.Disguise = classId;
            sd.DisguiseView = classId == 0 ? null : View(data, classId);
            return;
        }
        var onMap = sd.Map == map && sd.OnMap;
        if (onMap)
        {
            Battle.Combat.StopWalking(map, sd, Battle.StopFlag.None); // unit_stop_walking(sd, USW_NONE)
            // clif_clearunit_area(CLR_OUTSIGHT): AREA_WOS, then the copy for the player
            map.SendArea(sd.X, sd.Y, new ZcNotifyVanish { Gid = (uint)sd.Id, Type = (byte)VanishType.OutOfSight }, sd);
            SendSelfVanish(sd, VanishType.OutOfSight);
        }
        if (classId == 0)
        {
            sd.Disguise = 0;
            sd.DisguiseView = null;
            ViewData.Reset(sd); // status_set_viewdata(sd, sd->status.class_): a changebase ends here too
        }
        else
        {
            sd.Disguise = classId;
            sd.DisguiseView = View(data, classId); // status_set_viewdata
        }
        if (!onMap) return;
        Status.StatusChange.ChangeOption(map, sd); // clif_changeoption
        Spawn(map, sd);
        if ((classId == 0 || classId == sd.Character.Class) && Items.CartState.Of(sd).On) // class_ == sd->status.class_
        {
            // It seems the cart info is lost on undisguise.
            Items.Cart.SendList(sd, data); // clif_cartlist
            sd.Send(Items.Cart.CountInfo(sd, data)); // clif_updatestatus(SP_CARTINFO)
        }
        Social.ChatRooms.OwnerSeen(sd); // sd->chatID: clif_dispchat
    }
}
