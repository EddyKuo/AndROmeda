// Script command rules for the last NPCs ScriptCheck kept disabled: skill effects, monster skills by area, level
// reset, reputation, mercenary faith, unit identification, the bank window, free cells, homunculus morph / mutate.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp: script_skill_effect 15500-15513, BUILDIN_FUNC(skilleffect) 15519-15559,
//    BUILDIN_FUNC(npcskilleffect) 15566-15591, buildin_mobuseskill_sub 22405-22441, BUILDIN_FUNC(areamobuseskill)
//    22447-22514, BUILDIN_FUNC(resetlvl) 12897-12908, BUILDIN_FUNC(getunittype) 19032-19060, BUILDIN_FUNC(rid2name)
//    18893-18916, BUILDIN_FUNC(get_reputation_points) 27281-27303, BUILDIN_FUNC(add_reputation_points) 27305-27332,
//    BUILDIN_FUNC(mercenary_get_faith) 20864-20889, BUILDIN_FUNC(mercenary_set_faith) 20891-20924,
//    BUILDIN_FUNC(openbank) 27080-27099, BUILDIN_FUNC(getfreecell) 20657-20724, BUILDIN_FUNC(homunculus_mutate)
//    12721-12754, BUILDIN_FUNC(morphembryo) 12760-12793, BUILDIN_FUNC(checkhomcall) 12816-12832
//  - src/map/pc.cpp: pc_resetlvl 9237-9338
//  - src/map/battle.cpp: battle_getenemy_sub 156-192, battle_getenemy 194-209
//  - src/map/clif.cpp: clif_reputation_type 24251-24268
//  - src/map/script.cpp: script_countitem_sub 7137-7202 (expanded 1, countitem2), buildin_delitem_search 8415-8545
//    (exact_match 1, delitem2), BUILDIN_FUNC(getinventorylist) 15029-15070; src/map/pc.cpp: pc_can_trade_item 1337-1346
// Left out: skilleffect's pc_setstand / skill_sit for a sitting player (players do not sit on this server yet); the
// party member level update of pc_resetlvl goes through clif_updatestatus SP_BASELEVEL (EnterSequence.Par); master_id
// targets of areamobuseskill (no monster has a master here: target 2 finds nothing).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Units;

public static partial class ScriptUnits
{
    /// <summary>script_skill_effect: the skill's animation on bl, as its cast type shows it.</summary>
    public static void SkillEffect(MapInstance map, Unit bl, SkillData s, int lv, long tick)
    {
        switch (UnitSkill.CastTypeOf(s))
        {
            case CastType.Ground:
                UnitSkill.PosEffect(map, bl, s.Id, lv, bl.X, bl.Y, tick);
                break;
            case CastType.NoDamage:
                UnitSkill.NoDamage(map, bl, bl, s.Id, lv);
                break;
            case CastType.Damage:
            {
                var st = Combat.StatusOf(bl);
                UnitSkill.Damage(map, bl, bl, tick, st.Amotion, st.Dmotion, 0, 1, s.Id, lv, (DamageType)s.Hit);
                break;
            }
        }
    }

    /// <summary>battle_getenemy: a random enemy of src within range (at most the first 30 found), null for none.</summary>
    private static Unit? GetEnemy(MapInstance map, Unit src, int range, IRandom rnd)
    {
        var found = new List<Unit>();
        foreach (var bl in map.UnitsInRange(src.X, src.Y, range))
        {
            if (found.Count >= 30) break; // MAX_ENEMY_SEARCH_COUNT
            if (bl.Id == src.Id || bl.Map != map || Math.Max(Math.Abs(bl.X - src.X), Math.Abs(bl.Y - src.Y)) > range) continue;
            if (bl is not (Player or Mob or Homunculus or Mercenary)) continue; // DEFAULT_ENEMY_TYPE: BL_MOB|BL_PC|BL_HOM|BL_MER
            if (bl.IsDead) continue;
            if (!Combat.CheckVisibility(src, bl)) continue;
            if (Combat.IsEnemy(src, bl)) found.Add(bl);
        }
        return found.Count == 0 ? null : found[rnd.Next(found.Count)];
    }

