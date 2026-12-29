// Player status, Renewal. Ported from rathena src/map/status.cpp (commit 1c33058), GPL-3.0:
//   status_calc_pc_sub 3754-4997 (equipment loop 3880-4040, job bonus 4220-4234,
//   stat totals 4262-4285, max HP/SP 4313-4335, rates 4370-4445, DEF 4575-4590),
//   status_calc_maxhp_pc 3511-3548, status_calc_maxsp_pc 3557-3594,
//   status_base_amotion_pc 2355-2398, status_base_atk 2424-2495,
//   status_base_matk_min/max 2559-2596, status_calc_misc 2600-2763,
//   status_calc_bl_main ASPD 6370-6400, weight status.cpp:3663;
//   pc_need_status_point pc.cpp:8800-8831; display macros pc.hpp:1239-1253.
// Item scripts (M2-2): equipment, card and ammo scripts run in equip_index order (3903-4143) through
//   IItemScriptRunner and fill StatusData.Bonus (BonusPort); param_bonus/param_equip 4092-4094 and
//   4287-4310, MaxHP/SP bonuses 3533-3546, rates 4405-4475 and 4574-4596, RENEWAL MATK 6283-6365,
//   RE ASPD rate 6405-6413, bAddMaxWeight 3677.
// Not ported yet (each listed so a test can name what is missing):
//   OnEquip scripts on login (SCO_FIRST);
// Random option scripts (status.cpp:4147-4185) run after the cards: RunOptionScripts, item_randomopt_db.yml.
//   itemdb_isNoEquip map restrictions; IG_THROWABLE ammo; the "calculating" re-entry abort;
//   status changes other than those of StatusChangeCalc (M6-1);
//   forged weapons; Super Novice bonuses;
//   riding. 4th-job trait stats are below; max AP is Status/ApPort.cs.
// Battle fields (added for WeaponAttack): size/race/def_ele/ele_lv 3829-3840,
//   weapon wlv/overrefine 3973-3987, forged weapon element and star 4004-4011
//   (+10 for a fame-ranked smith, Social/Fame.cs), ammo arrow_atk 4042-4045, size fix atkmods 4225-4236.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.Primitives;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Status;

public sealed class StatusCalcPort(JobDb jobs, ItemDb items, RefineDb refine, BattleConfig conf)
{
    // Ported from rathena src/map/status.cpp:7614-7621 (commit 1c33058), GPL-3.0
    /// <summary>
    /// status_calc_flee for a player: gvg_flee_penalty on a GvG map (mapdata_flag_gvg), else bg_flee_penalty on a
    /// battleground, both 20 by default (battle.cpp:8443, 8662). The map is Player.FleeMap, set by LoadEnd.
    /// </summary>
    private int MapFleePenalty(Player p, int flee)
    {
        if ((p.Map ?? p.PendingMap) is not { World: { } w } m) return flee;
        var name = p.FleeMap ?? m.Name;
        if (Battle.WoeBattle.FlagGvg(w, name)) return flee - flee * w.Data.Battle.Get("gvg_flee_penalty", 20) / 100;
        if (w.MapFlags.On(name, World.MapFlags.Battleground)) return flee - flee * w.Data.Battle.Get("bg_flee_penalty", 20) / 100;
        return flee;
    }

    /// <summary>
    /// clif_parse_LoadEndAck on a map change (clif.cpp:11049-11054): with a flee penalty set, leaving or entering a GvG
    /// map or a battleground refreshes FLEE (status_calc_bl SCB_FLEE) right after clif_reputation_list. Live batch 44.
    /// </summary>
    public static bool FleeRefreshOnMapChange(Player p, BattleConfig conf)
    {
        if (conf.Get("bg_flee_penalty", 20) == 100 && conf.Get("gvg_flee_penalty", 20) == 100) return false;
        if (p.Map is not { World: { } w } m) return false;
        static bool Penalized(World.GameWorld w, string? map) =>
            map is not null && (Battle.WoeBattle.FlagGvg(w, map) || w.MapFlags.On(map, World.MapFlags.Battleground));
        return Penalized(w, p.PrevMap) || Penalized(w, m.Name);
    }

    /// <summary>W_* for an item's SubType ("Dagger" -> 1). Filled by the loader from pc.hpp.</summary>
    public IReadOnlyDictionary<string, int> WeaponTypes { get; init; } = new Dictionary<string, int>();
    /// <summary>size_fix.yml; when null every atkmod stays 100.</summary>
    public SizeFixDb? SizeFix { get; init; }
    private const int SzSmall = 0, SzMedium = 1; // map.hpp e_race, e_size

    private int WeaponType(ItemData? d) =>
        d is { Type: ItemType.Weapon, SubType: { } s } && WeaponTypes.TryGetValue("W_" + s, out var w) ? w : WFist;

    // Ported from rathena src/map/pc.cpp:1513-1560 (pc_calcweapontype) and 1567-1604 (pc_setequipindex) (commit 1c33058), GPL-3.0
    /// <summary>sd->status.weapon: the right hand's weapon type, the left hand's when the right is bare, or the dual-wield type.</summary>
    public int WeaponType(Player p)
    {
        var right = p.EquippedAt(EquipPos.HandR);
        var left = p.EquippedAt(EquipPos.HandL);
        var w1 = WeaponType(right is null ? null : items.Get(right.NameId));
        var w2 = left is not null && left != right ? WeaponType(items.Get(left.NameId)) : WFist;
        return w2 == WFist ? w1 : w1 == WFist ? w2 : DualWield(w1, w2);
    }

    private static bool IsRangedWeapon(int w) => w is WBow or WMusical or WWhip || (w >= WRevolver && w <= WGrenade);

    /// <summary>Runs item_db scripts during the calculation (set by the Host); null runs none.</summary>
    public IItemScriptRunner? Scripts { get; set; }
    /// <summary>enchantgrade.yml: the refine bonus of graded weapons (status.cpp:3932-3937, 3960-3962, 3979-3981). Set by GameData.Load.</summary>
    public EnchantGradeDb? EnchantGrades { get; set; }

    /// <summary>status.yml: the scripts of the running statuses (foods, potions, event buffs); null runs none.</summary>
    public StatusDb? Statuses { get; set; }

    /// <summary>item_randomopt_db.yml: the scripts of the random options on worn items; null runs none.</summary>
    public RandomOptionDb? RandomOptions { get; set; }

    /// <summary>The calculation running on this thread (the script bonuses go there).</summary>
    [ThreadStatic] private static CalcFrame? _frame;

    private sealed record CalcFrame(Player Player, StatusData Status, CalcFrame? Outer);

    /// <summary>
    /// pc_bonus..pc_bonus5 for <paramref name="p"/> while its status is being calculated on this thread.
    /// Returns null when no calculation of that player is running, else whether the bonus type is known.
    /// </summary>
    /// <summary>The player whose status this thread is calculating (innermost first), online or not.</summary>
    public static Player? Calculating(int charId)
    {
        for (var f = _frame; f is not null; f = f.Outer)
            if (f.Player.Character.CharId == charId) return f.Player;
        return null;
    }

    /// <summary>sd->bonus: the one being filled when p's status is calculated on this thread, else the last result.</summary>
    public static BonusState BonusOf(Player p)
    {
        for (var f = _frame; f is not null; f = f.Outer)
            if (f.Player == p) return f.Status.Bonus;
        return p.Status.Bonus;
    }

