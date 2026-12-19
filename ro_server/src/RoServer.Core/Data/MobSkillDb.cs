// db/re/mob_skill_db.txt (and db/import/mob_skill_db.txt) and db/mob_chat_db.yml (and its import): the skills monsters
// use and the lines they say. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/mob.hpp s_mob_skill 196-208, s_mob_chat 210-214, MobSkillState 93-104, e_mob_skill_target 437-452,
//     e_mob_skill_condition 454-482; src/map/map.hpp MAX_MOBSKILL 71; src/map/mob.cpp MOB_MAX_DELAY 48;
//   src/map/mob.cpp MobChatDatabase::parseBodyNode 6320-6367, mob_parse_row_mobskilldb 6372-6623, mob_readskilldb
//     6628-6634 (sv_readdb with 19 columns, src/common/strlib.cpp:887-967), mob_skill_db_set_single_sub /
//     mob_skill_db_set_single / mob_skill_db_set 7110-7166 and the load order of mob_load 7170-7219 (chat first, then
//     db/re, then db/import).
// Differences: rathena keeps mob_skill_db in an unordered_map, so the order in which the global rows (negative mob ids)
// are appended is unspecified; here specific rows come first and global rows follow in file order. The global rows
// skip clones (mob_is_clone); a clone's own rows are built from the player (Units/MobClones.cs). Error messages go to the optional log.
using System.Text;
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>mob.hpp e_mob_skill_target.</summary>
public enum MobSkillTarget
{
    Target = 0, Random, Self, Friend, Master, Around5, Around6, Around7, Around8, Around1, Around2, Around3, Around4,
    Around = Around4,
}

/// <summary>mob.hpp e_mob_skill_condition.</summary>
public enum MobSkillCond
{
    None = -1, Always = 0, MyHpLtMaxRate, MyHpInRate, FriendHpLtMaxRate, FriendHpInRate, MyStatusOn, MyStatusOff, FriendStatusOn,
    FriendStatusOff, AttackPcGt, AttackPcGe, SlaveLt, SlaveLe, ClosedAttacked, LongRangeAttacked, AfterSkill, SkillUsed, CastTargeted,
    RudeAttacked, MasterHpLtMaxRate, MasterAttacked, Alchemist, Spawn, MobNearbyGt, GroundAttacked, DamagedGt, TrickCasting,
}

/// <summary>mob.hpp s_mob_skill: one row of mob_skill_db.</summary>
public sealed class MobSkillEntry
{
    /// <summary>MobSkillState; -1 is MSS_ANY.</summary>
    public int State { get; init; }
    public int SkillId { get; init; }
    public int SkillLv { get; init; }
    /// <summary>Chance out of 10000.</summary>
    public int Permillage { get; init; }
    public int CastTime { get; init; }
    public int Delay { get; init; }
    public bool Cancel { get; init; }
    public MobSkillCond Cond1 { get; init; }
    public long Cond2 { get; init; }
    public MobSkillTarget Target { get; init; }
    public int[] Val { get; init; } = new int[5];
    /// <summary>-1 for none.</summary>
    public int Emotion { get; init; } = -1;
    public int MsgId { get; init; }
}

/// <summary>mob.hpp s_mob_chat.</summary>
public sealed record MobChat(int Id, uint Color, string Message);

public sealed class MobSkillDb
{
    public const int MaxMobSkill = 50;                    // map.hpp:71 MAX_MOBSKILL
    public const int MobMaxDelay = 24 * 3600 * 1000;      // mob.cpp:48
    private const int ChatSizeMax = 255 + 1;              // map.hpp:286 CHAT_SIZE_MAX

    /// <summary>mob.hpp MobSkillState values as the txt file names them (mob.cpp:6373-6386).</summary>
    public const int MssAny = -1, MssIdle = 0, MssWalk = 1, MssLoot = 2, MssDead = 3, MssBerserk = 4, MssAngry = 5, MssRush = 6,
        MssFollow = 7, MssAnyTarget = 8;

