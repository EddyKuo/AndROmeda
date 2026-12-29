// Monster database: db/mob_db.yml with its imports (Renewal mode). Ported from
// rathena src/map/mob.cpp (commit 1c33058), GPL-3.0: s_mob_db defaults
// (4938-4970), MobDatabase::parseBodyNode, parseDropNode and loadingFinished
// (5537-5600), and the BL_MOB branch of status_calc_misc (status.cpp:2600).
// RaceGroups (mob.cpp:5287-5320) fill Race2. Not read: skills (mob_skill_db), MvpExp per-player rules. Sprite views come
// from mob_avail.yml (Data/MobAvailDb.cs); clone entries (mob.cpp:4585-4806) are added by Units/MobClones.cs.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>s_mob_drop. Options is randomopt_group: the random options the dropped piece gets (mob_setdropitem_option).</summary>
public sealed record MobDrop(int ItemId, int Rate, bool StealProtected, RandomOptionGroup? Options = null);

[Flags]
public enum MobMode : uint
{
    None = 0, CanMove = 0x1, Looter = 0x2, Aggressive = 0x4, Assist = 0x8, CastSensorIdle = 0x10, NoRandomWalk = 0x20,
    NoCast = 0x40, CanAttack = 0x80, CastSensorChase = 0x200, ChangeChase = 0x400, Angry = 0x800,
    ChangeTargetMelee = 0x1000, ChangeTargetChase = 0x2000, TargetWeak = 0x4000, RandomTarget = 0x8000,
    IgnoreMelee = 0x10000, IgnoreMagic = 0x20000, IgnoreRanged = 0x40000, Mvp = 0x80000, IgnoreMisc = 0x100000,
    KnockbackImmune = 0x200000, TeleportBlock = 0x400000, FixedItemDrop = 0x1000000, Detector = 0x2000000,
    StatusImmune = 0x4000000, SkillImmune = 0x8000000,
}

public enum MobClass { Normal = 0, Boss = 1, Guardian = 2, Battlefield = 4, Event = 5 }

/// <summary>unit.hpp view_data: the sprite and the player look parts (look[LOOK_MAX], sex).</summary>
public sealed class MobView
{
    /// <summary>map.hpp enum _look: LOOK_MAX.</summary>
    public const int LookMax = 14;
    public const int LookBase = 0, LookHair = 1, LookWeapon = 2, LookHeadBottom = 3, LookHeadTop = 4, LookHeadMid = 5,
        LookHairColor = 6, LookClothesColor = 7, LookShield = 8, LookShoes = 9, LookBody = 10, LookRobe = 12, LookBody2 = 13;

    public int[] Look { get; } = new int[LookMax];
    /// <summary>vd.sex: SEX_FEMALE 0 (the zeroed default), SEX_MALE 1.</summary>
    public int Sex { get; set; }
    /// <summary>pcdb_checkid(look[LOOK_BASE]): the sprite is a job, so the client draws a player (clif_bl_type PC_TYPE).</summary>
    public bool PcSprite { get; set; }

    /// <summary>s_mob_db's view after mob_db: look[LOOK_BASE] = id (mob.cpp:4997).</summary>
    public static MobView Of(int mobId)
    {
        var v = new MobView();
        v.Look[LookBase] = mobId;
        return v;
    }

    /// <summary>memcpy of a view_data (mob_set_dynamic_viewdata).</summary>
    public MobView Copy()
    {
        var v = new MobView { Sex = Sex, PcSprite = PcSprite };
        Look.CopyTo(v.Look, 0);
        return v;
    }
}

public sealed class MobData
{
    public int Id { get; init; }
    public string AegisName { get; set; } = "";
    public string Name { get; set; } = "";
    public string JapaneseName { get; set; } = "";
    public int Level { get; set; } = 1;
    public long BaseExp { get; set; }
    public long JobExp { get; set; }
    public long MvpExp { get; set; }
    /// <summary>AttackRange is Status.Rhw.Range; SkillRange (view) and ChaseRange as in rathena range2/range3.</summary>
    public int ViewRange { get; set; }
    public int ChaseRange { get; set; }
    public int Race { get; set; }
    /// <summary>s_mob_db::race2: the e_race2 groups of the RaceGroups node, in the order they were turned on.</summary>
    public List<int> Race2 { get; } = [];
    public int Element { get; set; }
    public int ElementLevel { get; set; } = 1;
    public MobMode Mode { get; set; } = MobMode.None; // MONSTER_TYPE_06
    public MobClass Class { get; set; }
    public int ClientAttackMotion { get; set; }
    public int DamageTaken { get; set; } = 100;
    public List<MobDrop> Drops { get; } = [];
    public List<MobDrop> MvpDrops { get; } = [];
    /// <summary>The base status rathena keeps in s_mob_db::status, after loadingFinished (a clone's is the player's).</summary>
    public StatusData Status { get; init; } = new() { MaxHp = 1, MaxSp = 1, Str = 1, Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1, Speed = 150, Adelay = 100, Amotion = 100, Size = 0 };