    public static bool? ApplyModifier(Player p, int type, IReadOnlyList<int> values, string? skill)
    {
        for (var f = _frame; f is not null; f = f.Outer)
            if (f.Player == p)
                return BonusPort.Apply(f.Status, f.Status.Bonus, f.Status.Weapon, type, values, skill);
        return null;
    }

    // Ported from rathena src/map/status.cpp:4147-4185 (commit 1c33058), GPL-3.0
    // Left out: itemdb_isNoEquip map restrictions and the "calculating" re-entry abort (as for the other scripts).
    /// <summary>Parse random options: each option of each worn item (not ammo) runs its item_randomopt_db script.</summary>
    private void RunOptionScripts(Player p, StatusData s, InventoryItem?[] eqIndex)
    {
        if (Scripts is null || RandomOptions is null) return;
        for (var i = 0; i < EquipSlots.Max; i++)
        {
            var it = eqIndex[i];
            if (it is null || i == EquipSlots.Ammo || EquipSlots.IsSame(i, eqIndex, it)) continue;
            if (items.Get(it.NameId) is not { } d) continue;
            for (var j = 0; j < it.Options.Length && j < RandomOptionGroup.MaxOptions; j++)
            {
                var optId = it.Options[j].Id;
                if (optId == 0) continue;
                if (RandomOptions.Option(optId) is not { Script: { } script } || string.IsNullOrWhiteSpace(script)) continue;
                var lr = i == EquipSlots.HandL && it.Equip == (uint)EquipPos.HandL ? LrFlag.Weapon : LrFlag.None; // left-hand status
                var b = s.Bonus;
                b.LrFlag = lr;
                _frame = new CalcFrame(p, s, _frame);
                try { Scripts.Run(new ItemScriptCall(p, d, ItemScriptKind.Bonus, it, 0, script, j)); }
                finally
                {
                    _frame = _frame.Outer;
                    b.LrFlag = LrFlag.None;
                }
            }
        }
    }

    // Ported from rathena src/map/status.cpp:4187-4201 (commit 1c33058), GPL-3.0
    /// <summary>
    /// The item script of SC_ITEMSCRIPT (val1 = the item), then the Script of every running status in status.yml: STR to LUK
    /// foods, HIT / FLEE foods, ATK and MATK potions, the speed potions, the element armours, the life potions ... 168 in all.
    /// </summary>
    private void RunStatusScripts(Player p, StatusData s)
    {
        if (Scripts is null || p.Sc.Empty) return;
        if (p.Sc.Get(ScItemScript) is { } sce && items.Get(sce.Val1) is { } item) RunScript(p, s, item, null, LrFlag.None);
        if (Statuses is null) return;
        foreach (var e in p.Sc.All.ToList())
            if (Statuses.Get(e.Type)?.Script is { } script) RunScript(p, s, script, null, LrFlag.None);
    }

    internal const int ScItemScript = 289; // SC_ITEMSCRIPT (status.hpp)

    private void RunScript(Player p, StatusData s, ItemData d, InventoryItem? equip, LrFlag lr, int cardId = 0, uint comboPos = 0)
    {
        if (Scripts is null || string.IsNullOrWhiteSpace(d.Script)) return;
        var b = s.Bonus;
        b.LrFlag = lr;
        b.CurrentItem = d.Id;
        b.CurrentCardId = cardId;
        b.CurrentEquipPos = comboPos != 0 ? comboPos : equip?.Equip ?? 0; // buildin_autobonus: current_equip_combo_pos first
        _frame = new CalcFrame(p, s, _frame);
        try { Scripts.Run(new ItemScriptCall(p, d, ItemScriptKind.Bonus, equip, cardId)); }
        finally
        {
            _frame = _frame.Outer;
            b.LrFlag = LrFlag.None;
            b.CurrentItem = 0;
            b.CurrentCardId = 0;
            b.CurrentEquipPos = 0;
        }
    }

