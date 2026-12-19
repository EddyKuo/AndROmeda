// Castle guardians and the castle's Emperium (md->guardian_data).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/mob.cpp:853-856 (mob_spawn_guardian: a mob id <= 0 picks from the random groups, Data/MobSummonDb.cs)
//  - src/map/mob.cpp:697-716 (mob_once_spawn: the Emperium on a castle map gets guardian data),
//    785-829 mob_spawn_guardian_sub, 835-936 mob_spawn_guardian, 2958-2959 (mob_dead: a dead guardian is no
//    longer visible), 3682-3718 mob_guardian_guildchange
//  - src/map/unit.cpp:4090-4106 (unit_free: the castle forgets the guardian's unit id)
//  - src/map/guild.cpp:2398-2420 (guild_castledatasave: CD_GUILD_ID changes the guardians' side, CD_CURRENT_DEFENSE
//    recalculates their status), 1629-1650 (guild_emblem_changed: the guardians show the new emblem)
//  - src/map/script.cpp:14597-14631 BUILDIN_FUNC(guardian), 14681-14715 BUILDIN_FUNC(guardianinfo)
// Guardians live on their castle map: everything that touches a guardian Mob runs on that map's queue; the castle
// data (GuildCastle) is guarded by the guild lock. Only guardian[i].visible is saved (guild_castle.visible_g);
// a guardian's HP comes from status_calc_mob (GuardianData.ApplyStatus) whenever it spawns or the defense changes.
//  - src/map/clif.cpp:10024-10036 (clif_name BL_MOB: a guild's guardian shows its guild and castle name)
// Left out: the guardian AI's own target rules beyond battle_check_target (Battle/WoeBattle.cs).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Social;

public sealed partial class GuildService
{
    /// <summary>GD_GUARDUP (mmo.hpp e_guild_skill).</summary>
    public const int GdGuardup = 10003;

    private MapInstance? CastleMap(GuildCastle gc) => world.Map(gc.Info.Map);

    /// <summary>
    /// mob_spawn_guardian: spawns a guardian (or, without an index, a temporary one) on a castle map. Returns its unit id,
    /// 0 when refused. Call on the castle map's queue.
    /// </summary>
    public int SpawnGuardian(MapInstance map, int x, int y, string name, int mobId, string ev, int guardian, bool hasIndex)
    {
        var bc = world.Data.Battle;
        if (mobId <= 0)
        {
            mobId = world.Data.MobSummon.RandomId(-mobId - 1, MobSummonDb.Rmf.DbRate, 0, map.Random, error: m => OnError(new InvalidOperationException(m)));
            if (mobId == 0) return 0;
        }
        if (!hasIndex) guardian = -1;
        else if (guardian < 0 || guardian >= CastleDb.MaxGuardians)
        {
            OnError(new InvalidOperationException($"mob_spawn_guardian: Invalid guardian index {guardian} for guardian {mobId} (castle map {map.Name})"));
            return 0;
        }
        if ((x <= 0 || y <= 0) && !Spawner.SearchFreeCell(map, ref x, ref y, -1, -1, 1, 50, bc))
        {
            OnError(new InvalidOperationException($"mob_spawn_guardian: Couldn't locate a spawn cell for guardian class {mobId} (index {guardian}) at castle map {map.Name}"));
            return 0;
        }
        if (world.Data.Mobs.Get(mobId) is not { } mob) return 0; // mob_parse_dataset
        GuildCastle gc;
        Guild? g = null;
        lock (Sync)
        {
            if (CastleByMap(map.Name) is not { } found)
            {
                OnError(new InvalidOperationException($"mob_spawn_guardian: No castle set at map {map.Name}"));
                return 0;
            }
            gc = found;
            if (gc.GuildId == 0)
                OnError(new InvalidOperationException($"mob_spawn_guardian: Spawning guardian {mobId} on a castle with no guild (castle map {map.Name})"));
            else
                g = MapSearch(gc.GuildId);
            if (hasIndex && gc.GuardianId[guardian] != 0
                && map.Find(gc.GuardianId[guardian]) is Mob md2 && md2.Guardian?.Number == guardian)
            {
                OnError(new InvalidOperationException($"mob_spawn_guardian: Attempted to spawn guardian in position {guardian} which already has a guardian (castle map {map.Name})"));
                return 0;
            }
        }
        var md = new Mob(world.NewUnitId(), mob, null, Spawner.ParseName(name, mob), 0, x, y)
        {
            HpBars = bc.Get("monster_hp_bars_info", 1) != 0,
            NpcEvent = ev,
        };
        var gd = new GuardianData(gc, guardian);
        lock (Sync)
        {
            gd.GuildId = gc.GuildId;
            if (hasIndex) gc.GuardianId[guardian] = md.Id; // permanent guardian
            else
            {
                var i = gc.TempGuardians.IndexOf(0); // temporary guardian
                if (i < 0) gc.TempGuardians.Add(md.Id); else gc.TempGuardians[i] = md.Id;
            }
            if (g is not null) SetGuardianGuild(gd, g);
        }
        md.Guardian = gd;
        if (g is null && gd.GuildId != 0)
        {
            var guildId = gd.GuildId;
            map.Actor.AddTimer(map.Now + bc.Get("mob_respawn_time", 1000), _ => GuardianGuildSub(map, md.Id, guildId));
        }
        if (Spawner.Spawn(map, md) != 0) return 0;
        return md.Id;
    }