    private MobView? _view;
    /// <summary>s_mob_db::vd: look[LOOK_BASE] is the mob id unless mob_avail.yml (Data/MobAvailDb.cs) or a clone changes it.</summary>
    public MobView View { get => _view ??= MobView.Of(Id); set => _view = value; }
    /// <summary>s_mob_db::option: OPTION_* given to the monster when it spawns (mob_avail.yml Options, a clone's sc.option).</summary>
    public int Option { get; set; }
    /// <summary>A player clone made by mob_clone_spawn (Units/MobClones.cs): mob_is_clone.</summary>
    public bool IsClone { get; init; }
    /// <summary>s_mob_db::skill of a clone (built from the player); null reads mob_skill_db (MobSkillDb.Of).</summary>
    public IReadOnlyList<MobSkillEntry>? Skills { get; init; }

    public bool IsMvp => (Mode & MobMode.Mvp) != 0;
    public bool IsBoss => IsMvp || Class == MobClass.Boss;
}

public sealed class MobDb
{
    public const int MaxMobDrop = 10, MaxMvpDrop = 3; // mob.hpp MAX_MOB_DROP / MAX_MVP_DROP
    /// <summary>mob.cpp:62-68 MOB_CLONE_START (MAX_MOB_DB) and MOB_CLONE_END (MIN_MOB_DB2).</summary>
    public const int CloneStart = 3999, CloneEnd = 20020;

    // Ported from rathena src/map/mob.cpp:4597-4600 and 4794-4806 (commit 1c33058), GPL-3.0
    /// <summary>
    /// mob_clone_spawn's id search: the first free id from MOB_CLONE_START below MOB_CLONE_END gets the entry built by
    /// <paramref name="make"/>. 0 when every id is taken. Safe from any map actor.
    /// </summary>
    public int AddClone(Func<int, MobData> make)
    {
        for (var id = CloneStart; id < CloneEnd; id++)
        {
            if (_mobs.ContainsKey(id) || _clones.ContainsKey(id)) continue;
            var data = make(id);
            if (_clones.TryAdd(id, data)) return id;
        }
        return 0;
    }

    /// <summary>mob_clone_delete: the clone's entry goes when its monster is freed. False when id is not a clone.</summary>
    public bool RemoveClone(int id) => _clones.TryRemove(id, out _);

    /// <summary>Clone entries alive (tests and the MCP).</summary>
    public int CloneCount => _clones.Count;
    private readonly Dictionary<int, MobData> _mobs = new();
    /// <summary>The ids in the order the yml files gave them (first appearance), for <see cref="HashOrder"/>.</summary>
    private readonly List<int> _loadOrder = [];
    private IReadOnlyList<MobData>? _hashOrder;

    /// <summary>
    /// The monsters in the order rAthena's mob_db (a std::unordered_map, database.hpp:86) is walked by
    /// "for (auto const &amp;mobdb_pair : mob_db)", e.g. mobdb_searchname (mob.cpp:293-301): libstdc++'s order for the ids
    /// inserted in file order (推論: rAthena built with GCC, as the docker image is). Live batch 27: "@showmobs poring"
    /// found mob 1973 on rathena (no marks on prt_fild08), 1002 on ro_server.
    /// </summary>
    public IReadOnlyList<MobData> HashOrder => _hashOrder ??= [.. AtCommandSuggestions.UnorderedMapOrder(_loadOrder).Select(id => _mobs[id])];
    private readonly Dictionary<string, MobData> _byAegis = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>mob_db entries of player clones (MOB_CLONE_START..MOB_CLONE_END), added and removed while maps run.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, MobData> _clones = new();
    public MobData? Get(int id) => _mobs.TryGetValue(id, out var m) ? m : id is >= CloneStart and <= CloneEnd ? _clones.GetValueOrDefault(id) : null;
    public MobData? Get(string aegisName) => _byAegis.GetValueOrDefault(aegisName);
    public int Count => _mobs.Count;
    public IEnumerable<MobData> All => _mobs.Values;
    /// <summary>The BaseExp / JobExp / MvpExp of mob_db.yml before the rates, for ReloadRates.</summary>
    private readonly Dictionary<int, (long Base, long Job, long Mvp)> _rawExp = new();