    public StatusData Calc(Player p)
    {
        var c = p.Character;
        p.SkillState.ItemSkills.Clear(); // pc_calc_skilltree at the start of status_calc_pc drops the equipment's skills (status.cpp:3769)
        var s = new StatusData();
        var b = s.Bonus;
        var job = jobs.Get(c.Class);

        // pc_calcweapontype: weapontype1/2 and the combined status.weapon. An item still being put on (p.Equipping) does
        // not count yet: rAthena sets weapontype1/2 after pc_equipitem's slot loop (pc.cpp:12172-12195)
        var right = p.EquippedAt(EquipPos.HandR);
        var left = p.EquippedAt(EquipPos.HandL);
        var rightData = right is null ? null : items.Get(right.NameId);
        var leftData = left is null ? null : items.Get(left.NameId);
        var rightType = right is null || right == p.Equipping ? null : rightData;
        var leftType = left is null || left == p.Equipping ? null : leftData;
        s.WeaponType1 = WeaponType(rightType);
        s.WeaponType2 = leftType is not null && left != right ? WeaponType(leftType) : WFist;
        s.HasShield = leftType is { Type: ItemType.Armor };
        s.Weapon = s.WeaponType2 == WFist ? s.WeaponType1 : s.WeaponType1 == WFist ? s.WeaponType2 : DualWield(s.WeaponType1, s.WeaponType2);
        s.Rhw.Equipped = rightData is not null;
        s.Lhw.Equipped = leftData is not null;

        // ---- size, race, element (status.cpp:3829-3840) ----
        var mapId = job?.MapId ?? 0;
        var summoner = (mapId & JobDb.FirstMask) == JobDb.MapIdSummoner;
        s.Size = (mapId & JoblBaby) != 0 ? SzSmall : summoner ? conf.Get("summoner_size", SzSmall) : SzMedium;
        var riding = (c.Option & UnitOption.OptionRiding) != 0; // pc_isriding
        var ridingDragon = (c.Option & UnitOption.OptionDragon) != 0; // pc_isridingdragon
        if (riding && conf.Get("character_size", 0) is var charSize and not 0) // status.cpp:3830-3837 [Lupus]
            if ((mapId & JoblBaby) != 0 ? (charSize & 2) != 0 : (charSize & 1) != 0) s.Size++;
        s.Race = summoner ? conf.Get("summoner_race", RcPlayerDoram) : RcPlayerHuman;
        s.DefEle = 0; // ELE_NEUTRAL until a bDefEle script
        s.EleLv = 1;

        // ---- equipment loop (status.cpp:3903-4030), in equip_index order ----
        // Ported from rathena src/map/status.cpp:3903-4030 (commit 1c33058), GPL-3.0
        var refinedef = 0;
        var eqIndex = EquipSlots.Index(p);
        // Autobonus (status.cpp:3894-3896): the bonus scripts of the running autobonuses come first (Status/AutoBonus.cs)
        AutoBonus.Restore(p, eqIndex, (item, equip) => RunScript(p, s, item, equip, LrFlag.None));
        AutoBonus.RestorePet(PetPort.PetOf(p), item => RunScript(p, s, item, null, LrFlag.None)); // status.cpp:3898-3902
        for (var i = 0; i < EquipSlots.Max; i++)
        {
            var it = eqIndex[i];
            if (it is null || i == EquipSlots.Ammo || EquipSlots.IsSame(i, eqIndex, it)) continue;
            if (items.Get(it.NameId) is not { } d) continue;
            s.Def += d.Defense;
            var info = refine.Current(d, it.Refine);
            var grade = it.EnchantGrade > 0 ? EnchantGrades?.Current(d, it.EnchantGrade) : null; // findCurrentLevelInfo, status.cpp:3932-3937
            if (d.Type == ItemType.Weapon)
            {
                var leftHand = i == EquipSlots.HandL && it.Equip == (uint)EquipPos.HandL;
                var wa = leftHand ? s.Lhw : s.Rhw;
                var wlv = Math.Min(d.WeaponLevel, 5);
                wa.Atk += d.Attack;
                if (info is not null)
                {
                    wa.Atk2 += info.Bonus / 100;
                    if (grade is not null) wa.Atk2 += info.Bonus / 100 * grade.Bonus / 100; // Ported from rathena src/map/status.cpp:3960-3962 (commit 1c33058), GPL-3.0
                    if (wlv == 5) { s.Patk += it.Refine * 2; s.Smatk += it.Refine * 2; }
                }
                if (b.WeaponAtkRate != 0) wa.Atk += wa.Atk * b.WeaponAtkRate / 100;
                wa.Matk += d.MagicAttack;
                wa.WeaponLevel = wlv;
                if (info is not null && s.WeaponType1 != WBow)
                {
                    wa.Matk += info.Bonus / 100;
                    if (grade is not null) wa.Matk += info.Bonus / 100 * grade.Bonus / 100; // status.cpp:3979-3981
                }
                if (info is not null) wa.Overrefine = info.RandomBonus / 100;
                wa.Range += d.Range;
                RunScript(p, s, d, it, leftHand ? LrFlag.Weapon : LrFlag.None);
                if (b.WeaponMatkRate != 0) wa.Matk += wa.Matk * b.WeaponMatkRate / 100;
                if (it.Cards.Length > 1 && it.Cards[0] == Card0Forge)
                {
                    // forged weapon (status.cpp:4004-4011)
                    wa.Star += it.Cards[1] >> 8;
                    if (wa.Star >= 15) wa.Star = 40; // 3 Star Crumbs now give +40 dmg
                    if (Social.Fame.CrafterRank(p, it.Cards, Social.FameRank.Blacksmith) > 0) wa.Star += 10; // a top 10 Blacksmith's weapon
                    if (wa.Ele == 0) wa.Ele = it.Cards[1] & 0x0f;
                }
            }
            else if (d.Type == ItemType.Armor)
            {
                if (info is not null)
                {
                    refinedef += info.Bonus;
                    if (d.ArmorLevel == 2) { s.Res += it.Refine * 2; s.Mres += it.Refine * 2; }
                }
                RunScript(p, s, d, it, i == EquipSlots.HandL ? LrFlag.Shield : LrFlag.None);
            }
            else if (d.Type == ItemType.ShadowGear)
            {
                RunScript(p, s, d, it, LrFlag.None);
            }
        }

        // ammo (status.cpp:4032-4042): arrow_atk and the ammo script with LR_FLAG_ARROW
        if (eqIndex[EquipSlots.Ammo] is { } ammo && items.Get(ammo.NameId) is { } ammoData)
        {
            s.ArrowAtk += ammoData.Attack;
            s.AmmoIsCannonball = string.Equals(ammoData.SubType, "Cannonball", StringComparison.OrdinalIgnoreCase);
            RunScript(p, s, ammoData, ammo, LrFlag.Arrow); // IG_THROWABLE check not ported (no item groups yet)
        }

        // Process and check item combos (status.cpp:4055-4083): current_equip_item_index -1, current_equip_combo_pos = the
        // positions of the combo's items (Status/ItemCombos.cs; itemdb_isNoEquip not ported, as for the items)
        foreach (var combo in ItemCombos.Load(items, eqIndex))
            if (combo.Combo.ScriptItem is { } comboScript) RunScript(p, s, comboScript, null, LrFlag.None, comboPos: combo.Pos);

        // Store equipment script bonuses (status.cpp:4092-4094)
        Array.Copy(b.ParamBonus, b.ParamEquip, b.ParamBonus.Length);
        Array.Clear(b.ParamBonus);
        s.Def += (refinedef + 50) / 100;

        // ---- cards (status.cpp:4099-4143) ----
        // Ported from rathena src/map/status.cpp:4099-4143 (commit 1c33058), GPL-3.0
        for (var i = 0; i < EquipSlots.Max; i++)
        {
            var it = eqIndex[i];
            if (it is null || i == EquipSlots.Ammo || EquipSlots.IsSame(i, eqIndex, it)) continue;
            if (items.Get(it.NameId) is null) continue;
            if (it.Cards.Length > 0 && it.Cards[0] is Card0Forge or Card0Create or Card0Pet) continue; // itemdb_isspecial
            foreach (var cardId in it.Cards)
            {
                if (cardId == 0 || items.Get(cardId) is not { } card) continue;
                var leftHand = i == EquipSlots.HandL && it.Equip == (uint)EquipPos.HandL;
                RunScript(p, s, card, it, leftHand ? LrFlag.Weapon : LrFlag.None, cardId);
            }
        }

        RunOptionScripts(p, s, eqIndex); // random options (status.cpp:4147-4185)
        RunStatusScripts(p, s); // foods, potions and the other scripted statuses (status.cpp:4187-4201)

        // pc_bonus_script (status.cpp:4203): the bonus_script entries of the player (Status/BonusScripts.cs)
        foreach (var bonus in BonusScripts.Items(p)) RunScript(p, s, bonus, null, LrFlag.None);

        // Pet Bonus (status.cpp:4203-4209): the pet_db Script of the pet that is out (Units/PetPort.cs)
        if (PetPort.BonusScript(p) is { } petBonus) RunScript(p, s, petBonus, null, LrFlag.None);

        // size fix modifiers from weapon type (status.cpp:4225-4236)
        if (SizeFix?.Find(s.WeaponType1) is { } rfix) s.Rhw.AtkMods = [rfix.Small, rfix.Medium, rfix.Large];
        if (SizeFix?.Find(s.WeaponType2) is { } lfix) s.Lhw.AtkMods = [lfix.Small, lfix.Medium, lfix.Large];
        // status.cpp:4238-4243: riding with a spear, the damage on medium size becomes that on large
        if ((riding || ridingDragon) && s.Weapon is 4 or 5) s.Rhw.AtkMods[1] = s.Rhw.AtkMods[2];
        if (s.Rhw.Range < 1) s.Rhw.Range = 1;
        if (s.Lhw.Range < 1) s.Lhw.Range = 1;
        if (s.Rhw.Range < s.Lhw.Range) s.Rhw.Range = s.Lhw.Range;
        b.DoubleRate += b.DoubleAddRate; // status.cpp:4221-4223
        b.PerfectHit += b.PerfectHitAdd;
        b.SplashRange += b.SplashAddRange;

        // ---- job bonus and stat totals (4220-4285): + param_bonus + param_equip ----
        var jl = c.JobLevel;
        int Stat(int baseValue, Param param, int index) =>
            Cap(baseValue + (job?.Bonus(jl, param) ?? 0) + b.ParamBonus[index] + b.ParamEquip[index]);
        s.Str = Stat(c.Str, Param.Str, 0);
        s.Agi = Stat(c.Agi, Param.Agi, 1);
        s.Vit = Stat(c.Vit, Param.Vit, 2);
        s.Int = Stat(c.Int, Param.Int, 3);
        s.Dex = Stat(c.Dex, Param.Dex, 4);
        s.Luk = Stat(c.Luk, Param.Luk, 5);
        // trait stats (status.cpp:4303-4314)
        s.Pow = Stat(c.Pow, Param.Pow, 6);
        s.Sta = Stat(c.Sta, Param.Sta, 7);
        s.Wis = Stat(c.Wis, Param.Wis, 8);
        s.Spl = Stat(c.Spl, Param.Spl, 9);
        s.Con = Stat(c.Con, Param.Con, 10);
        s.Crt = Stat(c.Crt, Param.Crt, 11);
        // Skill passives on the base stats (status.cpp:4281-4284)
        if (Skills.SkillTree.Check(p, Skills.SkillIds.AC_OWL) is var owl and > 0) s.Dex += owl;
        if (Skills.SkillTree.Check(p, Skills.SkillIds.BS_HILTBINDING) > 0) s.Str++; // status.cpp:4279-4280
        if (Skills.SkillTree.Check(p, Skills.SkillIds.SA_DRAGONOLOGY) is var dragonology and > 0) s.Int += (dragonology + 1) / 2; // 4281-4282
        if (Skills.SkillTree.Check(p, Skills.RangerSkills.RA_RESEARCHTRAP) is var research and > 0) s.Int += research; // 4285-4286
        Skills.ExpandedJobHooks.BaseStats(p, s); // NW_GRENADE_MASTERY (status.cpp:4329-4330)
        Skills.SoulAsceticSkills.BaseStats(p, s); // SOA_SOUL_MASTERY SPL (status.cpp:4333-4334)
        Skills.SummonerSkills.BaseStats(p, s); // SU_POWEROFLAND INT (status.cpp:4287-4288)
        if (DieCounter.SuperNoviceBonus(jobs, p) is var snBonus and > 0) // status.cpp:4268-4276 (Status/DieCounter.cs)
        { s.Str += snBonus; s.Agi += snBonus; s.Vit += snBonus; s.Int += snBonus; s.Dex += snBonus; s.Luk += snBonus; }
        // Status changes on the stats (status_calc_bl_main -> status_calc_str..luk), see StatusChangeCalc
        StatusChangeCalc.Stats(p.Sc, s);

        // RENEWAL: watk = rhw.atk + rhw.atk2 (status_weapon_atk), eatk = bonus.eatk (4346-4349)
        s.Watk = s.Rhw.Atk + s.Rhw.Atk2;
        s.Watk2 = s.Lhw.Atk + s.Lhw.Atk2;
        // status_calc_watk (status.cpp:5994-6000): only the left hand when there is no right-hand ATK
        if (s.Watk == 0) s.Watk2 = StatusChangeCalc.Watk(p.Sc, s.Watk2);
        else s.Watk = StatusChangeCalc.Watk(p.Sc, s.Watk);
        // status_calc_attack_element (status.cpp:6160-6164)
        s.Rhw.Ele = StatusChangeCalc.AttackElement(p.Sc, s.Rhw.Ele);
        s.Lhw.Ele = StatusChangeCalc.AttackElement(p.Sc, s.Lhw.Ele);
        s.Eatk = b.Eatk;

        // ---- max HP/SP (4352-4370) ----
        var tkRanker = Social.Fame.IsTaekwonRanker(p, jobs, conf); // pc_is_taekwon_ranker (status.cpp:3529, 3580)
        // status.cpp:3527, 3578: transcendent classes and the primary 4th jobs (pc_is_primary_fourth) get +25%
        var upper = job is not null && ((job.MapId & JobDb.JoblUpper) != 0 || jobs.IsPrimaryFourth(job.MapId));
        s.MaxHp = MaxHp(c, job, s.Vit, b, upper, tkRanker, Skills.SkillTree.Check(p, Skills.SkillIds.CR_TRUST) * 200
            + StatusChangeCalc.MaxHpFix(p.Sc) + Skills.ThirdJobHooks2.MaxHpFix(p.Sc) // status.cpp:3150-3151; Earth Insignia, SC_SOLID_SKIN_OPTION (3170-3175)
            + Skills.SummonerSkills.MaxHpFix(p) // SU_SPRITEMABLE, SU_POWEROFSEA (status.cpp:3152-3158)
            + NoviceMaxFix(p, 350, 250) // NV_BREAKTHROUGH, NV_TRANSCENDENCE (status.cpp:3159-3162)
            + (ClanStatus(p.Sc) ? 30 : 0), // SC_*CLAN (status.cpp:3178-3185)
            StatusChangeCalc.MaxHpRate(p.Sc));
        if (conf.Get("hp_rate", 100) != 100) s.MaxHp = (int)(conf.Get("hp_rate", 100) * (s.MaxHp / 100.0));
        var hpCap = c.BaseLevel < 100 ? conf.Get("max_hp_lv99", 330000) : c.BaseLevel < 151 ? conf.Get("max_hp_lv150", 660000) : conf.Get("max_hp", 1100000);
        s.MaxHp = Math.Clamp(s.MaxHp, 1, hpCap);
        s.MaxSp = MaxSp(c, job, s.Int, b, upper, tkRanker, Skills.SoulLinkerSkills.MaxSpFix(p) + Skills.SummonerSkills.MaxSpFix(p)
            + (Skills.SkillTree.Check(p, Skills.RangerSkills.RA_RESEARCHTRAP) is var rt and > 0 ? 200 + 20 * rt : 0)
            + NoviceMaxFix(p, 30, 50) // NV_BREAKTHROUGH, NV_TRANSCENDENCE (status.cpp:3323-3326)
            + (ClanStatus(p.Sc) ? 10 : 0) // SC_*CLAN (status.cpp:3336-3343)
            + 30 * Skills.SkillTree.Check(p, Skills.MinstrelSkills.WM_LESSON) // SL_KAINA, RA_RESEARCHTRAP, WM_LESSON, SU_SPRITEMABLE, SU_POWEROFSEA (status.cpp:3310-3322)
            + (p.Sc.Get(StatusChangeCalc.ScIncMsp)?.Val1 ?? 0) // SC_INCMSP (status.cpp:3332-3333)
            + Skills.ThirdJobHooks2.MaxSpFix(p.Sc), // Earth Insignia lv 3 (status.cpp:3334-3335)
            Skills.BardSkills.MaxSpRate(p.Sc) + Skills.BardSkills.LessonSpRate(p) // SC_SERVICE4U, SC_NIBELUNGEN, the lessons (3355-3362, 3373)
            + Skills.ThirdJobExtras.MaxSpRate(p.Sc) // SC_RAISINGDRAGON, SC_LUXANIMA (3371-3378)
            + Skills.ThirdJobHooks2.MaxSpRate(p.Sc) // SC_MELODYOFSINK (3381-3382)
            + Skills.HighPriestSkills.MaxSpRate(p) + Skills.PaladinSkills.MaxSpRate(p.Sc)); // HP_MEDITATIO, HW_SOULDRAIN, SC_INCMSPRATE
        if (conf.Get("sp_rate", 100) != 100) s.MaxSp = (int)(conf.Get("sp_rate", 100) * (s.MaxSp / 100.0));
        s.MaxSp = Math.Clamp(s.MaxSp, 1, conf.Get("max_sp", 1000000));
        s.MaxAp = ApPort.MaxAp(c, job, b, conf); // ----- AP MAX CALCULATION ----- (status.cpp:4373-4379)

        // ---- status_calc_misc (2600-2763), BL_PC branch ----
        int lv = c.BaseLevel;
        s.Hit = Math.Clamp(s.Hit + lv + s.Dex + s.Luk / 3 + 175, 1, short.MaxValue);
        s.Flee = Math.Clamp(s.Flee + lv + s.Agi + s.Luk / 5 + 100, 1, short.MaxValue);
        s.Def2 = Math.Clamp(s.Def2 + (int)((lv + (float)s.Vit) / 2 + (float)s.Agi / 5), 0, short.MaxValue);
        s.Mdef2 = Math.Clamp(s.Mdef2 + (int)(s.Int + (float)lv / 4 + (float)(s.Dex + s.Vit) / 5), 0, short.MaxValue);
        s.BaseMatkMin = BaseMatk(s, lv);
        s.Cri = Math.Clamp(s.Cri + lv / 10 + 10 + s.Luk * 3, 1, short.MaxValue);
        s.Flee2 = Math.Clamp(s.Flee2 + s.Luk + 10, 0, short.MaxValue);
        s.Batk += BaseAtk(s, lv);
        s.Batk = StatusChangeCalc.Batk(p.Sc, s.Batk); // status_calc_batk (Volcano)
        // P.ATK, S.MATK, RES, MRES, H.PLUS, C.RATE from the trait stats (status.cpp:2664-2688)
        s.Patk = Math.Clamp(s.Patk + s.Pow / 3 + s.Con / 5, 0, short.MaxValue);
        s.Smatk = Math.Clamp(s.Smatk + s.Spl / 3 + s.Con / 5, 0, short.MaxValue);
        s.Res = Math.Clamp(s.Res + s.Sta + s.Sta / 3 * 5, 0, short.MaxValue);
        s.Mres = Math.Clamp(s.Mres + s.Wis + s.Wis / 3 * 5, 0, short.MaxValue);
        s.Hplus = Math.Clamp(s.Hplus + s.Crt, 0, short.MaxValue);
        s.Crate = Math.Clamp(s.Crate + s.Crt / 3, 0, short.MaxValue);

        // ---- equipment rate modifiers (status.cpp:4405-4475) ----
        // Ported from rathena src/map/status.cpp:4405-4475 (commit 1c33058), GPL-3.0
        static int Rate(ref int rate) => rate = Math.Max(rate, 0);
        if (Rate(ref b.HitRate) != 100) s.Hit = s.Hit * b.HitRate / 100;
        if (Rate(ref b.FleeRate) != 100) s.Flee = s.Flee * b.FleeRate / 100;
        if (Rate(ref b.Def2Rate) != 100) s.Def2 = s.Def2 * b.Def2Rate / 100;
        if (Rate(ref b.Mdef2Rate) != 100) s.Mdef2 = s.Mdef2 * b.Mdef2Rate / 100;
        if (Rate(ref b.CriticalRate) != 100) s.Cri = Math.Clamp(s.Cri * b.CriticalRate / 100, short.MinValue, short.MaxValue);
        if (Rate(ref b.Flee2Rate) != 100) s.Flee2 = s.Flee2 * b.Flee2Rate / 100;
        if (Rate(ref b.PatkRate) != 100) s.Patk = s.Patk * b.PatkRate / 100;
        if (Rate(ref b.SmatkRate) != 100) s.Smatk = s.Smatk * b.SmatkRate / 100;
        if (Rate(ref b.ResRate) != 100) s.Res = s.Res * b.ResRate / 100;
        if (Rate(ref b.MresRate) != 100) s.Mres = s.Mres * b.MresRate / 100;
        if (Rate(ref b.HplusRate) != 100) s.Hplus = s.Hplus * b.HplusRate / 100;
        if (Rate(ref b.CrateRate) != 100) s.Crate = s.Crate * b.CrateRate / 100;
        TraitPassives(p, s); // status.cpp:4543-4570
        // bNoWalkDelay: the endless Endure's MDEF +1 where SC_ENDURE is allowed (status.cpp:4316-4326); ending a running
        // SC_ENDURE and the icon are not ported
        if (b.NoWalkDelay && StatusDisabled.EndureAllowed(p)) s.Mdef++;
        // DEF / MDEF % (status.cpp:4574-4596), capped to DEFTYPE (short in RENEWAL)
        if (Rate(ref b.DefRate) != 100) s.Def = Math.Clamp(s.Def * b.DefRate / 100, short.MinValue, short.MaxValue);
        if (Rate(ref b.MdefRate) != 100) s.Mdef = Math.Clamp(s.Mdef * b.MdefRate / 100, short.MinValue, short.MaxValue);
        b.MatkRate += Skills.BardSkills.MatkRate(p.Sc); // RINGNBL_MATKRATE (status.cpp:4945-4946)
        b.MatkRate += Skills.ProfessorSkills.MatkRate(p.Sc); // SC_MINDBREAKER (status.cpp:4941-4942)
        b.MatkRate += Skills.ClownSkills.MatkRate(p.Sc); // SC_INCMATKRATE (status.cpp:4939-4940)
        Skills.SummonerSkills.PcBonus(p, b); // SU_POWEROFLAND, SC_SHRIMP, SC_CATNIPPOWDER (status.cpp:4933-4938, 4943-4944)
        Rate(ref b.MatkRate);
        WeaponPassives(p, s, b);
        // Skill passives (status.cpp:4485-4518): AC_VULTURE bow range (Renewal: no HIT), TF_MISS flee
        if (Skills.SkillTree.Check(p, Skills.SkillIds.AC_VULTURE) is var vulture and > 0 && s.Weapon == WBow) s.Rhw.Range += vulture;
        // Anti-element (status.cpp:4678-4681)
        if (Skills.SkillTree.Check(p, Skills.SkillIds.BS_SKINTEMPER) is var temper and > 0)
        {
            b.SubEle[0] += temper; // ELE_NEUTRAL
            b.SubEle[3] += temper * 5; // ELE_FIRE
        }
        if (Skills.SkillTree.Check(p, Skills.SkillIds.CR_TRUST) is var trust and > 0) b.SubEle[6] += trust * 5; // ELE_HOLY (4676-4677)
        Skills.ThirdJobExtras.PcPassives(p, b); // DK_TWOHANDDEF (status.cpp:4706-4716)
        if (Skills.BardSkills.SiegfriedSubEle(p.Sc) is var sieg and > 0) // SC_SIEGFRIED (status.cpp:4803-4808, RENEWAL)
        {
            b.SubEle[1] += sieg; b.SubEle[2] += sieg; b.SubEle[3] += sieg; b.SubEle[4] += sieg; // water, earth, fire, wind
        }
        if (Skills.SkillTree.Check(p, Skills.SkillIds.SA_DRAGONOLOGY) is var dragon and > 0) // RC_DRAGON (4682-4692)
        {
            b.RightWeapon.AddRace[9] += dragon * 4; // left_cardfix_to_right: yes (player.conf), so only the right hand
            b.MagicAddRace[9] += dragon * 2;
            b.SubRace[9] += dragon * 4;
        }
        // SC_PROVIDENCE (status.cpp:4837-4840)
        if (p.Sc.Get(Sc.Providence) is { } prov)
        {
            b.SubEle[6] += prov.Val2; // ELE_HOLY
            b.SubRace[6] += prov.Val2; // RC_DEMON
        }
        Skills.ThirdJobExtras.PcBonus(p.Sc, b); // SC_PYREXIA, SC_LUXANIMA (status.cpp:4871-4878)
        Skills.HighPriestSkills.PcBonus(p, b); // SC_BASILICA (status.cpp:4817-4827), HP_MANARECHARGE (4659-4660)
        Skills.ExpandedJobHooks.PcBonus(p.Sc, b); // SC_HIDDEN_CARD (status.cpp:4886-4887)
        Skills.SoulAsceticSkills.PcBonus(p.Sc, b); // SC_TALISMAN_OF_FIVE_ELEMENTS, SC_HEAVEN_AND_EARTH (status.cpp:4947-4963)
        if (Skills.SkillTree.Check(p, Skills.SkillIds.TF_MISS) is var miss and > 0)
            s.Flee += miss * ((mapId & 0x300) != 0 && (mapId & JobDb.FirstMask) == 0x06 ? 4 : 3);
        if (Skills.SkillTree.Check(p, Skills.SkillIds.MO_DODGE) is var dodge and > 0) s.Flee += dodge * 3 / 2; // status.cpp:4519-4520
        Skills.ImperialGuardSkills.CalcPlayer(p, s); // IG_SPEAR_SWORD_M HIT (status.cpp:4506-4507)
        Skills.SkyEmperorSkills.CalcPlayer(p, s); // SKE_WAR_BOOK_MASTERY HIT (status.cpp:4508-4509)
        Skills.ShadowCrossSkills.CalcPlayer(p, s); // SHC_SHADOW_SENSE FLEE and CRIT (status.cpp:4523-4524, 4534-4541)
        Skills.SummonerSkills.CalcPlayer(p, s); // SU_POWEROFLIFE CRIT / HIT / FLEE, SU_SOULATTACK range (status.cpp:4440-4522)
        // Status changes on hit, DEF, soft DEF, MDEF and element (status_calc_bl_main)
        Skills.ThirdJobHooks2.CalcPlayer(p, s, weight: false); // NC_MAINFRAME DEF on a Mado Gear (status.cpp:4583-4584)
        s.Flee = MapFleePenalty(p, s.Flee); // status_calc_flee, BL_PC part (status.cpp:7614-7621)
        StatusChangeCalc.Derived(p.Sc, s, isPc: true, s.Vit);
        s.Cri = StatusChangeCalc.Critical(p.Sc, s.Cri); // status_calc_critical (status.cpp:6138)
        // After status_calc_critical so the bonus is applied despite if you have or not a sc (status.cpp:6145-6149);
        // live batch 23: rathena showed CRI 9 with a katar where this showed 4
        if (s.Weapon == WKatar) s.Cri = Math.Min(s.Cri * 2, short.MaxValue);
        if (b.HpRecovRate < 0) b.HpRecovRate = 0; // status.cpp:4670-4673
        if (b.SpRecovRate < 0) b.SpRecovRate = 0;

        // ---- MATK (status_calc_bl_main 6283-6365, RENEWAL); soul balls and status changes not ported ----
        // Ported from rathena src/map/status.cpp:6283-6365 (commit 1c33058), GPL-3.0
        {
            var matkMin = s.BaseMatkMin;
            var matkMax = s.BaseMatkMin; // status_base_matk_max is the same formula for players
            int wMatk = 0, variance = 0;
            if (s.Rhw.Matk > 0) { wMatk = s.Rhw.Matk; variance = s.Rhw.Matk * s.Rhw.WeaponLevel / 10; }
            if (s.Lhw.Matk > 0) { wMatk += s.Lhw.Matk; variance += s.Lhw.Matk * s.Lhw.WeaponLevel / 10; }
            matkMin += wMatk - variance;
            matkMax += wMatk + variance;
            if (p.Sc.Has(Skills.WarlockSc.RecognizedSpell)) matkMin = Math.Max(matkMin, matkMax); // status.cpp:6321-6323
            if (s.Rhw.Overrefine > 0) { matkMin++; matkMax += s.Rhw.Overrefine - 1; }
            Skills.HighWizardSkills.MagicPowerMatk(p.Sc, ref matkMin, ref matkMax); // SC_MAGICPOWER (status.cpp:6330-6334)
            matkMin += b.Ematk + b.EmatkHidden;
            matkMax += b.Ematk + b.EmatkHidden;
            if (Skills.SkillTree.Check(p, NvTranscendence) is var trans and > 0) // status.cpp:7432-7435
            {
                matkMin += 15 * trans + (trans > 4 ? 25 : 0);
                matkMax += 15 * trans + (trans > 4 ? 25 : 0);
            }
            matkMin = StatusChangeCalc.PseudoBuffMatk(p.Sc, matkMin); // status.cpp:6351-6352
            matkMax = StatusChangeCalc.PseudoBuffMatk(p.Sc, matkMax);
            if (b.MatkRate != 100) { matkMin = matkMin * b.MatkRate / 100; matkMax = matkMax * b.MatkRate / 100; }
            // status.cpp:6274-6278: the soul energy spheres add 3 MATK each (SC_SOULENERGY, CalcFlags Matk, refreshes it)
            matkMin += 3 * p.SkillState.SoulBall;
            matkMax += 3 * p.SkillState.SoulBall;
            s.MatkMin = Math.Clamp(matkMin, 0, ushort.MaxValue);
            s.MatkMax = Math.Clamp(matkMax, 0, ushort.MaxValue);
        }

        // ---- ASPD (status_base_amotion_pc RENEWAL_ASPD, status_calc_bl_main 6392-6415) ----
        // status_base_amotion_pc's val (status.cpp:2394-2395): a Peco slows by 50 - 10 * KN_CAVALIERMASTERY
        var aspdVal = riding ? -(50 - 10 * Skills.SkillTree.Check(p, Skills.SkillIds.KN_CAVALIERMASTERY)) : 0;
        if (!riding && ridingDragon) aspdVal = -(25 - 5 * Skills.SkillTree.Check(p, Skills.RuneKnightSkills.RK_DRAGONTRAINING)); // status.cpp:2396-2397
        aspdVal += Skills.TaekwonSkills.DevilAspd(jobs, p); // SG_DEVIL (status.cpp:2390-2391)
        if (s.Weapon == WBook && Skills.SkillTree.Check(p, Skills.SkillIds.SA_ADVANCEDBOOK) is var study and > 0) aspdVal += (study - 1) / 2 + 1; // 2388-2389
        if (HasGun(s) && Skills.SkillTree.Check(p, Skills.GunslingerSkills.GS_SINGLEACTION) is var single and > 0) aspdVal += (single + 1) / 2; // 2392-2393
        var aspd = job is null ? 0 : BaseAspd(s, job, StatusChangeCalc.AspdFixed(p.Sc) + aspdVal);
        var amotion = aspd; // aspd_rate 1000 without skills or status changes
        // status.cpp:6398-6400 (RENEWAL_ASPD): casting with SA_FREECAST slows the attack
        if (Skills.SageSkills.FreeCastLevel(p) is var freeCast and > 0) amotion = amotion * 5 * (freeCast + 10) / 100;
        // status.cpp:8352-8360: these two passives sit in status_calc_aspd, which returns 0 while the player has no status at all
        var aspdPassive = p.Sc.Empty ? 0
            : Skills.SkillTree.Check(p, Skills.SkillIds.BA_MUSICALLESSON) + Skills.SkillTree.Check(p, Skills.SkillIds.RG_PLAGIARISM);
        amotion += Math.Max(195 - amotion, 2) * (b.AspdRate2 + StatusChangeCalc.AspdBonus(p.Sc) + aspdPassive) / 100; // RE ASPD % modifier (bAspdRate, SC_INCREASEAGI)
        amotion = 2000 - amotion * 10;
        amotion += b.AspdAdd; // bAspd
        amotion -= Skills.ThirdJobExtras.FixAspd(p.Sc); // status_calc_fix_aspd (status.cpp:8385-8386)
        amotion -= Skills.NinjaGunHooks.FixAspd(p.Sc); // SC_HEAT_BARREL (status.cpp:8389-8390)
        amotion -= Skills.ThirdJobHooks2.FixAspd(p.Sc); // SC_GUST_OPTION / SC_BLAST_OPTION / SC_WILD_STORM_OPTION (status.cpp:8383-8384)
        amotion -= Skills.TaekwonHooks.FixAspd(p.Sc); // SC_SOULSHADOW (status.cpp:8387-8388)
        amotion = Skills.HomunSSkills.FixAspd(p.Sc, amotion); // SC_OVERED_BOOST on the master: final (status.cpp:8380-8381)
        s.Amotion = Math.Clamp(amotion, MaxAspdAmotion(job) / 2, 8000 / 2);
        s.Adelay = 2 * s.Amotion;
        s.Dmotion = Math.Clamp(800 - s.Agi * 4, 400, 800);
        // GetSpeed(): pc_iscarton slows by (50 - 5 * MC_PUSHCART)% before the status rates (status.cpp:8209-8210)
        if (p.Sc.Has(Sc.PushCart))
            s.Speed += s.Speed * (50 - 5 * Skills.SkillTree.Check(p, Skills.SkillIds.MC_PUSHCART)) / 100;
        // GetMoveHasteValue2() (status.cpp:8049-8060)
        var mountHaste = p.Sc.Has(Skills.TaekwonSc.Fusion) || riding || ridingDragon ? 25
            : Skills.RangerSkills.IsRidingWug(p) ? 15 + 5 * Skills.SkillTree.Check(p, Skills.RangerSkills.RA_WUGRIDER)
            : p.Sc.Has(Sc.AllRiding) ? conf.Get("rental_mount_speed_boost", 25) : 0;
        var madoSpeed = Skills.MechanicSkills.MadoSpeed(p, s.Speed); // status.cpp:8028-8039: other statuses do not change it
        s.Speed = StatusChangeCalc.Speed(p.Sc, s.Speed, mountHaste, Skills.SkillTree.Check(p, Skills.SkillIds.RG_TUNNELDRIVE),
            castRate: Skills.SageSkills.CastSpeedRate(p), itemSpeed: b.SpeedRate + b.SpeedAddRate, // status_calc_speed
            passiveHaste: jobs.IsJob(mapId, JobDb.SecondMask, "ASSASSIN") ? Skills.SkillTree.Check(p, Skills.SkillIds.TF_MISS) : 0, // status.cpp:8155-8156
            danceSlow: Skills.BardSkills.DanceSlow(p));
        if (madoSpeed > 0) s.Speed = madoSpeed;

        // ---- weight (status.cpp:3663, 3677 bAddMaxWeight) ----
        s.MaxWeight = (job?.MaxWeight ?? 20000) + c.Str * 300 + b.AddMaxWeight;
        if (Skills.SkillTree.Check(p, Skills.SkillIds.MC_INCCARRY) is var carry and > 0) s.MaxWeight += 2000 * carry; // status.cpp:3678
        if (riding && Skills.SkillTree.Check(p, Skills.SkillIds.KN_RIDING) > 0) s.MaxWeight += 10000; // status.cpp:3680-3681
        else if (ridingDragon) s.MaxWeight += 5000 + 2000 * Skills.SkillTree.Check(p, Skills.RuneKnightSkills.RK_DRAGONTRAINING); // status.cpp:3682-3683
        s.MaxWeight += Skills.TaekwonSkills.KnowledgeWeight(p.Sc, s.MaxWeight); // SC_KNOWLEDGE (status.cpp:3684-3685)
        s.MaxWeight += 2000 * Skills.SkillTree.Check(p, 681); // ALL_INCCARRY (status.cpp:3686-3687)
        Skills.ThirdJobHooks2.CalcPlayer(p, s, weight: true); // Mado Gear + 15000 (status.cpp:3688-3689)
        s.Weight = p.Inventory.Sum(i => (items.Get(i.NameId)?.Weight ?? 0) * i.Amount);
        return s;
    }

