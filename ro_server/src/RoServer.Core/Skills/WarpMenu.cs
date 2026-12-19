// The warp destination menu (Teleport level 2, Warp Portal) and the Warp Portal memo points.
// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/clif.cpp clif_skill_warppoint 6218-6282 (ZC_WARPLIST 0x0abe; sets menuskill_id / menuskill_val),
//     clif_skill_memomessage 6294-6301 (ZC_ACK_REMEMBER_WARPPOINT), clif_skill_teleportmessage 6314-6321
//     (ZC_NOTIFY_MAPINFO), clif_parse_UseSkillMap 13153-13180 (CZ_SELECT_WARPPOINT), clif_parse_RequestMemo 13185-13189;
//   src/map/skill.cpp skill_castend_map (AL_TELEPORT, AL_WARP);
//   src/map/pc.cpp pc_memo 7235-7284.
// pc_memo's MF_NOMEMO / MF_NOWARPTO check (with PC_PERM_WARP_ANYWHERE) and its instance check since local batch 25.
// clif_parse_UseSkillMap's pc_cant_act with its storage and AL_TELEPORT exceptions since rules47a (it used to check death only;
// skill_castend_map checks death itself, skill.cpp:5480-5483).
// The Warp Portal list sets workinprogress (WIP_DISABLE_ALL, clif.cpp:6275-6279) since live batch 47; the answer clears it.
// Left out: MF_NOTELEPORT / MF_NOWARP in the destination menu, ALL_ODINS_RECALL, clif_refresh_storagewindow.
using RoServer.Core.Battle;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

public static class WarpMenu
{
    public const int MaxMemoPoints = 3; // MAX_MEMOPOINTS

    /// <summary>e_ack_remember_warppoint_result.</summary>
    public const byte MemoSuccess = 0, MemoLowLevel = 1, MemoNotLearned = 2;

    /// <summary>e_notify_mapinfo_result.</summary>
    public const short CantTp = 0, CantMemo = 1;

    /// <summary>clif_skill_warppoint: the destination list; empty names are skipped. val = menuskill_val.</summary>
    public static void Send(Player p, int skillId, IEnumerable<string> maps, int val)
    {
        var list = maps.Where(m => m.Length > 0).ToList();
        if (list.Count == 0) return;
        var pkt = new ZcWarplist { SkillId = (ushort)skillId };
        foreach (var m in list) pkt.Maps.Add(new ZcWarplistSub { Map = MapNameExt(m) });
        p.Send(pkt);
        p.SkillState.MenuSkillId = skillId;
        p.SkillState.MenuSkillVal = val;
        if (skillId == SkillIds.AL_WARP) ScriptUnits.SetWorkInProgress(p, true); // WIP_DISABLE_ALL (clif.cpp:6277-6279)
    }

    /// <summary>mapindex_getmapname_ext: "name" -> "name.gat" (at most 15 bytes).</summary>
    private static byte[] MapNameExt(string map)
    {
        var name = map.EndsWith(".gat", StringComparison.OrdinalIgnoreCase) ? map : map + ".gat";
        var raw = System.Text.Encoding.ASCII.GetBytes(name);
        return raw.Length > 15 ? raw[..15] : raw;
    }

    /// <summary>mapindex_getmapname: strips ".gat".</summary>
    public static string MapName(byte[] raw)
    {
        var s = System.Text.Encoding.ASCII.GetString(raw);
        var nul = s.IndexOf('\0');
        if (nul >= 0) s = s[..nul];
        return s.EndsWith(".gat", StringComparison.OrdinalIgnoreCase) ? s[..^4] : s;
    }

    /// <summary>CZ_SELECT_WARPPOINT (clif_parse_UseSkillMap) -> skill_castend_map.</summary>
    public static void Select(MapInstance map, Player p, int skillId, string mapName)
    {
        ScriptUnits.SetWorkInProgress(p, false); // clif.cpp:13159, before the menu check
        var st = p.SkillState;
        if (skillId != st.MenuSkillId) return;
        // clif.cpp:13167-13171: pc_cant_act clears the menu, but Teleport and an open storage go on (bugreport:8027)
        if (NpcClick.CantAct(map, p) && !Items.StorageState.Of(p).Open && skillId != SkillIds.AL_TELEPORT)
        {
            st.MenuSkillId = st.MenuSkillVal = 0; // clif_menuskill_clear
            return;
        }
        Battle.WarpInvincibility.Del(p); // pc_delinvincibletimer (clif.cpp:13173)
        CastEndMap(map, p, skillId, mapName);
    }

