// Guild castles and the War of Emperium switches (data, events, flags).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/guild.cpp:2132-2147 castle_guild_broken_sub, 2370-2381 guild_castle_map_init,
//    2390-2448 guild_castledatasave, 2483-2530 guild_castledataloadack, 2532-2618 guild_agit(2|3)_start / _end,
//    2620-2628 guild_checkcastles, 2650-2700 guild_flag_add / guild_flag_remove, 1652-1659 (guild_emblem_changed:
//    the flag NPCs), 503-514 guild_request_info
//  - src/map/script.cpp:13994-14018 BUILDIN_FUNC(flagemblem), 14020-14090 getcastlename / getcastledata / setcastledata
//  - src/char/int_guild.cpp:1817-1858 mapif_parse_GuildCastleDataLoad / mapif_parse_GuildCastleDataSave
// Castle rows are written in the guild write queue (after the guild's own writes), so breaking a guild
// (which deletes its castle rows like int_guild.cpp:1436) and the castle_guild_broken_sub save that
// follows land in rathena's order.
// Guardians: GuildService.Guardians.cs. Castle list / investment / teleport packets: GuildService.CastlePackets.cs.
// Left out: the char-server reconnect queue (guild_castle_reconnect), inter_log.
using RoServer.Core.Data;
using RoServer.Core.Units;

namespace RoServer.Core.Social;

public sealed partial class GuildService
{
    private Dictionary<int, GuildCastle>? _castles;           // castle_db (with the guild_castle rows)
    private readonly bool[] _agit = new bool[4];              // agit_flag, agit2_flag, agit3_flag by WoeType
    private readonly Dictionary<int, Npc> _flags = new();     // guild_flags by NPC id

    /// <summary>Where castle rows are saved; the host sets its PostgreSQL store.</summary>
    public ICastleStore CastleStore { get; set; } = new MemoryCastleStore();

    /// <summary>
    /// npc_event_do / npc_event_runall: runs "NPC::label" or "::label" on the NPC event actor and returns how many
    /// labels it found. The host points it at the NPC runtime; without one no event runs.
    /// </summary>
    public Func<string, int>? NpcEvent { get; set; }

    /// <summary>True once the castle rows were read (guild_castledataloadack ran).</summary>
    public bool CastlesLoaded { get; private set; }

    private Dictionary<int, GuildCastle> Castles =>
        _castles ??= world.Data.Castles.All.ToDictionary(c => c.Id, c => new GuildCastle(c));

    /// <summary>castle_db.mapname2gc. Call under the lock.</summary>
    private GuildCastle? CastleByMap(string map) =>
        world.Data.Castles.ByMap(map) is { } info ? Castles.GetValueOrDefault(info.Id) : null;

    /// <summary>A castle by id (tests and tools); null when castle_db has none.</summary>
    public GuildCastle? FindCastle(int castleId)
    {
        lock (Sync) return Castles.GetValueOrDefault(castleId);
    }

    /// <summary>getcastlename: the castle's name, "" when the map has no castle.</summary>
    public string CastleName(string map)
    {
        lock (Sync) return CastleByMap(map)?.Info.Name ?? "";
    }

    /// <summary>
    /// getcastledata: null when the map has no castle; (false, 0) for an index out of range (the script fails);
    /// else the value.
    /// </summary>
    public (bool Ok, int Value)? GetCastleData(string map, int index)
    {
        lock (Sync)
        {
            if (CastleByMap(map) is not { } gc) return null;
            return (CastleData)index switch
            {
                CastleData.GuildId => (true, gc.GuildId),
                CastleData.CurrentEconomy => (true, gc.Economy),
                CastleData.CurrentDefense => (true, gc.Defense),
                CastleData.InvestedEconomy => (true, gc.TriggerE),
                CastleData.InvestedDefense => (true, gc.TriggerD),
                CastleData.NextTime => (true, gc.NextTime),
                CastleData.PayTime => (true, gc.PayTime),
                CastleData.CreateTime => (true, gc.CreateTime),
                CastleData.EnabledKafra => (true, gc.VisibleC),
                _ when index >= (int)CastleData.EnabledGuardian00 && index < (int)CastleData.Max =>
                    (true, gc.GuardianVisible[index - (int)CastleData.EnabledGuardian00] ? 1 : 0),
                _ => (false, 0),
            };
        }
    }