    /// <summary>options: item_randomopt_group.yml, for the drops with random options (null: none).</summary>
    public static MobDb Load(RathenaPaths paths, ItemDb items, BattleConfig bc, RandomOptionDb? options = null)
    {
        var root = paths.Root;
        var modes = RathenaConstants.ReadEnum(Path.Combine(root, "src", "common", "mmo.hpp"), "enum e_mode {");
        var aiTypes = RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "mob.hpp"), "enum e_aegis_monstertype : uint16 {");
        var races = RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "map.hpp"), "enum e_race : int8{");
        var elements = RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "map.hpp"), "enum e_element : int8{");
        var races2 = new Dictionary<string, long>(RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "map.hpp"), "enum e_race2 : uint8{"), StringComparer.OrdinalIgnoreCase);
        var db = new MobDb();
        foreach (var n in Bodies(paths, "db/mob_db.yml", "MOB_DB"))
        {
            var id = Int(n, "Id");
            if (!db._mobs.TryGetValue(id, out var m)) { db._mobs[id] = m = new MobData { Id = id }; db._loadOrder.Add(id); }
            var s = m.Status;
            if (Str(n, "AegisName") is { } aegis) m.AegisName = aegis;
            if (Str(n, "Name") is { } name) m.Name = name;
            m.JapaneseName = Str(n, "JapaneseName") ?? (m.JapaneseName == "" ? m.Name : m.JapaneseName);
            if (Has(n, "Level")) m.Level = Int(n, "Level");
            if (Has(n, "Hp")) s.MaxHp = Int(n, "Hp");
            if (Has(n, "Sp")) s.MaxSp = Int(n, "Sp");
            if (Has(n, "BaseExp")) m.BaseExp = Rate(Long(n, "BaseExp"), bc.Get("base_exp_rate", 100));
            if (Has(n, "JobExp")) m.JobExp = Rate(Long(n, "JobExp"), bc.Get("job_exp_rate", 100));
            if (Has(n, "MvpExp")) m.MvpExp = Rate(Long(n, "MvpExp"), bc.Get("mvp_exp_rate", 100));
            var raw = db._rawExp.GetValueOrDefault(id);
            db._rawExp[id] = (Has(n, "BaseExp") ? Long(n, "BaseExp") : raw.Base, Has(n, "JobExp") ? Long(n, "JobExp") : raw.Job,
                Has(n, "MvpExp") ? Long(n, "MvpExp") : raw.Mvp);
            if (Has(n, "Attack")) s.Rhw.Atk = Int(n, "Attack");
            if (Has(n, "Attack2")) s.Rhw.Matk = Int(n, "Attack2"); // RENEWAL
            if (Has(n, "Defense")) s.Def = Int(n, "Defense");
            if (Has(n, "MagicDefense")) s.Mdef = Int(n, "MagicDefense");
            if (Has(n, "Resistance")) s.Res = Int(n, "Resistance");
            if (Has(n, "MagicResistance")) s.Mres = Int(n, "MagicResistance");
            if (Has(n, "Str")) s.Str = Math.Max(0, Int(n, "Str"));
            if (Has(n, "Agi")) s.Agi = Math.Max(0, Int(n, "Agi"));
            if (Has(n, "Vit")) s.Vit = Math.Max(0, Int(n, "Vit"));
            if (Has(n, "Int")) s.Int = Math.Max(0, Int(n, "Int"));
            if (Has(n, "Dex")) s.Dex = Math.Max(0, Int(n, "Dex"));
            if (Has(n, "Luk")) s.Luk = Math.Max(0, Int(n, "Luk"));
            if (Has(n, "AttackRange")) s.Rhw.Range = Int(n, "AttackRange");
            if (Has(n, "SkillRange")) m.ViewRange = Int(n, "SkillRange");
            if (Has(n, "ChaseRange")) m.ChaseRange = Int(n, "ChaseRange");
            if (Str(n, "Size") is { } size) s.Size = size switch { "Small" => 0, "Medium" => 1, "Large" => 2, _ => 0 };
            if (Str(n, "Race") is { } race) m.Race = (int)races.GetValueOrDefault("RC_" + race.ToUpperInvariant(), 0);
            // Ported from rathena src/map/mob.cpp:5287-5320 (commit 1c33058), GPL-3.0: RaceGroups, "RC2_" + name as a script constant
            if (Map(n, "RaceGroups") is { } raceNode)
                foreach (var (k, val) in raceNode.Children)
                {
                    if (!races2.TryGetValue("RC2_" + ((YamlScalarNode)k).Value, out var rc2)) continue; // Unknown monster race group, skipping
                    if (rc2 <= 0 || rc2 >= BonusDims.Rc2Max) continue; // Invalid monster race group, skipping
                    if (((YamlScalarNode)val).Value == "true") m.Race2.Add((int)rc2);
                    else m.Race2.Remove((int)rc2);
                }
            if (Str(n, "Element") is { } ele) m.Element = (int)elements.GetValueOrDefault("ELE_" + ele.ToUpperInvariant(), 0);
            if (Has(n, "ElementLevel")) m.ElementLevel = Int(n, "ElementLevel") is var lv and >= 1 and <= 4 ? lv : 1;
            // status_data race / def_ele / ele_lv (status_calc_mob copies them from the db, status.cpp)
            s.Race = m.Race;
            s.DefEle = m.Element;
            s.EleLv = m.ElementLevel;
            if (Has(n, "WalkSpeed")) s.Speed = Math.Clamp(Int(n, "WalkSpeed"), 20, 1000); // MIN/MAX_WALK_SPEED
            if (Has(n, "AttackDelay")) s.Adelay = Math.Clamp(Int(n, "AttackDelay"), 100, 8000);
            if (Has(n, "AttackMotion")) s.Amotion = Math.Clamp(Int(n, "AttackMotion"), 1, 8000);
            m.ClientAttackMotion = Has(n, "ClientAttackMotion") ? Int(n, "ClientAttackMotion") : m.ClientAttackMotion == 0 ? s.Amotion : m.ClientAttackMotion;
            if (Has(n, "DamageMotion")) s.Dmotion = Int(n, "DamageMotion") * bc.Get("monster_damage_delay_rate", 100) / 100;
            if (Has(n, "DamageTaken")) m.DamageTaken = Int(n, "DamageTaken");
            if (Str(n, "Ai") is { } ai) m.Mode = aiTypes.TryGetValue("MONSTER_TYPE_" + ai, out var v) ? (MobMode)v : MobMode.None;
            if (Str(n, "Class") is { } cls) m.Class = Enum.TryParse<MobClass>(cls, true, out var c) ? c : MobClass.Normal;
            if (Map(n, "Modes") is { } modeNode)
                foreach (var (k, val) in modeNode.Children)
                    if (modes.TryGetValue("MD_" + ((YamlScalarNode)k).Value!.ToUpperInvariant(), out var bit))
                        m.Mode = ((YamlScalarNode)val).Value == "true" ? m.Mode | (MobMode)bit : m.Mode & ~(MobMode)bit;
            ParseDrops(n, "MvpDrops", m.MvpDrops, MaxMvpDrop, items, options);
            ParseDrops(n, "Drops", m.Drops, MaxMobDrop, items, options);
            if (m.AegisName != "") db._byAegis[m.AegisName] = m;
        }
        foreach (var m in db._mobs.Values) Finish(m, bc);
        return db;
    }

    /// <summary>
    /// mob_reload's part setbattleflag needs (script.cpp:17023-17040): the exp of every monster again with the current
    /// base_exp_rate / job_exp_rate / mvp_exp_rate (mob_db_load). The drop rates are read when a monster dies.
    /// </summary>
    public void ReloadRates(BattleConfig bc)
    {
        foreach (var (id, raw) in _rawExp)
        {
            if (!_mobs.TryGetValue(id, out var m)) continue;
            m.BaseExp = Rate(raw.Base, bc.Get("base_exp_rate", 100));
            m.JobExp = Rate(raw.Job, bc.Get("job_exp_rate", 100));
            m.MvpExp = Rate(raw.Mvp, bc.Get("mvp_exp_rate", 100));
        }
    }

    private static long Long(YamlMappingNode n, string key) => long.Parse(Str(n, key)!);
    private static long Rate(long exp, int rate) => (long)Math.Clamp(exp * (double)rate / 100.0, 0, long.MaxValue);

    private static void ParseDrops(YamlMappingNode n, string key, List<MobDrop> drops, int max, ItemDb items, RandomOptionDb? options)
    {
        if (!n.Children.TryGetValue(new YamlScalarNode(key), out var seq) || seq is not YamlSequenceNode list) return;
        foreach (var e in list.Children.OfType<YamlMappingNode>())
        {
            if (items.Get(Str(e, "Item") ?? "") is not { } item) continue; // rathena warns and skips
            var group = Str(e, "RandomOptionGroup") is { } name ? options?.Group(name) : null; // an unknown group: none (4908-4916)
            var drop = new MobDrop(item.Id, Int(e, "Rate"), Bool(e, "StealProtected"), group);
            if (Has(e, "Index"))
            {
                var i = Int(e, "Index");
                if (i >= max) continue;
                if (i < drops.Count) drops[i] = drop; else if (i == drops.Count) drops.Add(drop);
            }
            else if (drops.Count < max) drops.Add(drop);
        }
    }

    private static void Finish(MobData m, BattleConfig bc)
    {
        m.Mode |= m.Class switch
        {
            MobClass.Boss => MobMode.Detector | MobMode.StatusImmune | MobMode.KnockbackImmune,
            MobClass.Guardian => MobMode.StatusImmune,
            MobClass.Battlefield => MobMode.StatusImmune | MobMode.SkillImmune,
            MobClass.Event => MobMode.FixedItemDrop,
            _ => 0,
        };
        var view = bc.Get("view_range_rate", 100);
        if (view != 100) m.ViewRange = Math.Max(1, m.ViewRange * view / 100);
        var chase = bc.Get("chase_range_rate", 100);
        if (chase != 100) m.ChaseRange = Math.Max(m.ViewRange, m.ChaseRange * chase / 100);
        var s = m.Status;
        s.Adelay = Math.Max(s.Adelay, s.Amotion);
        if (bc.Get("monster_active_enable", 1) == 0) m.Mode &= ~MobMode.Aggressive;
        CalcMisc(s, m.Level, bc);
        double hp = s.MaxHp;
        var rate = m.IsMvp ? bc.Get("mvp_hp_rate", 100) : bc.Get("monster_hp_rate", 100);
        if (rate != 100) hp = hp * rate / 100.0;
        s.MaxHp = (int)Math.Clamp(hp, 1, int.MaxValue);
        s.MaxSp = Math.Max(s.MaxSp, 1);
    }

    private const int BlMob = 0x2; // map.hpp BL_MOB

    /// <summary>status_calc_misc for BL_MOB (RENEWAL).</summary>
    public static void CalcMisc(StatusData s, int level, BattleConfig bc)
    {
        s.Batk = s.Hit = s.Flee = s.Def2 = s.Mdef2 = s.Cri = s.Flee2 = s.Patk = s.Smatk = s.Hplus = s.Crate = 0;
        s.Hit = Math.Clamp(level + s.Dex + 150, 1, short.MaxValue);
        s.Flee = Math.Clamp(level + s.Agi + 100, 1, short.MaxValue);
        s.Def2 = Math.Clamp((int)(((float)level + s.Vit) / 2), 0, short.MaxValue);
        s.Mdef2 = Math.Clamp((int)((float)(s.Int + level) / 4), 0, short.MaxValue);
        s.Rhw.Atk2 = s.Rhw.Atk * 120 / 100;   // status_base_atk_max: rathena keeps the max in atk2
        var atk = s.Rhw.Atk;
        s.Rhw.Atk = atk * 80 / 100;           // status_base_atk_min
        s.MatkMin = s.Int + level + s.Rhw.Matk * 70 / 100;
        s.MatkMax = s.Int + level + s.Rhw.Matk * 130 / 100;
        if ((bc.Get("enable_critical", 17) & BlMob) != 0)
        {
            s.Cri = Math.Clamp(level / 10 + 10 + s.Luk * 3, 1, short.MaxValue);
            var cr = bc.Get("mob_critical_rate", 100);
            if (cr != 100) s.Cri = Math.Clamp(s.Cri * cr / 100, 1, short.MaxValue);
        }
        if ((bc.Get("enable_perfect_flee", 1) & BlMob) != 0) s.Flee2 = Math.Clamp(s.Luk + 10, 0, short.MaxValue);
        if ((bc.Get("enable_baseatk_renewal", 0x29F) & BlMob) != 0) s.Batk = Math.Clamp(s.Str + level, 0, ushort.MaxValue);
    }
}