    private static readonly (string Name, int Id)[] States =
    [
        ("any", MssAny), ("idle", MssIdle), ("walk", MssWalk), ("loot", MssLoot), ("dead", MssDead), ("attack", MssBerserk),
        ("angry", MssAngry), ("chase", MssRush), ("follow", MssFollow), ("anytarget", MssAnyTarget),
    ];

    private static readonly (string Name, MobSkillCond Id)[] Cond1Names =
    [
        ("always", MobSkillCond.Always), ("myhpltmaxrate", MobSkillCond.MyHpLtMaxRate), ("myhpinrate", MobSkillCond.MyHpInRate),
        ("friendhpltmaxrate", MobSkillCond.FriendHpLtMaxRate), ("friendhpinrate", MobSkillCond.FriendHpInRate),
        ("mystatuson", MobSkillCond.MyStatusOn), ("mystatusoff", MobSkillCond.MyStatusOff), ("friendstatuson", MobSkillCond.FriendStatusOn),
        ("friendstatusoff", MobSkillCond.FriendStatusOff), ("attackpcgt", MobSkillCond.AttackPcGt), ("attackpcge", MobSkillCond.AttackPcGe),
        ("slavelt", MobSkillCond.SlaveLt), ("slavele", MobSkillCond.SlaveLe), ("closedattacked", MobSkillCond.ClosedAttacked),
        ("longrangeattacked", MobSkillCond.LongRangeAttacked), ("skillused", MobSkillCond.SkillUsed), ("afterskill", MobSkillCond.AfterSkill),
        ("casttargeted", MobSkillCond.CastTargeted), ("rudeattacked", MobSkillCond.RudeAttacked),
        ("masterhpltmaxrate", MobSkillCond.MasterHpLtMaxRate), ("masterattacked", MobSkillCond.MasterAttacked),
        ("alchemist", MobSkillCond.Alchemist), ("onspawn", MobSkillCond.Spawn), ("mobnearbygt", MobSkillCond.MobNearbyGt),
        ("groundattacked", MobSkillCond.GroundAttacked), ("damagedgt", MobSkillCond.DamagedGt), ("trickcasting", MobSkillCond.TrickCasting),
    ];

    /// <summary>cond2 constants (mob.cpp:6420-6433); -1 is SC_NONE ("anybad").</summary>
    private static readonly (string Name, int Sc)[] Cond2Names =
    [
        ("anybad", -1), ("stone", 0), ("freeze", 1), ("stun", 2), ("sleep", 3), ("poison", 4), ("curse", 5), ("silence", 6),
        ("confusion", 7), ("blind", 8), ("hiding", 24), ("sight", 88),
    ];

    private static readonly (string Name, MobSkillTarget Id)[] TargetNames =
    [
        ("target", MobSkillTarget.Target), ("randomtarget", MobSkillTarget.Random), ("self", MobSkillTarget.Self),
        ("friend", MobSkillTarget.Friend), ("master", MobSkillTarget.Master), ("around5", MobSkillTarget.Around5),
        ("around6", MobSkillTarget.Around6), ("around7", MobSkillTarget.Around7), ("around8", MobSkillTarget.Around8),
        ("around1", MobSkillTarget.Around1), ("around2", MobSkillTarget.Around2), ("around3", MobSkillTarget.Around3),
        ("around4", MobSkillTarget.Around4), ("around", MobSkillTarget.Around),
    ];

    /// <summary>mob_skill_db: the rows of each mob id (negative ids are the global groups), in insertion order.</summary>
    private readonly Dictionary<int, List<MobSkillEntry>> _rows = new();
    private readonly List<int> _rowOrder = [];
    /// <summary>s_mob_db::skill after mob_skill_db_set.</summary>
    private readonly Dictionary<int, IReadOnlyList<MobSkillEntry>> _byMob = new();
    private readonly Dictionary<int, MobChat> _chat = new();

    public static MobSkillDb Empty { get; } = new();

    private static readonly IReadOnlyList<MobSkillEntry> None = [];