    /// <summary>setcastledata: null when the map has no castle; false for an index out of range.</summary>
    public bool? SetCastleData(string map, int index, int value)
    {
        lock (Sync)
        {
            if (CastleByMap(map) is not { } gc) return null;
            if (index <= (int)CastleData.None || index >= (int)CastleData.Max) return false;
            return CastleDataSave(gc, index, value);
        }
    }

    /// <summary>guild_castledatasave + mapif_parse_GuildCastleDataSave. Call under the lock.</summary>
    private bool CastleDataSave(GuildCastle gc, int index, int value)
    {
        switch ((CastleData)index)
        {
            case CastleData.GuildId: gc.GuildId = value; GuardiansGuildChanged(gc); break; // update or remove guardians too
            case CastleData.CurrentEconomy: gc.Economy = value; break;
            case CastleData.CurrentDefense: gc.Defense = value; GuardiansDefenseChanged(gc); break; // recalculate guardian hp
            case CastleData.InvestedEconomy: gc.TriggerE = value; break;
            case CastleData.InvestedDefense: gc.TriggerD = value; break;
            case CastleData.NextTime: gc.NextTime = value; break;
            case CastleData.PayTime: gc.PayTime = value; break;
            case CastleData.CreateTime: gc.CreateTime = value; break;
            case CastleData.EnabledKafra: gc.VisibleC = value; break;
            default:
                if (index >= (int)CastleData.EnabledGuardian00 && index < (int)CastleData.Max)
                {
                    gc.GuardianVisible[index - (int)CastleData.EnabledGuardian00] = value != 0; // unsigned visible : 1
                    break;
                }
                return false; // "guild_castledatasave: index = '%d' is out of allowed range"
        }
        var row = gc.Row();
        var store = CastleStore;
        Background(() => store.SaveAsync(row)); // inter_guildcastle_tosql
        return true;
    }

    /// <summary>guild_checkcastles: how many castles the guild holds.</summary>
    public int CheckCastles(int guildId)
    {
        lock (Sync) return Castles.Values.Count(c => c.GuildId == guildId);
    }

    // ---- loading -------------------------------------------------------------------------------

    /// <summary>
    /// guild_castle_map_init + guild_castledataloadack: reads the rows, loads the guilds that hold castles
    /// (guild_request_info), then runs OnAgitInit, OnAgitInit2 and OnAgitInit3. rathena runs them once the last
    /// owner's guild info arrived; here after every owner's guild is loaded.
    /// </summary>
    public async Task InitCastlesAsync()
    {
        List<CastleRow> rows;
        try { rows = await CastleStore.LoadAllAsync(); }
        catch (Exception e) { OnError(e); return; }
        var owners = new List<int>();
        lock (Sync)
        {
            foreach (var r in rows)
            {
                if (!Castles.TryGetValue(r.CastleId, out var gc))
                {
                    OnError(new InvalidDataException($"guild_castledataloadack: castle id={r.CastleId} not found."));
                    continue;
                }
                gc.Apply(r);
                if (gc.GuildId != 0 && !owners.Contains(gc.GuildId)) owners.Add(gc.GuildId);
            }
            CastlesLoaded = true;
        }
        foreach (var id in owners) await RequestInfoAsync(id);
        foreach (var ev in new[] { "OnAgitInit", "OnAgitInit2", "OnAgitInit3" }) NpcEvent?.Invoke("::" + ev); // npc_event_doall
    }

    /// <summary>guild_request_info: loads the guild into the map side when it is not there (no member online).</summary>
    public async Task RequestInfoAsync(int guildId)
    {
        lock (Sync) if (MapSearch(guildId) is not null) return;
        Guild? g;
        try { g = await LoadAsync(guildId); }
        catch (Exception e) { OnError(e); return; }
        lock (Sync)
        {
            if (g is null) { RecvNoInfo(guildId); return; }
            if (g.MapKnown) return;
            var before = Capture(g);
            if (!CalcInfo(g, before)) RecvInfo(g, before);
        }
    }