    private static void SetGuardianGuild(GuardianData gd, Guild g)
    {
        gd.EmblemId = g.EmblemId;
        gd.GuildName = g.Name;
        gd.GuardupLv = g.SkillLevel(GdGuardup);
    }

    /// <summary>mob_once_spawn: an Emperium spawned on a castle map belongs to the castle. Call on the map's queue, before it spawns.</summary>
    public void EmperiumSpawned(MapInstance map, Mob md)
    {
        if (md.Data.Id != GuardianData.EmperiumId) return;
        int guildId;
        lock (Sync)
        {
            if (CastleByMap(map.Name) is not { } gc) return;
            var gd = new GuardianData(gc, CastleDb.MaxGuardians) { GuildId = gc.GuildId };
            if (MapSearch(gc.GuildId) is { } g)
            {
                gd.EmblemId = g.EmblemId;
                gd.GuildName = g.Name;
            }
            md.Guardian = gd;
            if (MapSearch(gc.GuildId) is not null || gc.GuildId == 0) return;
            guildId = gc.GuildId; // guild is not yet available, retry after the configured timespan
        }
        map.Actor.AddTimer(map.Now + world.Data.Battle.Get("mob_respawn_time", 1000), _ => GuardianGuildSub(map, md.Id, guildId));
    }

    /// <summary>mob_spawn_guardian_sub: the guild data arrived late (or never: the castle or guardian is given up).</summary>
    private void GuardianGuildSub(MapInstance map, int id, int guildId)
    {
        if (map.Find(id) is not Mob md || md.Guardian is not { } gd) return; // removed in the meantime
        int guardupLv;
        lock (Sync)
        {
            if (MapSearch(guildId) is not { } g)
            {
                // Liberate castle, if the guild is not found this is an error!
                OnError(new InvalidOperationException($"mob_spawn_guardian_sub: Couldn't load guild {guildId}!"));
                if (md.Data.Id == GuardianData.EmperiumId)
                {
                    gd.GuildId = 0;
                    if (gd.Castle.GuildId != 0) CastleDataSave(gd.Castle, (int)CastleData.GuildId, 0); // free castle up
                    return;
                }
                if (gd.HasIndex && gd.Castle.GuardianVisible[gd.Number])
                    CastleDataSave(gd.Castle, (int)CastleData.EnabledGuardian00 + gd.Number, 0);
                guardupLv = -1;
            }
            else
            {
                SetGuardianGuild(gd, g);
                guardupLv = gd.GuardupLv;
            }
        }
        if (guardupLv < 0) FreeGuardian(map, md); // unit_free(md, CLR_OUTSIGHT): remove guardian
        else if (guardupLv > 0) md.CalcFirst(md.Map is { } sizeMap ? RoServer.Core.Battle.Combat.Conf(sizeMap) : null); // status_calc_mob(md, SCO_NONE): give bonuses
    }

    /// <summary>mob_dead: a dead permanent guardian is no longer visible; one-time monsters are freed. Call on the map's queue.</summary>
    public void GuardianDead(MapInstance map, Mob md)
    {
        if (md.Guardian is not { } gd) return;
        lock (Sync)
            if (gd.HasIndex) CastleDataSave(gd.Castle, (int)CastleData.EnabledGuardian00 + gd.Number, 0);
        if (md.Spawn is null) ForgetGuardian(md);
    }

    /// <summary>unit_free's guardian part: the castle forgets the unit id.</summary>
    private void ForgetGuardian(Mob md)
    {
        if (md.Guardian is not { } gd) return;
        lock (Sync)
        {
            var gc = gd.Castle;
            if (gd.HasIndex) { if (gc.GuardianId[gd.Number] == md.Id) gc.GuardianId[gd.Number] = 0; }
            else
            {
                var i = gc.TempGuardians.IndexOf(md.Id);
                if (i >= 0) gc.TempGuardians[i] = 0;
            }
        }
        md.Guardian = null;
    }

    private void FreeGuardian(MapInstance map, Mob md)
    {
        ForgetGuardian(md);
        if (map.Find(md.Id) == md) map.Remove(md, VanishType.OutOfSight);
    }

    /// <summary>mob_guardian_guildchange. Call on the castle map's queue.</summary>
    private void GuardianGuildChange(MapInstance map, Mob md)
    {
        if (md.Guardian is not { } gd) return;
        lock (Sync)
        {
            if (gd.Castle.GuildId == 0)
            {
                // Castle with no owner? Delete the guardians. But don't delete the emperium, just clear its guild data
                if (md.Data.Id == GuardianData.EmperiumId)
                {
                    gd.GuildId = 0;
                    gd.EmblemId = 0;
                    gd.GuildName = "";
                    return;
                }
                if (gd.HasIndex && gd.Castle.GuardianVisible[gd.Number])
                    CastleDataSave(gd.Castle, (int)CastleData.EnabledGuardian00 + gd.Number, 0);
            }
            else if (MapSearch(gd.Castle.GuildId) is { } g)
            {
                gd.GuildId = g.GuildId;
                SetGuardianGuild(gd, g);
                return;
            }
            else
            {
                OnError(new InvalidOperationException($"mob_guardian_guildchange: New Guild (id {gd.GuildId}) does not exists!"));
                if (gd.HasIndex) CastleDataSave(gd.Castle, (int)CastleData.EnabledGuardian00 + gd.Number, 0);
            }
        }
        FreeGuardian(map, md);
    }