    /// <summary>md->db->skill for a monster id.</summary>
    public IReadOnlyList<MobSkillEntry> Of(int mobId) => _byMob.GetValueOrDefault(mobId, None);

    public MobChat? Chat(int id) => _chat.GetValueOrDefault(id);

    public int MobCount => _byMob.Count;

    public static MobSkillDb Load(RathenaPaths paths, MobDb mobs, SkillDb skills, BattleConfig bc, Action<string>? log = null)
    {
        var db = new MobSkillDb();
        foreach (var n in Bodies(paths, "db/mob_chat_db.yml", "MOB_CHAT_DB")) db.ParseChat(n, log); // load before mob_skill_db
        if (bc.Get("mob_skill_rate", 100) == 0) return db; // "Mob skill use disabled. Not reading mob skills." (mob.cpp:6629-6632)
        foreach (var rel in new[] { "db/re/mob_skill_db.txt", "db/import/mob_skill_db.txt" })
        {
            var file = paths.Resolve(rel);
            if (!File.Exists(file)) continue;
            var lineNo = 0;
            var lastMobId = 0;
            foreach (var raw in File.ReadLines(file, Encoding.Latin1))
            {
                lineNo++;
                var line = raw;
                var c = line.IndexOf("//", StringComparison.Ordinal);
                if (c >= 0) line = line[..c];
                if (line.Length == 0) continue;
                var f = line.Split(',');
                if (f.Length != 19)
                {
                    log?.Invoke($"sv_readdb: wrong number of columns in line {lineNo} of \"{rel}\" (found {f.Length}, need 19).");
                    continue;
                }
                db.ParseRow(f, lineNo, mobs, skills, bc, log, ref lastMobId);
            }
        }
        db.Set(mobs, log);
        return db;
    }

    // Ported from rathena src/map/mob.cpp:6320-6367 (commit 1c33058), GPL-3.0
    private void ParseChat(YamlMappingNode node, Action<string>? log)
    {
        if (!Has(node, "Id")) return;
        var id = Int(node, "Id");
        var exists = _chat.TryGetValue(id, out var chat);
        if (!exists && !Has(node, "Dialog")) return;
        uint color = chat?.Color ?? 0xFF0000;
        if (Str(node, "Color") is { } hex) color = ParseUInt(hex);
        var msg = chat?.Message ?? "";
        if (Str(node, "Dialog") is { } d)
        {
            if (Encoding.UTF8.GetByteCount(d) > ChatSizeMax - 1)
            {
                log?.Invoke($"mob_chat_db: Message too long! (id {id})");
                return;
            }
            msg = d;
        }
        _chat[id] = new MobChat(id, color, msg);
    }

    /// <summary>strtoul(s, nullptr, 0): hex with 0x, octal with a leading 0, else decimal.</summary>
    private static uint ParseUInt(string s)
    {
        s = s.Trim();
        try
        {
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return Convert.ToUInt32(s[2..], 16);
            if (s.Length > 1 && s[0] == '0') return Convert.ToUInt32(s[1..], 8);
            return uint.TryParse(s, out var v) ? v : 0;
        }
        catch (FormatException) { return 0; }
    }