    private const int NvBreakthrough = 5075, NvTranscendence = 5077; // skill.hpp

    /// <summary>The flat Max HP / SP of NV_BREAKTHROUGH and NV_TRANSCENDENCE: perLevel a level and more at level 5.</summary>
    // Ported from rathena src/map/status.cpp:3159-3162, 3323-3326 (commit 1c33058), GPL-3.0
    private static int NoviceMaxFix(Player p, int perLevel, int atFive)
    {
        int Of(int lv) => lv > 0 ? perLevel * lv + (lv > 4 ? atFive : 0) : 0;
        return Of(Skills.SkillTree.Check(p, NvBreakthrough)) + Of(Skills.SkillTree.Check(p, NvTranscendence));
    }

    /// <summary>One of the four clans' statuses with Max HP and SP (SC_SWORDCLAN .. SC_CROSSBOWCLAN).</summary>
    private static bool ClanStatus(StatusChanges sc) => !sc.Empty && (sc.Has(659) || sc.Has(660) || sc.Has(661) || sc.Has(662));

    private static bool HasGun(StatusData s) => s.Weapon is >= WRevolver and <= WGrenade;

    // Ported from rathena src/map/status.cpp:4491-4498, 4529-4533, 4694-4707 (commit 1c33058), GPL-3.0
    /// <summary>HIT, range and critical passives of the guns, dances and maces, and AB_EUCHARISTICA.</summary>
    private static void WeaponPassives(Player p, StatusData s, BonusState b)
    {
        if (HasGun(s))
        {
            s.Hit += 2 * Skills.SkillTree.Check(p, Skills.GunslingerSkills.GS_SINGLEACTION);
            if (Skills.SkillTree.Check(p, Skills.GunslingerSkills.GS_SNAKEEYE) is var eye and > 0) { s.Hit += eye; s.Rhw.Range += eye; }
        }
        s.Cri += 10 * Skills.SkillTree.Check(p, Skills.SkillIds.DC_DANCINGLESSON);
        if (s.Weapon is WMace or W2hMace) s.Cri += 10 * Skills.SkillTree.Check(p, Skills.SkillIds.PR_MACEMASTERY);
        if (Skills.SkillTree.Check(p, 2049) is var euch and > 0) // AB_EUCHARISTICA: RC_DEMON 6, ELE_DARK 7
        {
            b.RightWeapon.AddRace[6] += euch; // left_cardfix_to_right: yes (player.conf), so only the right hand
            b.RightWeapon.AddEle[7] += euch;
            b.MagicAddRace[6] += euch;
            b.MagicAddEle[7] += euch;
            b.SubRace[6] += euch;
            b.SubEle[7] += euch;
        }
    }

