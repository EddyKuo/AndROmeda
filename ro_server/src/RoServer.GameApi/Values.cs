// Immutable values the API hands out instead of game objects (P1).
namespace RoServer.GameApi;

public sealed record MapPosition(string Map, int X, int Y);

/// <param name="GmLevel">The group id (pc_get_group_id, conf/groups.yml Id), not its level.</param>
/// <param name="GroupLevel">The group's level (pc_get_group_level, conf/groups.yml Level): what rAthena compares between
/// players (@recall, @who, @where ...). Since 0.39.</param>
/// <param name="GroupName">The group's name (groups.yml Name, the "(%s)" title of @who). Since 0.39.</param>
/// <param name="Invisible">pc_isinvisible: OPTION_INVISIBLE (@hide). Since 0.39.</param>
public sealed record PlayerInfo(
    int CharId, int AccountId, string Name, int Class, int BaseLevel, int JobLevel, long BaseExp, long JobExp,
    int Zeny, int Hp, int MaxHp, int Sp, int MaxSp, MapPosition Position, MapPosition SavePoint, int GmLevel,
    int GroupLevel = 0, string GroupName = "", bool Invisible = false);

/// <summary>A stat @clonestat could not copy whole: msg 737 "'%s' (%d) cannot be cloned, limit (%d)."; Stat is the
/// status field name rAthena prints (str, agi, vit, int_, dex, luk, pow, sta, wis, spl, con, crt).</summary>
public sealed record StatCloneLimit(string Stat, int Value, int Limit);

public sealed record ItemAmount(int ItemId, int Amount);

/// <summary>A dialog line or menu entry: raw bytes as the script wrote them (§5.9).</summary>
public sealed record TextBytes(byte[] Bytes)
{
    public static TextBytes From(string latin1) => new(System.Text.Encoding.Latin1.GetBytes(latin1));
    public override string ToString() => System.Text.Encoding.Latin1.GetString(Bytes);
    public bool Equals(TextBytes? other) => other is not null && Bytes.AsSpan().SequenceEqual(other.Bytes);
    public override int GetHashCode() => Bytes.Length;
}

/// <summary>One inventory stack (rathena item: nameid, amount, equip, refine).</summary>
public sealed record InventoryEntry(int Index, int ItemId, int Amount, int Equip, int Refine);

/// <summary>What Player.Get leaves out: stats, points, death state and the inventory.</summary>
public sealed record PlayerDetail(
    PlayerInfo Info, int Str, int Agi, int Vit, int Int, int Dex, int Luk, int StatusPoint, int SkillPoint, int TraitPoint,
    bool Dead, int Weight, int MaxWeight, IReadOnlyList<InventoryEntry> Items);

/// <summary>A monster on a map. UnitId is its block id (what the client sees), MobId its mob_db id.</summary>
public sealed record MonsterInfo(int UnitId, int MobId, string Name, string Map, int X, int Y, int Hp, int MaxHp, int Level, bool OneTime);

/// <summary>
/// mob_once_spawn request. Monster is a mob id, an AegisName or a name, or -1 - MOBG_* for a random one of that group. X or Y below 0 means next to
/// the subject; 0 or outside the map means a random cell. Range above 0 scatters each monster within
/// Range cells of (X, Y) (what @monster does). Name null keeps the database name.
/// Event is the "NPC::OnLabel" run when the monster dies (Monster.Died); Size and Ai are mob_once_spawn's (SZ_*, AI_*).
/// X1/Y1 at or above 0 make an area spawn (mob_once_spawn_area): each monster on a random cell in X..X1, Y..Y1.
/// </summary>
public sealed record MonsterSpawn(string Map, int X, int Y, string Monster, int Amount = 1, string? Name = null, int Range = 0,
    string? Event = null, int Size = 0, int Ai = 0, int X1 = -1, int Y1 = -1);

/// <summary>
/// mob_clone_spawn request (rathena clone script command, @clone): a monster copy of the online character CharId on Map.
/// X or Y below 0 means next to that character; outside the map a random cell. MasterCharId (0: none) makes it the slave of
/// that online character; Mode above 0 replaces the clone's mode; Flag 1 makes it friendly (AI_ATTACK, no looting);
/// DurationMs above 0 removes it after that long. Event is the "NPC::OnLabel" run when it dies. Since 0.27.
/// </summary>
public sealed record MonsterClone(string Map, int X, int Y, int CharId, string? Event = null, int MasterCharId = 0, int Mode = 0,
    int Flag = 0, int DurationMs = 0);