    /// <summary>skill_castend_map.</summary>
    public static void CastEndMap(MapInstance map, Player sd, int skillId, string mapName)
    {
        var st = sd.SkillState;
        if (skillId != st.MenuSkillId) return;
        void Failed() => st.MenuSkillId = st.MenuSkillVal = 0;
        if (!sd.OnMap || sd.IsDead || sd.Sc.CantCast > 0) { Failed(); return; }
        Combat.StopAttack(map, sd);
        if (mapName == "cancel") { Failed(); return; }
        var world = map.World;
        var data = map.Data!;
        switch (skillId)
        {
            case SkillIds.AL_TELEPORT:
            case OtherSkills.ALL_ODINS_RECALL:
                if (mapName == "Random") { if (world is not null) Items.ItemUse.RandomWarp(world, map, sd); }
                else if ((st.MenuSkillVal > 1 || skillId == OtherSkills.ALL_ODINS_RECALL) && world is not null) // need lv2 to be able to warp here (skill.cpp:5503-5509)
                {
                    var c = sd.Character;
                    _ = world.WarpAsync(sd, c.SaveMap, c.SaveX, c.SaveY, map.Random);
                }
                break;
            case SkillIds.AL_WARP:
            {
                var s = data.Skills.Get(skillId)!;
                if (!data.Maps.ContainsKey(mapName)) { UnitSkill.Fail(sd, skillId); Failed(); return; } // given map not found
                // skill_get_maxcount(skill_id, menuskill_val): the level is the packed position, so the top level's count
                var maxcount = s.GetMaxCount(st.MenuSkillVal);
                if (maxcount > 0)
                {
                    foreach (var _ in SkillUnits.Groups(map).Where(g => g.SrcId == sd.Id && g.SkillId == skillId))
                        if (--maxcount == 0) break;
                    if (maxcount == 0) { UnitSkill.Fail(sd, skillId); Failed(); return; }
                }
                var lv = st.SkillItem == skillId ? st.SkillItemLv : SkillTree.Check(sd, skillId);
                int wx = st.MenuSkillVal >> 16, wy = st.MenuSkillVal & 0xffff;
                if (lv <= 0) return;
                if (lv > 4) lv = 4; // crash prevention
                var points = Points(sd);
                var i = Array.FindIndex(points, 0, lv, pt => pt.Map == mapName);
                if (i < 0) { Failed(); return; }
                if (!UnitSkill.CheckCastEnd(map, sd, s, lv)) { Failed(); return; }
                UnitSkill.Consume(map, sd, s, lv, 2);
                st.ClearSkillItem(); // clear data that's skipped in skill_castend_pos
                if (SkillUnits.Place(map, sd, skillId, lv, wx, wy, map.Now) is not { } group) { Failed(); return; }
                group.Val1 = group.Val1 << 16;
                group.Val2 = (points[i].X << 16) | points[i].Y;
                group.WarpMap = mapName;
                break;
            }
        }
        st.MenuSkillId = st.MenuSkillVal = 0;
    }

    /// <summary>The save point then the three memo points (skill_castend_map p[0..3]).</summary>
    private static (string Map, int X, int Y)[] Points(Player sd)
    {
        var c = sd.Character;
        var m = sd.SkillState.Memo;
        return [(c.SaveMap, c.SaveX, c.SaveY), (m[0].Map, m[0].X, m[0].Y), (m[1].Map, m[1].X, m[1].Y), (m[2].Map, m[2].X, m[2].Y)];
    }

    /// <summary>The maps Warp Portal offers at a level (warpportal.cpp castendPos2): the save point and lv-1 memo points.</summary>
    public static IEnumerable<string> WarpMaps(Player sd, int lv)
    {
        yield return sd.Character.SaveMap;
        for (var i = 0; i < Math.Min(lv - 1, MaxMemoPoints); i++) yield return sd.SkillState.Memo[i].Map;
    }

    /// <summary>pc_memo: pos -1 = the newest slot (older ones move down; the same map is not kept twice).</summary>
    // Ported from rathena src/map/pc.cpp:7235-7284 (commit 1c33058), GPL-3.0
    public static bool Memo(MapInstance map, Player sd, int pos)
    {
        // check mapflags (pc.cpp:7241-7245): MF_NOMEMO or MF_NOWARPTO without any_warp
        if (map.World is { } w && (w.MapFlags.On(map.Name, MapFlags.NoMemo) || w.MapFlags.On(map.Name, MapFlags.NoWarpTo))
            && !(map.Data is { } d && sd.HasPermission(d.Groups, Data.PcPermission.WarpAnywhere)))
        {
            sd.Send(new ZcNotifyMapinfo { Type = CantMemo }); // "Saved point cannot be memorized."
            return false;
        }
        if (pos < -1 || pos >= MaxMemoPoints) return false;
        var skill = SkillTree.Check(sd, SkillIds.AL_WARP);
        if (skill < 1) { sd.Send(new ZcAckRememberWarppoint { Type = MemoNotLearned }); return false; }
        if (skill < 2 || skill - 2 < pos) { sd.Send(new ZcAckRememberWarppoint { Type = MemoLowLevel }); return false; }
        var memo = sd.SkillState.Memo;
        if (pos == -1)
        {
            var i = Array.FindIndex(memo, m => m.Map == map.Name);
            if (i < 0) i = MaxMemoPoints;
            // memmove(&memo[1], &memo[0], min(i, MAX_MEMOPOINTS - 1) entries)
            for (var k = Math.Min(i, MaxMemoPoints - 1); k > 0; k--)
            {
                memo[k].Map = memo[k - 1].Map;
                memo[k].X = memo[k - 1].X;
                memo[k].Y = memo[k - 1].Y;
            }
            pos = 0;
        }
        if (map.InstanceId != 0)
        {
            // pc.cpp:7271-7274
            if (map.Data is { } md) sd.Send(new ZcNotifyPlayerchat { Message = System.Text.Encoding.Latin1.GetBytes(md.Msg(384)) }); // You cannot create a memo in an instance.
            return false;
        }
        memo[pos].Map = map.Name;
        memo[pos].X = sd.X;
        memo[pos].Y = sd.Y;
        sd.Send(new ZcAckRememberWarppoint { Type = MemoSuccess });
        return true;
    }
}