    /// <summary>
    /// areamobuseskill: every monster of mobId within range of (x, y) casts the skill (target 0 itself, 1 its target,
    /// 2 its master, else a random enemy in skill range) and shows emotion. Value = how many cast.
    /// </summary>
    public static int AreaMobUseSkill(MapInstance map, int x, int y, int range, int mobId, SkillData s, int lv, int casttime,
        bool cancel, int emotion, int target, IRandom rnd)
    {
        var count = 0;
        foreach (var md in map.UnitsInRange(x, y, range, others: false).OfType<Mob>().Where(m => m.Map == map && Math.Max(Math.Abs(m.X - x), Math.Abs(m.Y - y)) <= range).ToList())
        {
            if (md.Data.Id != mobId) continue;
            // 0:self, 1:target, 2:master, default:random
            Unit? tbl = target switch
            {
                0 => md,
                1 => md.TargetId != 0 ? map.Units.FirstOrDefault(u => u.Id == md.TargetId) : null,
                2 => null,
                _ => GetEnemy(map, md, s.GetRange(lv), rnd), // skill_get_range2: the level's range
            };
            if (tbl is null || md.Map != map) continue;
            if (md.Cast.Timer is not null) UnitSkill.CastCancel(map, md); // Cancel the casting skill.
            if (UnitSkill.CastTypeOf(s) == CastType.Ground) UnitSkill.UsePos(map, md, tbl.X, tbl.Y, s.Id, lv, casttime, cancel);
            else UnitSkill.UseId(map, md, tbl.Id, s.Id, lv, casttime, cancel);
            map.SendArea(md.X, md.Y, new ZcEmotion { Gid = md.Id, Type = (byte)emotion });
            count++;
        }
        return count;
    }

    /// <summary>pc_resetlvl: type 1 back to novice level 1 with stats 1, 2 levels and exp, 3 base level, 4 job level.</summary>
    public static void ResetLevel(MapInstance? map, Player sd, GameData data, int type)
    {
        var c = sd.Character;
        if (type != 3) // Also reset skills
            SkillTree.ResetSkill(map, sd, data);
        if (type == 1)
        {
            c.SkillPoint = 0;
            c.TraitPoint = 0;
            c.BaseLevel = 1;
            c.JobLevel = 1;
            c.BaseExp = 0;
            c.JobExp = 0;
            if (c.Option != 0) c.Option = 0;
            c.Str = c.Agi = c.Vit = c.Int = c.Dex = c.Luk = 1;
            c.Pow = c.Sta = c.Wis = c.Spl = c.Con = c.Crt = 0;
            if (c.Class == JobNoviceHigh)
            {
                c.StatusPoint = 100; // not 88 [celest]
                // give platinum skills upon changing
                sd.Skills[SkillIds.NV_FIRSTAID] = 1;
                sd.Skills[SkillIds.NV_TRICKDEAD] = 1;
            }
        }
        if (type == 2)
        {
            c.SkillPoint = 0;
            c.BaseLevel = 1;
            c.JobLevel = 1;
            c.BaseExp = 0;
            c.JobExp = 0;
        }
        if (type == 3)
        {
            c.BaseLevel = 1;
            c.BaseExp = 0;
        }
        if (type == 4)
        {
            c.JobLevel = 1;
            c.JobExp = 0;
        }
        EnterSequence.Par(sd, Sp.StatusPoint, c.StatusPoint);
        EnterSequence.Par(sd, Experience.SpTraitPoint, c.TraitPoint);
        EnterSequence.SendTraitStats(sd);
        EnterSequence.Par(sd, Sp.BaseLevel, c.BaseLevel);
        EnterSequence.Par(sd, Sp.JobLevel, c.JobLevel);
        EnterSequence.LongPar(sd, Sp.BaseExp, c.BaseExp);
        EnterSequence.LongPar(sd, Sp.JobExp, c.JobExp);
        EnterSequence.LongPar(sd, Sp.NextBaseExp, Experience.NextBaseExp(sd, data));
        EnterSequence.LongPar(sd, Sp.NextJobExp, Experience.NextJobExp(sd, data));
        EnterSequence.Par(sd, Sp.SkillPoint, c.SkillPoint);
        for (var sp = Sp.Str; sp <= Sp.Luk; sp++) // Updates needed stat points - Valaris
            sd.Send(new ZcStatusChange { StatusId = (ushort)(Sp.UStr + sp - Sp.Str), Value = (byte)StatPoints.NeedPoints(sd, data, sp, 1) });
        // unequip items that can't be equipped by base 1 [Valaris]
        foreach (var it in sd.Inventory.Where(i => i.Equip != 0).ToList())
            if (!InventoryOps.IsEquipOk(sd, data, it)) InventoryOps.Unequip(sd, data, it, recalc: false);
        StatusNotify.Recalc(sd, data); // status_calc_pc(sd, SCO_FORCE); sends the stats
        SkillTree.SendList(sd, data); // clif_skillinfoblock
    }