    /// <summary>atoi: leading spaces, sign, digits; 0 when nothing parses.</summary>
    private static long Atoi(string s)
    {
        s = s.TrimStart();
        var i = 0;
        var neg = false;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) { neg = s[i] == '-'; i++; }
        long v = 0;
        while (i < s.Length && char.IsAsciiDigit(s[i])) v = v * 10 + (s[i++] - '0');
        return neg ? -v : v;
    }

    /// <summary>strtol(s, nullptr, 0).</summary>
    private static int Strtol0(string s)
    {
        s = s.Trim();
        var neg = s.StartsWith('-');
        var body = neg || s.StartsWith('+') ? s[1..] : s;
        long v;
        try
        {
            if (body.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) v = Convert.ToInt64(body[2..], 16);
            else if (body.Length > 1 && body[0] == '0' && body.All(char.IsAsciiDigit)) v = Convert.ToInt64(body[1..], 8);
            else v = Atoi(body);
        }
        catch (Exception e) when (e is FormatException or ArgumentException) { v = Atoi(body); }
        return (int)(neg ? -v : v);
    }

    // Ported from rathena src/map/mob.cpp:6372-6623 (commit 1c33058), GPL-3.0
    private void ParseRow(string[] str, int lineNo, MobDb mobs, SkillDb skills, BattleConfig bc, Action<string>? log, ref int lastMobId)
    {
        var mobId = (int)Atoi(str[0]);
        var mob = mobs.Get(mobId);
        if (mobId > 0 && mob is null)
        {
            if (mobId != lastMobId)
            {
                log?.Invoke($"mob_parse_row_mobskilldb: Non existant Mob id {mobId}");
                lastMobId = mobId;
            }
            return;
        }
        if (mobId == 0) return;

        var exists = _rows.TryGetValue(mobId, out var list);
        if (str[1] == "clear" && exists)
        {
            _rows.Remove(mobId);
            _rowOrder.Remove(mobId);
            log?.Invoke($"Cleared skill for mob id '{mobId}'");
            return;
        }
        list ??= [];
        if (list.Count >= MaxMobSkill)
        {
            if (mobId != lastMobId)
            {
                log?.Invoke($"mob_parse_row_mobskilldb: Too many skills for monster {mobId}");
                lastMobId = mobId;
            }
            return;
        }

        var si = Array.FindIndex(States, s => s.Name == str[2]);
        if (si < 0)
        {
            log?.Invoke($"mob_parse_row_mobskilldb: Unrecognized state '{str[2]}' in line {lineNo}");
            return;
        }
        var state = States[si].Id;

        var skillId = (int)Atoi(str[3]);
        if (skills.Get(skillId) is not { } sk)
        {
            log?.Invoke($"mob_parse_row_mobskilldb: Invalid Skill ID ({skillId}) for mob {mobId}");
            return;
        }

        var lv = (int)Atoi(str[4]);
        if (lv <= 0) lv = 1;
        var maxLv = bc.Get("mob_max_skilllvl", 100);
        if (lv > maxLv) lv = maxLv; // we strip max skill level

        // Apply battle_config modifiers to rate (permillage) and delay [Skotlex]
        var rateConf = bc.Get("mob_skill_rate", 100);
        var tmp = (int)Atoi(str[5]);
        if (rateConf != 100) tmp = tmp * rateConf / 100;
        var permillage = tmp > 10000 ? 10000 : tmp == 0 && rateConf != 0 ? 1 : tmp;
        var casttime = (int)Atoi(str[6]);
        var delay = (int)Atoi(str[7]);
        var delayConf = bc.Get("mob_skill_delay", 100);
        if (delayConf != 100) delay = delay * delayConf / 100;
        if (delay < 0 || delay > MobMaxDelay) delay = MobMaxDelay; // time overflow?
        var cancel = Atoi(str[8]) != 0 || str[8] == "yes";

        var ti = Array.FindIndex(TargetNames, t => t.Name == str[9]);
        var target = MobSkillTarget.Target;
        if (ti >= 0) target = TargetNames[ti].Id;
        else log?.Invoke($"mob_parse_row_mobskilldb: Unrecognized target {str[9]} for {mobId}");

        // Check that the target condition is right for the skill type. [Skotlex]
        if (Skills.UnitSkill.CastTypeOf(sk) == Skills.CastType.Ground)
        {
            if (target > MobSkillTarget.Around)
            {
                log?.Invoke($"mob_parse_row_mobskilldb: Wrong mob skill target for ground skill {skillId} ({sk.Name}) for {mobId}.");
                target = MobSkillTarget.Target;
            }
        }
        else if (target > MobSkillTarget.Master)
        {
            log?.Invoke($"mob_parse_row_mobskilldb: Wrong mob skill target 'around' for non-ground skill {skillId} ({sk.Name}) for {mobId}.");
            target = MobSkillTarget.Target;
        }

        var c1 = Array.FindIndex(Cond1Names, k => k.Name == str[10]);
        var cond1 = MobSkillCond.None;
        if (c1 >= 0) cond1 = Cond1Names[c1].Id;
        else log?.Invoke($"mob_parse_row_mobskilldb: Unrecognized condition 1 {str[10]} for {mobId}");

        long cond2 = Atoi(str[11]); // numeric value
        var c2 = Array.FindIndex(Cond2Names, k => k.Name == str[11]); // or special constant
        if (c2 >= 0) cond2 = Cond2Names[c2].Sc;

        var val = new int[5];
        for (var k = 0; k < 5; k++) val[k] = Strtol0(str[12 + k]);

        // mob.cpp:6579-6593: NPC_EMOTION back to the base mode, NPC_EMOTION_ON adds a mode
        if (sk.Name == "NPC_EMOTION" && mobId > 0 && val[1] == (int)mob!.Mode)
        {
            val[1] = 0;
            val[4] = 1; // request to return mode to normal.
        }
        if (sk.Name == "NPC_EMOTION_ON" && mobId > 0 && val[1] != 0)
        {
            // Remove aggressive mode when the new mob type is passive.
            if ((val[1] & (int)MobMode.Aggressive) == 0) val[3] |= (int)MobMode.Aggressive;
            val[2] |= val[1]; // Add the new mode.
            val[1] = 0; // Do not "set" it.
        }

        var emotion = str[17].Length > 0 ? (int)Atoi(str[17]) : -1;
        var msgId = 0;
        var chatField = str[18].TrimEnd('\r', '\n');
        if (chatField.Length > 0)
        {
            var id = (ushort)Atoi(chatField);
            if (_chat.ContainsKey(id)) msgId = id;
            else log?.Invoke($"mob_parse_row_mobskilldb: Unknown chat ID {chatField} for monster {mobId}.");
        }

        list.Add(new MobSkillEntry
        {
            State = state, SkillId = skillId, SkillLv = lv, Permillage = permillage, CastTime = casttime, Delay = delay, Cancel = cancel,
            Target = target, Cond1 = cond1, Cond2 = cond2, Val = val, Emotion = emotion, MsgId = msgId,
        });
        if (!exists)
        {
            _rows[mobId] = list;
            _rowOrder.Add(mobId);
        }
    }

    // Ported from rathena src/map/mob.cpp:7110-7166 (commit 1c33058), GPL-3.0
    private void Set(MobDb mobs, Action<string>? log)
    {
        var lists = new Dictionary<int, List<MobSkillEntry>>();
        void SetSub(MobData mob, List<MobSkillEntry> rows, int srcId)
        {
            if (!lists.TryGetValue(mob.Id, out var dst)) lists[mob.Id] = dst = [];
            var i = 0;
            for (; dst.Count < MaxMobSkill && i < rows.Count; i++) dst.Add(rows[i]);
            if (i < rows.Count)
                log?.Invoke($"Monster '{mob.AegisName}' ({mob.Id}, src:{srcId}) reaches max skill limit {MaxMobSkill}. Ignores '{rows.Count - i}' skills left.");
        }
        foreach (var id in _rowOrder.Where(i => i >= 0).Concat(_rowOrder.Where(i => i < 0)))
        {
            var rows = _rows[id];
            if (id >= 0)
            {
                if (mobs.Get(id) is { } mob) SetSub(mob, rows, id);
                continue;
            }
            // Global skill: -1 bosses, -2 normal monsters, -3 all
            var g = -id;
            foreach (var mob in mobs.All.OrderBy(m => m.Id))
            {
                var boss = (mob.Mode & MobMode.StatusImmune) != 0;
                if ((g & 1) == 0 && boss) continue;
                if ((g & 2) == 0 && !boss) continue;
                SetSub(mob, rows, id);
            }
        }
        foreach (var (id, l) in lists) _byMob[id] = l;
    }
}