/// <summary>A map as the API sees it.</summary>
public sealed record MapInfo(string Name, int Width, int Height, bool Loaded, int Players, int Monsters);

/// <summary>
/// What @mapinfo shows besides the map flags (rathena src/map/atcommand.cpp:4674-4964 ACMD_FUNC(mapinfo)). Users is
/// mapdata->users; NpcCount is mapdata->npc_num; Chats counts the players on the map who own a chat room and do not vend,
/// Vendings the vending players (the users counted have this map as mapindex). SkillDamage is mapdata->skill_damage
/// (the per-skill 'skill_damage' mapflag lines, by skill id). NoSaveMap / X / Y is mapdata->save (null map: the
/// character's own save point; X or Y -1: a random cell). Players, Npcs (mapdata->npc[] order) and ChatRooms are the
/// lists of @mapinfo 1, 2 and 3. Since 0.43.
/// </summary>
public sealed record MapReport(string Name, int Users, int NpcCount, int Chats, int Vendings,
    IReadOnlyList<MapReportSkillDamage> SkillDamage, string? NoSaveMap, int NoSaveX, int NoSaveY,
    IReadOnlyList<MapReportPlayer> Players, IReadOnlyList<MapReportNpc> Npcs, IReadOnlyList<MapReportChat> ChatRooms);

/// <summary>One mapdata->skill_damage entry: skill_get_name, the rates for players, monsters, bosses and others, the caster mask.</summary>
public sealed record MapReportSkillDamage(string SkillName, int Pc, int Mob, int Boss, int Other, int Caster);

/// <summary>
/// A player whose mapindex is the map. Session stands in for sd->fd: 0 for an autotrading character (no connection,
/// as rathena's fd 0), otherwise the account id (ro_server has no socket number).
/// </summary>
public sealed record MapReportPlayer(string Name, int Session, int X, int Y);

/// <summary>An NPC of mapdata->npc[]: nd->name, nd->exname, nd->ud.dir, nd->class_, x, y.</summary>
public sealed record MapReportNpc(string Name, string ExName, int Dir, int Class, int X, int Y);

/// <summary>A chat room owned by a player on the map: cd->title, the owner's name, cd->x/y, users, limit, pass, pub.</summary>
public sealed record MapReportChat(string Title, string Owner, int X, int Y, int Users, int Limit, string Password, bool Public);

/// <summary>server_info: what is running.</summary>
public sealed record ServerInfo(string ApiVersion, long NowMs, int Online, int LoadedMaps, int Items, int Monsters);

/// <summary>
/// One rathena item bonus: bonus (1 value), bonus2 (2) .. bonus5 (5). Type is the SP_* number of the bonus
/// constant (bStr = SP_STR); Values are the remaining arguments in order. A skill given by name (bonus2 bSkillAtk,
/// "MG_FIREBOLT",10) goes in Skill and its place in Values is 0.
/// </summary>
public sealed record StatusModifier(int Type, IReadOnlyList<int> Values, string? Skill = null);

/// <summary>npcv_status of npc_enable_target (src/map/npc.hpp:145-156).</summary>
public enum NpcView { Disable, Enable, HideOff, HideOn, CloakOff, CloakOn }

/// <summary>Whose idle clock IPlayerApi.IdleSeconds reads (0.48): sd->idletime, sd->idletime_hom, sd->idletime_mer.</summary>
public enum IdleClock { Player, Homunculus, Mercenary }

/// <summary>
/// An NPC as the API sees it. Map is null for floating NPCs. Enabled is !is_invisible; Hidden and Cloaked are
/// OPTION_HIDE and OPTION_CLOAK of its option. SpanX/SpanY are the OnTouch (or warp) span, -1 for none.
/// </summary>
public sealed record NpcInfo(int Id, TextBytes Name, string ExName, string? Map, int X, int Y, int Dir, int Class,
    bool Enabled, bool Hidden, bool Cloaked, int SpanX = -1, int SpanY = -1);

/// <summary>
/// An announce: Type holds rathena's BC_BLUE (0x10) / BC_WOE (0x20) colour flags; FontColor set sends ZC_BROADCAST2
/// with the font fields (FW_NORMAL = 400, size 12 by default).
/// </summary>
public sealed record BroadcastMessage(TextBytes Text, int Type = 0, long? FontColor = null, short FontType = 400, short FontSize = 12,
    short FontAlign = 0, short FontY = 0);

/// <summary>An item_db entry: Name is the display name (ename), Stackable is itemdb_isstackable2, Type the IT_* number.</summary>
public sealed record ItemInfo(int Id, string AegisName, string Name, int Type, bool Stackable, int Weight, int Slots);