    // Ported from rathena src/map/script.cpp:10589-10616 (BUILDIN_FUNC(setoption)) (commit 1c33058), GPL-3.0
    /// <summary>setoption: flag null with option 0 removes falcon and Peco (NEW_CARTS: not the cart); else add or remove.</summary>
    public static void ScriptSetOption(Player sd, GameData data, int option, int? flag)
    {
        var f = 1;
        if (flag is { } given) f = given;
        else if (option == 0)
        { // Request to remove everything.
            f = 0;
            option = OptionFalcon | OptionRiding;
        }
        if (f != 0)
        { // Add option
            if ((option & OptionWedding) != 0 && data.Battle.Get("wedding_modifydisplay", 0) == 0)
                option &= ~OptionWedding; // Do not show the wedding sprites
            SetOption(sd, data, sd.Character.Option | option);
        }
        else SetOption(sd, data, sd.Character.Option & ~option); // Remove option
    }

    /// <summary>JOB_NOVICE_HIGH.</summary>
    private const int JobNoviceHigh = 4001;

    /// <summary>map_id2bl's type for getunittype (BL_* bits) and the name rid2name gives; null for no such unit.</summary>
    public static (int Type, string Name)? Identify(Unit u) => u switch
    {
        Player p => ((int)BlType.Pc, p.Character.Name),
        Mob m => ((int)BlType.Mob, m.Name),
        Npc n => ((int)BlType.Npc, n.ExName),
        Pet pet => ((int)BlType.Pet, pet.DisplayName),
        Homunculus h => ((int)BlType.Hom, h.HomName),
        Mercenary mer => ((int)BlType.Mer, mer.DisplayName),
        _ => null,
    };

    // ---- reputation (pc_readreg2 / pc_setreg2 of reputation->variable)

    /// <summary>cap_value(a, min, max): the maximum is checked first.</summary>
    private static long Cap(long a, long min, long max) => a >= max ? max : a <= min ? min : a;

    /// <summary>get_reputation_points: the points capped to the type's range; null for an unknown type.</summary>
    public static long? ReputationPoints(GameData data, ICharVariables? vars, Player sd, long type) =>
        data.Reputation.ById.TryGetValue(type, out var r)
            ? Cap(vars?.GetNum(sd.CharId, r.Variable) ?? 0, r.Minimum, r.Maximum)
            : null;

    /// <summary>add_reputation_points: adds, caps, stores and sends ZC_REPUTE_INFO for the type. Null for an unknown type or a failed write.</summary>
    public static long? AddReputationPoints(GameData data, ICharVariables? vars, Player sd, long type, long points)
    {
        if (!data.Reputation.ById.TryGetValue(type, out var r) || vars is null) return null;
        var value = Cap(vars.GetNum(sd.CharId, r.Variable) + points, r.Minimum, r.Maximum);
        if (!vars.SetNum(sd.CharId, r.Variable, value)) return null;
        sd.Send(new ZcReputeInfo { Success = 1, Reputes = [new ZcReputeInfoSub { Type = (ulong)type, Points = value }] });
        return value;
    }

    // ---- mercenary guild faith (ARCH_MERC_GUILD 0, SPEAR_MERC_GUILD 1, SWORD_MERC_GUILD 2)

    /// <summary>mercenary_get_faith: 0 for an unknown guild.</summary>
    public static int MercenaryFaith(Player sd, int guild) => guild switch
    {
        0 => sd.MercOwner.ArchFaith,
        1 => sd.MercOwner.SpearFaith,
        2 => sd.MercOwner.SwordFaith,
        _ => 0,
    };

    /// <summary>mercenary_set_faith: adds value (capped to 0..INT_MAX); the mercenary window updates when the mercenary is of that guild. False for an unknown guild.</summary>
    public static bool AddMercenaryFaith(Player sd, int guild, int value, long now)
    {
        var o = sd.MercOwner;
        int Add(int v) => (int)Math.Clamp((long)v + value, 0, int.MaxValue);
        switch (guild)
        {
            case 0: o.ArchFaith = Add(o.ArchFaith); break;
            case 1: o.SpearFaith = Add(o.SpearFaith); break;
            case 2: o.SwordFaith = Add(o.SwordFaith); break;
            default: return false; // Invalid Guild
        }
        if (sd.Merc is { } md && (int)md.Guild - 1 == guild) MercenaryPort.UpdateStatus(sd, MercenaryPort.SpMercFaith, null, now);
        return true;
    }