    /// <summary>
    /// The visible permanent guardians of a castle with a unit id (guild_castledatasave's loops), handed to the
    /// castle map's queue. Call under the lock.
    /// </summary>
    private void ForEachGuardian(GuildCastle gc, Action<MapInstance, Mob> action, bool temporaryToo = false)
    {
        var ids = new List<int>();
        for (var i = 0; i < CastleDb.MaxGuardians; i++)
            if (gc.GuardianVisible[i] && gc.GuardianId[i] != 0) ids.Add(gc.GuardianId[i]);
        if (temporaryToo) ids.AddRange(gc.TempGuardians.Where(id => id != 0));
        if (ids.Count == 0 || CastleMap(gc) is not { } map) return;
        void Run()
        {
            foreach (var id in ids)
                if (map.Find(id) is Mob md && md.Guardian is not null) action(map, md);
        }
        if (map.Actor.IsCurrent) Run(); else map.Actor.Post(Run);
    }

    /// <summary>guild_castledatasave CD_GUILD_ID: the guardians change sides. Call under the lock.</summary>
    private void GuardiansGuildChanged(GuildCastle gc) => ForEachGuardian(gc, GuardianGuildChange);

    /// <summary>guild_castledatasave CD_CURRENT_DEFENSE: recalculate guardian HP. Call under the lock.</summary>
    private void GuardiansDefenseChanged(GuildCastle gc) => ForEachGuardian(gc, (_, md) =>
    {
        if (md.Guardian is { GuardupLv: > 0 } || md.Data.Id == GuardianData.EmperiumId) md.CalcFirst(md.Map is { } sizeMap ? RoServer.Core.Battle.Combat.Conf(sizeMap) : null); // status_calc_mob(gd, SCO_NONE)
    });

    /// <summary>guild_emblem_changed: the guardians of the guild's castles show the new emblem. Call under the lock.</summary>
    private void GuardiansEmblemChanged(Guild g)
    {
        foreach (var gc in Castles.Values)
        {
            if (gc.GuildId != g.GuildId) continue;
            var emblem = g.EmblemId;
            var ids = gc.GuardianId.Where(id => id != 0).Concat(gc.TempGuardians.Where(id => id != 0)).ToList();
            if (ids.Count == 0 || CastleMap(gc) is not { } map) continue;
            void Run()
            {
                foreach (var id in ids)
                    if (map.Find(id) is Mob { Guardian: { } gd }) gd.EmblemId = emblem;
            }
            if (map.Actor.IsCurrent) Run(); else map.Actor.Post(Run);
        }
    }

    /// <summary>
    /// guardianinfo: type 0 visible, 1 max HP, 2 HP; -1 for no castle, a bad index, an invisible or missing guardian
    /// or another type. Call on the castle map's queue.
    /// </summary>
    public int GuardianInfo(MapInstance map, int id, int type)
    {
        int unitId;
        lock (Sync)
        {
            if (CastleByMap(map.Name) is not { } gc || id < 0 || id >= CastleDb.MaxGuardians) return -1;
            if (type == 0) return gc.GuardianVisible[id] ? 1 : 0;
            if (!gc.GuardianVisible[id]) return -1;
            unitId = gc.GuardianId[id];
        }
        if (map.Find(unitId) is not Mob gd) return -1;
        return type switch { 1 => gd.MaxHp, 2 => gd.Hp, _ => -1 };
    }

    /// <summary>
    /// clif_name for a guardian of a guild: ZC_ACK_REQNAMEALL with the monster's name, the guild name and the castle
    /// name (safestrncpy to NAME_LENGTH). Null for other monsters. Call on the guardian's map queue.
    /// </summary>
    public static Protocol.ZcAckReqnameall2? GuardianNamePacket(Mob md)
    {
        if (md.Guardian is not { GuildId: not 0 } gd) return null;
        static byte[] N(string s) { var b = GuildPackets.B(s); return b.Length > 23 ? b[..23] : b; }
        return new Protocol.ZcAckReqnameall2
        {
            Gid = md.Id, UnitName = N(md.DisplayName), GuildName = N(gd.GuildName), PositionName = N(gd.Castle.Info.Name),
        };
    }

    /// <summary>The castle's guardian unit id at an index (tests and tools); 0 for none.</summary>
    public int GuardianUnitId(int castleId, int index)
    {
        lock (Sync) return Castles.TryGetValue(castleId, out var gc) && index >= 0 && index < CastleDb.MaxGuardians ? gc.GuardianId[index] : 0;
    }
}