    private static int Cap(int v) => Math.Clamp(v, 0, ushort.MaxValue);

    private static int DualWield(int w1, int w2)
    {
        // pc_calcweapontype (pc.cpp): W_DOUBLE_DD = 25, SS, AA, DS, DA, SA
        const int dagger = 1, sword = 2, axe = 6;
        int Kind(int w) => w == dagger ? 0 : w == sword ? 1 : w == axe ? 2 : -1;
        return (Kind(w1), Kind(w2)) switch
        {
            (0, 0) => 25, (1, 1) => 26, (2, 2) => 27,
            (0, 1) or (1, 0) => 28, (0, 2) or (2, 0) => 29, (1, 2) or (2, 1) => 30,
            _ => w1,
        };
    }

    private int MaxAspdAmotion(JobInfo? job) => PcMaxAspd(job, jobs, conf);

    // Ported from rathena src/map/pc.cpp:15251-15258 (commit 1c33058), GPL-3.0
    /// <summary>pc_maxaspd as an amotion (battle.cpp:8966-8969 converts the conf values). Kagerou/Oboro and
    /// Rebellion use max_extended_aspd (review M7). Shared with Combat.SetAttackDelay.</summary>
    public static int PcMaxAspd(JobInfo? job, JobDb jobs, BattleConfig conf)
    {
        if (job is null) return conf.Get("max_aspd", 200);
        var c = job.MapId;
        if ((c & 0x1000) != 0) return conf.Get("max_third_aspd", 140); // JOBL_THIRD
        if (jobs.IsJob(c, JobDb.SecondMask, "KAGEROUOBORO") || jobs.IsJob(c, JobDb.SecondMask, "REBELLION"))
            return conf.Get("max_extended_aspd", 140);
        if ((c & JobDb.FirstMask) == JobDb.MapIdSummoner) return conf.Get("max_summoner_aspd", 140);
        return conf.Get("max_aspd", 200);
    }