    // ---- windows

    /// <summary>out_ui_type OUT_UI_BANK (clif.hpp:1416).</summary>
    private const sbyte OutUiBank = 0;

    /// <summary>openbank: clif_ui_open(sd, OUT_UI_BANK, 0).</summary>
    public static void OpenBank(Player sd) => sd.Send(new ZcUiOpen { UiType = OutUiBank, Data = 0 });

    /// <summary>
    /// getfreecell: map_search_freecell(bl, m, x, y, rx, ry, flag): flag&amp;1 searches around (x, y), else around the
    /// attached unit (nothing without one). Returns the cell found, or the center when none is (rathena leaves the last
    /// cell it tried). flag&amp;2 (reachable from the unit) is left out.
    /// </summary>
    public static (int X, int Y) FreeCell(MapInstance map, Unit? bl, GameData data, int x, int y, int rx, int ry, int flag)
    {
        if (bl is null && (flag & 1) == 0) return (x, y); // Incorrect usage
        int bx = (flag & 1) != 0 ? x : bl!.X, by = (flag & 1) != 0 ? y : bl!.Y;
        int cx = bx, cy = by;
        Spawner.SearchFreeCell(map, ref cx, ref cy, rx, ry, flag, 50, data.Battle);
        return (cx, cy);
    }

    // ---- homunculus (ITEMID_STRANGE_EMBRYO 6415)

    private const int ItemIdStrangeEmbryo = 6415;
    private const byte EtSweat = 4;

    /// <summary>
    /// morphembryo: a level 99+ evolved homunculus becomes a Strange Embryo item (hom_vaporize HOM_ST_MORPH). False
    /// (with a sweat emotion) otherwise or when the item does not fit.
    /// </summary>
    public static bool MorphEmbryo(MapInstance map, Player sd, GameData data)
    {
        if (sd.Homun is not { } hd) return false;
        if (hd.IsActive)
        {
            var mClass = HomunculusDb.MapId(hd.Class);
            if (mClass != -1 && (mClass & HomunculusDb.HomEvo) != 0 && hd.HomLevel >= 99)
            {
                var it = new InventoryItem { NameId = ItemIdStrangeEmbryo, Identify = true, Amount = 1 };
                if (InventoryOps.Add(sd, data, it, 1) is var r && r != AddItemResult.Success)
                {
                    if (data.Items.Get(ItemIdStrangeEmbryo) is { } ed) sd.Send(InventoryOps.PickupAck(it, ed, 0, (byte)r)); // clif_additem(sd, 0, 0, i)
                    Emote(map, sd, EtSweat); // Fail to avoid item drop exploit.
                }
                else
                {
                    HomunculusPort.Vaporize(map, sd, HomState.Morph, data);
                    return true;
                }
            }
            else Emote(map, hd, EtSweat);
        }
        else Emote(map, sd, EtSweat);
        return false;
    }