    // ---- WoE switches --------------------------------------------------------------------------

    /// <summary>guild_agit_start / guild_agit2_start / guild_agit3_start: false when that edition already runs.</summary>
    public bool AgitStart(WoeType edition)
    {
        lock (Sync)
        {
            if (_agit[(int)edition]) return false;
            _agit[(int)edition] = true;
        }
        NpcEvent?.Invoke("::" + edition switch { WoeType.SecondEdition => "OnAgitStart2", WoeType.ThirdEdition => "OnAgitStart3", _ => "OnAgitStart" });
        return true;
    }

    /// <summary>guild_agit_end / guild_agit2_end / guild_agit3_end: false when that edition is not running.</summary>
    public bool AgitEnd(WoeType edition)
    {
        lock (Sync)
        {
            if (!_agit[(int)edition]) return false;
            _agit[(int)edition] = false;
        }
        NpcEvent?.Invoke("::" + edition switch { WoeType.SecondEdition => "OnAgitEnd2", WoeType.ThirdEdition => "OnAgitEnd3", _ => "OnAgitEnd" });
        return true;
    }

    /// <summary>agit_flag / agit2_flag / agit3_flag.</summary>
    public bool AgitActive(WoeType edition)
    {
        lock (Sync) return _agit[(int)edition];
    }

    // ---- flag NPCs -----------------------------------------------------------------------------

    /// <summary>
    /// flagemblem: nd->u.scr.guild_id = guildId, clif_guild_emblem_area(nd), and guild_flag_add / guild_flag_remove.
    /// Call on the NPC's map queue (or before its map runs).
    /// </summary>
    public void FlagEmblem(Npc nd, int guildId)
    {
        if (guildId < 0) return;
        lock (Sync)
        {
            var changed = nd.GuildId != guildId;
            nd.GuildId = guildId;
            nd.GuildEmblemId = MapSearch(guildId)?.EmblemId ?? 0; // status_get_emblem_id: guild_search(...)->emblem_id
            if (guildId != 0) _flags[nd.Id] = nd; // guild_flag_add
            else if (changed) _flags.Remove(nd.Id); // guild_flag_remove
        }
        FlagEmblemArea(nd);
    }

    /// <summary>clif_guild_emblem_area for an NPC.</summary>
    private static void FlagEmblemArea(Npc nd)
    {
        if (nd.Map is not { } map) return;
        var packet = new Protocol.ZcChangeGuild { Aid = (uint)nd.Id, GuildId = nd.GuildId, EmblemId = (uint)nd.GuildEmblemId };
        if (map.Actor.IsCurrent) map.SendArea(nd.X, nd.Y, packet);
        else map.Actor.Post(() => map.SendArea(nd.X, nd.Y, packet));
    }

    /// <summary>guild_emblem_changed: the flag NPCs of the guild show the new emblem. Call under the lock.</summary>
    private void FlagsEmblemChanged(Guild g)
    {
        foreach (var nd in _flags.Values)
        {
            if (nd.GuildId != g.GuildId) continue;
            nd.GuildEmblemId = g.EmblemId;
            FlagEmblemArea(nd);
        }
        GuardiansEmblemChanged(g); // guild.cpp:1629-1650
    }

    /// <summary>castle_guild_broken_sub: OnGuildBreak of each castle the guild held, then the castle has no owner. Call under the lock.</summary>
    private void CastleGuildBroken(int guildId)
    {
        foreach (var gc in Castles.Values)
        {
            if (gc.GuildId != guildId) continue;
            // We call castle_event::OnGuildBreak of all castles of the guild
            NpcEvent?.Invoke($"{gc.Info.Event}::OnGuildBreak");
            // Save the new 'owner', this should invoke guardian clean up and other such things.
            CastleDataSave(gc, (int)CastleData.GuildId, 0);
        }
    }
}