    private static int BaseAspd(StatusData s, JobInfo job, int fixedBonus)
    {
        var aspd = job.AspdBase[s.WeaponType1];
        if (s.HasShield) aspd += job.AspdBase[MaxWeaponType];
        else if (s.WeaponType2 != WFist) aspd += job.AspdBase[s.WeaponType2] / 4;
        var temp = IsRangedWeapon(s.Weapon)
            ? s.Dex * s.Dex / 7.0f + s.Agi * s.Agi * 0.5f
            : s.Dex * s.Dex / 5.0f + s.Agi * s.Agi * 0.5f;
        temp = (float)(Math.Sqrt(temp) * 0.25f) + 196;
        // status_calc_aspd(sd, &sd->sc, true) + val (riding, SG_DEVIL, SA_ADVANCEDBOOK and GS_SINGLEACTION are in fixedBonus)
        return (int)(temp + (float)fixedBonus * s.Agi / 200) - Math.Min(aspd, 200);
    }

    private static int BaseAtk(StatusData s, int level)
    {
        int str, dex, dstr;
        if (IsRangedWeapon(s.Weapon)) { dstr = str = s.Dex; dex = s.Str; }
        else { dstr = str = s.Str; dex = s.Dex; }
        _ = str;
        var v = (dstr * 10 + dex * 10 / 5 + s.Luk * 10 / 3 + level * 10 / 4) / 10 + 5 * s.Pow; // status.cpp:2476
        return Math.Clamp(v, 0, ushort.MaxValue);
    }

