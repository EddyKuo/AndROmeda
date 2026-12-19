// The family call skills: WE_CALLPARTNER, WE_CALLPARENT, WE_CALLBABY (UNT_CALLFAMILY). Ported from rathena
// (commit 1c33058), GPL-3.0:
//   src/map/skills/other/imissyou.cpp, callparent.cpp, callbaby.cpp (castendPos2: skill_unitsetting);
//   src/map/skill.cpp skill_isNotOk 893-899 (not on MF_NOMEMO maps, NOTIFY_MAPINFO_CANT_MEMO), skill_unitsetting
//   5980-5990 (val1 = partner, val1 / val2 = father / mother, val1 = child), skill_unit_timer_sub 12292-12306 (when the
//   unit expires, the called characters who are online and not on a MF_NOWARP map and may enter the map land on it).
//   skill_castend_id 4924-4955: the cast fails when the one called is online and autotrading or has /call off
//   (CallRefused; disable_call is CharacterRow.DisableCall, set by CZ_CONFIG).
//   clif_callpartner (clif.cpp:9452-9469): WE_CALLPARTNER shows the partner's name above the caster (ZC_COUPLENAME, skill.cpp:4932).
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

public static class WeddingSkills
{
    public const int WE_CALLPARTNER = 336, WE_CALLPARENT = 409, WE_CALLBABY = 410;
    public const int UntCallFamily = 0xb2;

    public static void Register(Action<SkillImpl> add)
    {
        add(new CallFamily(WE_CALLPARTNER));
        add(new CallFamily(WE_CALLPARENT));
        add(new CallFamily(WE_CALLBABY));
        WeddingRingSkills.Register(add); // WE_MALE, WE_FEMALE, WE_ONEFOREVER, WE_CALLALLFAMILY, WE_BABY, WE_CHEERUP
    }

    public sealed class CallFamily(int skillId) : SkillImpl(skillId)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (map.World is { } w && w.MapFlags.On(map.Name, MapFlags.NoMemo))
            {
                p.Send(new ZcNotifyMapinfo { Type = WarpMenu.CantMemo }); // clif_skill_teleportmessage
                return false;
            }
            return true;
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0) is not { } g || src is not Player sd) return;
            var c = sd.Character;
            (g.Val1, g.Val2) = SkillId switch
            {
                WE_CALLPARTNER => (c.PartnerId ?? 0, 0),
                WE_CALLPARENT => (c.Father ?? 0, c.Mother ?? 0),
                _ => (c.Child ?? 0, 0),
            };
        }
    }

    /// <summary>
    /// skill_castend_id's WE_CALL* cases (skill.cpp:4924-4955): true when the partner, a parent or the child is online
    /// and autotrading or has /call off, so the cast fails with USESKILL_FAIL_LEVEL.
    /// </summary>
    internal static bool CallRefused(MapInstance map, Player sd, int skillId)
    {
        if (skillId is not (WE_CALLPARTNER or WE_CALLPARENT or WE_CALLBABY) || map.World is not { } w) return false;
        var c = sd.Character;
        int[] called = skillId switch
        {
            WE_CALLPARTNER => [c.PartnerId ?? 0],
            WE_CALLPARENT => [c.Father ?? 0, c.Mother ?? 0],
            _ => [c.Child ?? 0],
        };
        return called.Any(id => id != 0 && w.OnlineByChar(id) is { } o && (Items.Autotrade.IsOn(o) || o.Character.DisableCall));
    }

    /// <summary>
    /// clif_callpartner (clif.cpp:9452-9469): ZC_COUPLENAME with the partner's name to the area, empty when there is no
    /// partner or the partner is offline or autotrading (to initialize the client buffer).
    /// </summary>
    internal static void CallPartnerName(MapInstance map, Player sd)
    {
        var name = "";
        if (sd.Character.PartnerId is { } pid and not 0 && map.World?.OnlineByChar(pid) is { } partner && !Items.Autotrade.IsOn(partner))
            name = partner.Character.Name;
        map.SendArea(sd.X, sd.Y, new ZcCouplename { Name = Battle.BattlegroundQueues.Name24(name) });
    }

    /// <summary>skill_unit_timer_sub's UNT_CALLFAMILY case (skill.cpp:12292-12306); false for other units.</summary>
    internal static bool Expired(MapInstance map, SkillUnitGroup g)
    {
        if (g.UnitId != UntCallFamily) return false;
        if (map.World is { } w && g.Units.FirstOrDefault(u => u.Alive) is { } u)
            foreach (var charId in new[] { g.Val1, g.Val2 })
            {
                if (charId == 0 || w.OnlineByChar(charId) is not { } sd || sd.Map is not { } there) continue;
                if (w.MapFlags.On(there.Name, MapFlags.NoWarp)) continue;
                if (!Api.GameApiFacade.JobCanEnterMap(w, map.Name, sd.Character.Class, map.Data!.Groups.Level(sd.GroupId))) continue;
                // pc_setpos CLR_TELEPORT; a character on another map is moved by that map's actor
                if (there == map) _ = w.WarpAsync(sd, map.Name, u.X, u.Y, map.Random);
                else there.Actor.Post(() => { if (sd.Map == there) _ = w.WarpAsync(sd, map.Name, u.X, u.Y, there.Random); });
            }
        g.Val1 = g.Val2 = 0;
        SkillUnits.DelGroup(map, g); // skill_delunit of its one cell
        return true;
    }
}