    /// <summary>
    /// homunculus_mutate: a morphed level 99+ evolved homunculus with a Strange Embryo comes back as the S class
    /// homunId (random MER_EIRA..MER_ELEANOR when 0). False with a sweat emotion otherwise.
    /// </summary>
    public static bool MutateHomunculus(MapInstance map, Player sd, GameData data, int homunId, Func<int> newId, IRandom rnd)
    {
        if (sd.Homun is not { } hd) return false;
        if (homunId == 0) homunId = 6048 + rnd.Next(5); // rnd_value(MER_EIRA, MER_ELEANOR)
        if (hd.Vaporize == HomState.Morph)
        {
            int mClass = HomunculusDb.MapId(hd.Class), mId = HomunculusDb.MapId(homunId);
            var embryo = sd.Inventory.Where(i => i.NameId == ItemIdStrangeEmbryo && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault();
            if (mClass != -1 && mId != -1 && (mClass & HomunculusDb.HomEvo) != 0 && (mId & HomunculusDb.HomS) != 0 && hd.HomLevel >= 99 && embryo is not null)
            {
                hd.Vaporize = HomState.Rest; // Remove morph state.
                HomunculusPort.Call(map, sd, data, newId, rnd); // Respawn homunculus.
                HomunculusPort.Mutate(map, hd, homunId, data);
                InventoryOps.Delete(sd, data, embryo.Index, 1);
                return true;
            }
        }
        Emote(map, sd, EtSweat);
        return false;
    }

    private static void Emote(MapInstance map, Unit u, byte type)
    {
        if (u.Map == map) map.SendArea(u.X, u.Y, new ZcEmotion { Gid = u.Id, Type = type });
    }

    // ---- countitem2 / delitem2 / getinventorylist

    private static bool SameExact(InventoryItem itm, int identify, int refine, int attribute, IReadOnlyList<int> cards) =>
        (itm.Identify ? 1 : 0) == identify && itm.Refine == refine && itm.Attribute == attribute && itm.EnchantGrade == 0
        && itm.Cards.Length >= 4 && itm.Cards[0] == cards[0] && itm.Cards[1] == cards[1] && itm.Cards[2] == cards[2] && itm.Cards[3] == cards[3];

    /// <summary>script_countitem_sub expanded 1 (countitem2): stacks without an expiry that match every attribute (enchant grade 0).</summary>
    public static int CountExact(Player sd, int nameId, int identify, int refine, int attribute, IReadOnlyList<int> cards) =>
        sd.Inventory.Where(i => i.NameId == nameId && i.Amount > 0 && i.ExpireTime is null && SameExact(i, identify, refine, attribute, cards))
            .Sum(i => i.Amount);

    /// <summary>
    /// buildin_delitem_search with exact_match 1 (delitem2): not-equipped stacks first, then any; every attribute must
    /// match. Nothing is deleted when the inventory holds fewer than amount.
    /// </summary>
    public static bool DeleteExact(Player sd, GameData data, int nameId, int amount, int identify, int refine, int attribute, IReadOnlyList<int> cards)
    {
        var take = new List<(int Index, int Amount)>();
        var left = amount;
        var important = 0;
        var items = sd.Inventory.OrderBy(i => i.Index).ToList();
        // 1st pass -- less important items / exact match
        foreach (var itm in items)
        {
            if (left == 0) break;
            if (itm.NameId != nameId || itm.Amount <= 0) continue;
            if (itm.Equip != 0 || itm.Refine != refine) { important++; continue; } // not matching attributes
            if (!SameExact(itm, identify, refine, attribute, cards)) continue;
            var n = Math.Min(left, itm.Amount);
            take.Add((itm.Index, n));
            left -= n;
        }
        // 2nd pass -- any matching item
        if (left != 0 && important != 0)
            foreach (var itm in items)
            {
                if (left == 0) break;
                if (itm.NameId != nameId || itm.Amount <= 0 || take.Exists(t => t.Index == itm.Index)) continue;
                if (!SameExact(itm, identify, refine, attribute, cards)) continue;
                var n = Math.Min(left, itm.Amount);
                take.Add((itm.Index, n));
                left -= n;
            }
        if (left != 0) return false; // not enough items
        foreach (var (index, n) in take) InventoryOps.Delete(sd, data, index, n);
        return true;
    }

    /// <summary>pc_can_trade_item: no expiry, not bound (unless the group may give bound items) and tradable for the group.</summary>
    public static bool CanTradeItem(Player sd, GameData data, InventoryItem it) =>
        it.ExpireTime is null && (it.Bound == 0 || sd.CanGiveBoundedItems(data.Groups))
        && ItemViews.Allowed(it, data.Items, ItemTrade.NoTrade, data.Groups.Level(sd.GroupId));

    // ---- showscript (script.cpp:24370-24402, clif_showscript clif.cpp)

    /// <summary>send_target values showscript passes (clif.hpp enum send_target).</summary>
    public const int SendAllSameMap = 1, SendArea = 2, SendAreaWos = 3, SendSelf = 24;

    /// <summary>
    /// clif_showscript: ZC_SHOWSCRIPT (0x8b3) with the unit's id, the message cut to 247 bytes and its NUL. Targets
    /// ALL_SAMEMAP, AREA_WOS and SELF are sent as such; every other one as AREA (the party / guild / chat ones are
    /// not used by the NPC scripts).
    /// </summary>
    public static void ShowScript(MapInstance map, Unit bl, byte[] message, int target)
    {
        const int Max = 256 - 8 - 1;
        var text = message.Length > Max ? message[..Max] : message;
        var packet = new ZcShowscript { Gid = (uint)bl.Id, Message = text };
        switch (target)
        {
            case SendSelf:
                (bl as Player)?.Send(packet);
                break;
            case SendAllSameMap:
                foreach (var p in map.Players) p.Send(packet);
                break;
            case SendAreaWos:
                map.SendArea(bl.X, bl.Y, packet, bl);
                break;
            default:
                map.SendArea(bl.X, bl.Y, packet, bl as Npc);
                break;
        }
    }
}