    private static int BaseMatk(StatusData s, int level) =>
        s.Int + s.Int / 2 + s.Dex / 5 + s.Luk / 3 + level / 4 + 5 * s.Spl; // status.cpp:2571, 2590 (BL_PC)

    // Ported from rathena src/map/status.cpp:3511-3548 (commit 1c33058), GPL-3.0
    private static int MaxHp(CharacterRow c, JobInfo? job, int vit, BonusState b, bool upper, bool tkRanker, int skillFix, int rate)
    {
        if (job is null) return 1;
        var level = Math.Max(c.BaseLevel, (short)1) - 1;
        double dmax = job.BaseHp[Math.Min(level, job.BaseHp.Length - 1)];
        if (vit > 0) dmax *= 1.0 + vit * 0.01;
        if (upper) dmax *= 1.25;
        else if (tkRanker) dmax *= 3; // status.cpp:3529-3530, 3580-3581: Taekwon ranker
        dmax += b.ParamEquip[2]; // VIT from equipment gives +1 HP each
        dmax += b.Hp + skillFix; // status_get_hpbonus STATUS_BONUS_FIX (CR_TRUST; other skills not ported)
        dmax += dmax * (b.HpRate - 100) / 100; // status_get_hpbonus_equip; item and SC rates not ported
        dmax += (long)(dmax * Math.Max(rate, -100) / 100); // status_get_hpbonus STATUS_BONUS_RATE, "Aegis accuracy" (3540-3541)
        return Math.Max(1, (int)Math.Max(dmax, 1.0));
    }

    // Ported from rathena src/map/status.cpp:3557-3594 (commit 1c33058), GPL-3.0
    private static int MaxSp(CharacterRow c, JobInfo? job, int @int, BonusState b, bool upper, bool tkRanker, int skillFix, int rate)
    {
        if (job is null) return 1;
        var level = Math.Max(c.BaseLevel, (short)1) - 1;
        double dmax = job.BaseSp[Math.Min(level, job.BaseSp.Length - 1)];
        if (@int > 0) dmax *= 1.0 + @int * 0.01;
        if (upper) dmax *= 1.25;
        else if (tkRanker) dmax *= 3; // status.cpp:3529-3530, 3580-3581: Taekwon ranker
        dmax += b.ParamEquip[3]; // INT from equipment gives +1 SP each
        dmax += b.Sp + skillFix; // status_get_spbonus STATUS_BONUS_FIX
        dmax += dmax * (b.SpRate - 100) / 100;
        dmax += (long)(dmax * Math.Max(rate, -100) / 100); // status_get_spbonus STATUS_BONUS_RATE
        return Math.Max(1, (int)Math.Max(dmax, 1.0));
    }

    /// <summary>PC_STATUS_POINT_COST with RENEWAL_STAT (pc.cpp:8800): cost of raising a stat from
    /// <paramref name="value"/> to value+1. No cap here; "0 once the job max is reached" lives only in
    /// pc_need_status_point (pc.cpp:8818-8819, StatPoints.NeedPoints).</summary>
    public static int RaiseCost(int value) =>
        value < 100 ? 2 + (value - 1) / 10 : 16 + 4 * ((value - 100) / 5);

    /// <summary>status_calc_pc's P.ATK / S.MATK / RES passives (status.cpp:4543-4570, pc_checkskill_imperial_guard pc.cpp:7413-7426).</summary>
    private static void TraitPassives(Player p, StatusData s)
    {
        int Lv(int id) => Skills.SkillTree.Check(p, id);
        if (Lv(5349) is var stage and > 0 && s.Weapon is WBow or WMusical or WWhip) { s.Patk += stage * 3; s.Smatk += stage * 3; } // TR_STAGE_MANNER
        s.Patk += Lv(5449); // HN_SELFSTUDY_TATICS
        s.Smatk += Lv(5450); // HN_SELFSTUDY_SOCERY
        if (Lv(5401) is var pfi and > 0 && s.Weapon is >= WRevolver and <= WGrenade) s.Patk += pfi + 2; // NW_P_F_I
        s.Smatk += Lv(5416); // SOA_TALISMAN_MASTERY
        if (s.Weapon == WBook && Lv(5464) is var book and > 0) s.Patk += book + 2; // SKE_WAR_BOOK_MASTERY
        if (s.Weapon == W2hStaff) s.Smatk += Lv(5228) * 2; // AG_TWOHANDSTAFF
        if (Lv(5433) is var myst and > 0) { s.Smatk += myst * 15 / 10; s.Patk += myst * 15 / 10; } // SH_MYSTICAL_CREATURE_MASTERY
        if (s.HasShield) s.Res += Lv(5258) * 3; // IG_SHIELD_MASTERY
    }
}
