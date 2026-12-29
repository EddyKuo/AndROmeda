// Part of the Unit service of the Game API (UnitApiService.cs): the members that were in the GameApiImpl file named
// below (Wave 4 split).
// From GameApiImpl.UnitsMisc.cs:
// Game API: the last part of the Unit group (GameApi/Units.Misc.cs): stylist and look, merge window, skill effects,
// areamobuseskill, reputation, setoption, level / stat resets, unit identity, message, mercenary faith, broken items,
// bank window, free cells, homunculus morph / mutate, countitem2 / delitem2 / getinventorylist and setbattleflag.
// The rules are in Units/ScriptUnits.Misc.cs, Units/PlayerLook.cs and Items/*; this file checks the caller, finds the
// unit and runs the rule on its map's queue (P3, review I1: writes are posted from another map's actor).
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class UnitApiService
{
    /// <summary>A write on the subject's map: at once there, posted from another map's actor, else waited for.</summary>
    private ApiResult OnSubject(CallContext ctx, string op, Func<Player, MapInstance, ApiResult> job)
    {
        if (Denied(ctx, op)) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { Map: { } map } p) return ResultCode.NoSubject;
        return Apply(map, () => p.Map == map ? job(p, map) : ResultCode.Unavailable);
    }

    /// <summary>A value computed on the subject's map: waited for when this thread may wait, else posted (value = posted).</summary>
    private ApiResult<T> OnSubject<T>(CallContext ctx, string op, Func<Player, MapInstance, ApiResult<T>> job, T posted)
    {
        if (Denied(ctx, op)) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { Map: { } map } p) return ResultCode.NoSubject;
        return AskOrPost(map, () => p.Map == map ? job(p, map) : ResultCode.Unavailable, posted);
    }

    ApiResult IUnitApi.OpenStylist(CallContext ctx)
    {
        if (!Stylist.Enabled(_world.Data)) return Denied(ctx, "Unit.OpenStylist") ? ResultCode.NotPermitted : ResultCode.Unavailable;
        return OnSubject(ctx, "Unit.OpenStylist", (p, _) => { Stylist.Open(p); return ApiResult.Success; });
    }

    // Ported from rathena src/map/script.cpp:27635-27645 BUILDIN_FUNC(specialpopup) and src/map/clif.cpp:25597-25606
    // clif_specialpopup (commit 1c33058), GPL-3.0: SELF, PACKETVER >= 20221005.
    ApiResult IUnitApi.SpecialPopup(CallContext ctx, int popupId) =>
        OnSubject(ctx, "Unit.SpecialPopup", (p, _) => { p.Send(new RoServer.Protocol.ZcSpecialpopup { PpId = popupId }); return ApiResult.Success; });

    ApiResult IUnitApi.SetLook(CallContext ctx, int type, int value)
    {
        if (type is < PlayerLook.LookBase or > PlayerLook.LookBody2) return Denied(ctx, "Unit.SetLook") ? ResultCode.NotPermitted : ResultCode.InvalidArgument;
        return OnSubject(ctx, "Unit.SetLook", (p, _) => { PlayerLook.Change(p, _world.Data, type, value); return ApiResult.Success; });
    }

    ApiResult IUnitApi.ChangeBase(CallContext ctx, int viewClass) =>
        OnSubject(ctx, "Unit.ChangeBase", (p, map) => { ViewData.ChangeBase(map, p, _world.Data, viewClass); return ApiResult.Success; });

    ApiResult<int> IUnitApi.GetLook(CallContext ctx, int type)
    {
        if (Denied(ctx, "Unit.GetLook")) return ResultCode.NotPermitted;
        if (SubjectOrCalculating(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<int>.Success(PlayerLook.Get(p, type)); // character scalars (review I1)
    }

    ApiResult<int> IUnitApi.OpenMergeItem(CallContext ctx) =>
        OnSubject(ctx, "Unit.OpenMergeItem", (p, _) => ApiResult<int>.Success(MergeItem.Open(p, _world.Data)), -1);

    ApiResult IUnitApi.SkillEffect(CallContext ctx, int unitId, string skill, int level)
    {
        if (Denied(ctx, "Unit.SkillEffect")) return ResultCode.NotPermitted;
        if (_world.Data.Skills.Get(SkillIdOf(skill)) is not { } s) return ResultCode.InvalidArgument; // Invalid skill defined
        if (UnitOrSubject(ctx, unitId) is not var (u, map)) return ResultCode.NotFound;
        return Apply(map, () =>
        {
            if (u.Map == map) ScriptUnits.SkillEffect(map, u, s, level, map.Now);
            return ApiResult.Success;
        });
    }

    ApiResult<int> IUnitApi.AreaMobUseSkill(CallContext ctx, string mapName, int x, int y, int range, string mob, string skill,
        int level, int casttime, bool cancel, int emotion, int target)
    {
        if (Denied(ctx, "Unit.AreaMobUseSkill")) return ResultCode.NotPermitted;
        if (_world.Map(mapName) is not { } map) return ResultCode.NotFound; // invalid map name
        var mobs = _world.Data.Mobs;
        var md = int.TryParse(mob, out var mobId) ? mobs.Get(mobId) : mobs.Get(mob);
        if (md is null) return ResultCode.InvalidArgument; // non-existing monster
        if (_world.Data.Skills.Get(SkillIdOf(skill)) is not { } s) return ResultCode.InvalidArgument; // Invalid skill
        var max = _world.Data.Battle.Get("mob_max_skilllvl", 100);
        if (level > max) level = max;
        return AskOrPost(map, () => ApiResult<int>.Success(
            ScriptUnits.AreaMobUseSkill(map, x, y, range, md.Id, s, level, casttime, cancel, emotion, target, map.Random)), -1);
    }

    ApiResult<long> IUnitApi.ReputationPoints(CallContext ctx, long type)
    {
        if (Denied(ctx, "Unit.ReputationPoints")) return ResultCode.NotPermitted;
        if (SubjectOrCalculating(ctx) is not { } p) return ResultCode.NoSubject;
        // The character variables are a thread-safe store (review I1).
        return ScriptUnits.ReputationPoints(_world.Data, _world.CharVariables, p, type) is { } v ? ApiResult<long>.Success(v) : ResultCode.NotFound;
    }

    ApiResult<long> IUnitApi.AddReputationPoints(CallContext ctx, long type, long points)
    {
        if (Denied(ctx, "Unit.AddReputationPoints")) return ResultCode.NotPermitted;
        if (!_world.Data.Reputation.ById.ContainsKey(type)) return ResultCode.NotFound;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return ScriptUnits.AddReputationPoints(_world.Data, _world.CharVariables, p, type, points) is { } v
            ? ApiResult<long>.Success(v)
            : ResultCode.Unavailable; // pc_setreg2 failed
    }

    ApiResult IUnitApi.SetOption(CallContext ctx, int option, int? flag) =>
        OnSubject(ctx, "Unit.SetOption", (p, _) => { ScriptUnits.ScriptSetOption(p, _world.Data, option, flag); return ApiResult.Success; });

    ApiResult IUnitApi.ResetLevel(CallContext ctx, int type) =>
        OnSubject(ctx, "Unit.ResetLevel", (p, map) => { ScriptUnits.ResetLevel(map, p, _world.Data, type); return ApiResult.Success; });

    ApiResult IUnitApi.ResetStats(CallContext ctx) =>
        OnSubject(ctx, "Unit.ResetStats", (p, _) => { Core.Status.PlayerCommands.ResetState(p, _world.Data); return ApiResult.Success; });

    ApiResult<UnitIdentity> IUnitApi.Identify(CallContext ctx, int unitId)
    {
        if (Denied(ctx, "Unit.Identify")) return ResultCode.NotPermitted;
        // map_id2bl: the id index is thread-safe and the name and kind never change (review I1).
        if (FindUnit(unitId) is not var (u, _) || ScriptUnits.Identify(u) is not var (type, name)) return ResultCode.NotFound;
        return ApiResult<UnitIdentity>.Success(new UnitIdentity(type, name));
    }

    ApiResult IUnitApi.DisplayMessage(CallContext ctx, string name, string text)
    {
        if (Denied(ctx, "Unit.DisplayMessage")) return ResultCode.NotPermitted;
        if (_world.OnlineByName(name) is not { } p) return ResultCode.NotFound;
        EnterSequence.DisplayMessage(p, text); // a packet to that player alone
        return ApiResult.Success;
    }

    ApiResult<int> IUnitApi.MercenaryFaith(CallContext ctx, int guild)
    {
        if (Denied(ctx, "Unit.MercenaryFaith")) return ResultCode.NotPermitted;
        if (SubjectOrCalculating(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<int>.Success(ScriptUnits.MercenaryFaith(p, guild)); // scalars (review I1)
    }

    ApiResult IUnitApi.AddMercenaryFaith(CallContext ctx, int guild, int value)
    {
        if (guild is < 0 or > 2) return Denied(ctx, "Unit.AddMercenaryFaith") ? ResultCode.NotPermitted : ResultCode.InvalidArgument;
        return OnSubject(ctx, "Unit.AddMercenaryFaith", (p, map) =>
            ScriptUnits.AddMercenaryFaith(p, guild, value, map.Now) ? ApiResult.Success : ResultCode.InvalidArgument);
    }

    ApiResult<int> IUnitApi.BrokenItem(CallContext ctx, int num)
    {
        if (Denied(ctx, "Unit.BrokenItem")) return ResultCode.NotPermitted;
        if (SubjectOrCalculating(ctx) is not { } p) return ResultCode.NoSubject;
        // The inventory is the map's: read there when this thread may wait, else 0 (unknown, review I1).
        if (p.Map is { } map && !map.Actor.IsCurrent && !MayWait(map)) return ApiResult<int>.Success(0);
        return ApiResult<int>.Success(p.Map is { } m ? ReadOn(m, () => BrokenItems.BrokenId(p, num)) : BrokenItems.BrokenId(p, num));
    }

    ApiResult IUnitApi.Repair(CallContext ctx, int num) =>
        OnSubject(ctx, "Unit.Repair", (p, _) => BrokenItems.RepairNth(p, _world.Data, num) ? ApiResult.Success : ResultCode.NotFound);

    ApiResult<int> IUnitApi.RepairAll(CallContext ctx) =>
        OnSubject(ctx, "Unit.RepairAll", (p, _) => ApiResult<int>.Success(BrokenItems.RepairAll(p, _world.Data)), -1);

    ApiResult IUnitApi.OpenBank(CallContext ctx)
    {
        if (Denied(ctx, "Unit.OpenBank")) return ResultCode.NotPermitted;
        if (_world.Data.Battle.Get("feature.banking", 1) == 0) return ResultCode.Unavailable; // banking is disabled
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        ScriptUnits.OpenBank(p); // a packet to the player alone
        return ApiResult.Success;
    }

    ApiResult<MapPosition> IUnitApi.FreeCell(CallContext ctx, string mapName, int x, int y, int rx, int ry, int flag)
    {
        if (Denied(ctx, "Unit.FreeCell")) return ResultCode.NotPermitted;
        var sd = Subject(ctx);
        var map = mapName == "this" && sd?.Map is { } own ? own : _world.Map(mapName);
        if (map is null) return ResultCode.NotFound;
        // The cells and the random source are the map's: computed there when this thread may wait, else the center (review I1).
        if (!map.Actor.IsCurrent && !MayWait(map)) return ApiResult<MapPosition>.Success(new MapPosition(map.Name, x, y));
        var (fx, fy) = ReadOn(map, () => ScriptUnits.FreeCell(map, sd?.Map == map ? sd : null, _world.Data, x, y, rx, ry, flag));
        return ApiResult<MapPosition>.Success(new MapPosition(map.Name, fx, fy));
    }

    ApiResult<bool> IUnitApi.MorphEmbryo(CallContext ctx) =>
        OnSubject(ctx, "Unit.MorphEmbryo", (p, map) => ApiResult<bool>.Success(ScriptUnits.MorphEmbryo(map, p, _world.Data)), false);

    ApiResult<bool> IUnitApi.MutateHomunculus(CallContext ctx, int homunId) =>
        OnSubject(ctx, "Unit.MutateHomunculus", (p, map) =>
            ApiResult<bool>.Success(ScriptUnits.MutateHomunculus(map, p, _world.Data, homunId, _world.NewUnitId, map.Random)), false);

    private static int[] CardsOf(ItemDetails d) => [d.Card0, d.Card1, d.Card2, d.Card3];

    ApiResult<int> IUnitApi.CountItemExact(CallContext ctx, int itemId, ItemDetails details)
    {
        if (Denied(ctx, "Unit.CountItemExact")) return ResultCode.NotPermitted;
        if (_world.Data.Items.Get(itemId) is null) return ResultCode.NotFound;
        if (SubjectOrCalculating(ctx) is not { } p) return ResultCode.NoSubject;
        var cards = CardsOf(details);
        int Count() => ScriptUnits.CountExact(p, itemId, details.Identify, details.Refine, details.Attribute, cards);
        if (p.Map is { } map && !map.Actor.IsCurrent && !MayWait(map)) return ApiResult<int>.Success(0); // unknown (review I1)
        return ApiResult<int>.Success(p.Map is { } m ? ReadOn(m, Count) : Count());
    }

    ApiResult IUnitApi.DeleteItemExact(CallContext ctx, int itemId, int amount, ItemDetails details)
    {
        if (Denied(ctx, "Unit.DeleteItemExact")) return ResultCode.NotPermitted;
        if (_world.Data.Items.Get(itemId) is null) return ResultCode.NotFound;
        if (amount <= 0) return ApiResult.Success; // nothing to do
        var cards = CardsOf(details);
        return OnSubject(ctx, "Unit.DeleteItemExact", (p, _) =>
            ScriptUnits.DeleteExact(p, _world.Data, itemId, amount, details.Identify, details.Refine, details.Attribute, cards)
                ? ApiResult.Success
                : ResultCode.NotEnoughItems);
    }

    ApiResult<IReadOnlyList<InventoryRow>> IUnitApi.InventoryList(CallContext ctx)
    {
        if (Denied(ctx, "Unit.InventoryList")) return ResultCode.NotPermitted;
        if (SubjectOrCalculating(ctx) is not { } p) return ResultCode.NoSubject;
        IReadOnlyList<InventoryRow> Rows() => p.Inventory.Where(i => i.NameId > 0 && i.Amount > 0).OrderBy(i => i.Index)
            .Select(i => new InventoryRow(i.Index, i.NameId, i.Amount, (int)i.Equip, i.Refine, i.Identify, i.Attribute,
                [.. i.Cards.Take(4)], i.ExpireTime is { } e ? new DateTimeOffset(DateTime.SpecifyKind(e, DateTimeKind.Utc)).ToUnixTimeSeconds() : 0,
                i.Bound, i.EnchantGrade,
                Enumerable.Range(0, 5).Select(k => k < i.Options.Length ? new RandomOptionValue(i.Options[k].Id, i.Options[k].Value, i.Options[k].Param) : new RandomOptionValue(0, 0, 0)).ToList(),
                ScriptUnits.CanTradeItem(p, _world.Data, i), i.Favorite))
            .ToList();
        // The inventory is the map's: read there when this thread may wait, else empty (unknown, review I1).
        if (p.Map is { } map && !map.Actor.IsCurrent && !MayWait(map)) return ApiResult<IReadOnlyList<InventoryRow>>.Success([]);
        return ApiResult<IReadOnlyList<InventoryRow>>.Success(p.Map is { } m ? ReadOn(m, Rows) : Rows());
    }

    ApiResult<ElementalInfo> IUnitApi.GetElemental(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Unit.GetElemental")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return OnMapSync(p, () => p.Elem is { } ed ? ApiResult<ElementalInfo>.Success(new(ed.EleId, ed.Id, ed.Db.Id)) : ResultCode.NotFound);
    }

    ApiResult IUnitApi.OpenCookingList(CallContext ctx, int trigger) =>
        OnSubject(ctx, "Unit.OpenCookingList", (p, _) => { Skills.ProduceMix.CookingList(p, _world.Data, trigger, Skills.SkillIds.AM_PHARMACY, 1, 1); return ApiResult.Success; });

    ApiResult IUnitApi.OpenProduceList(CallContext ctx, int trigger) =>
        OnSubject(ctx, "Unit.OpenProduceList", (p, _) => { Skills.ProduceMix.SendList(p, _world.Data, -1, trigger); return ApiResult.Success; });

    ApiResult IUnitApi.OpenRuneList(CallContext ctx, int bonus) =>
        OnSubject(ctx, "Unit.OpenRuneList", (p, _) => { Skills.RuneKnightSkills.MakeRune(p, _world.Data, bonus); return ApiResult.Success; });

    /// <summary>
    /// The GM command parser for script atcommand (set by the host: its chat commands): the caller, the subject's char
    /// id and the line; the answer is whether the command ran, and the reply lines go to the subject.
    /// </summary>
    public Func<Caller, int, string, Task<bool>>? AtCommandRunner { get; set; }

    ApiResult IUnitApi.RunAtCommand(CallContext ctx, string command)
    {
        if (Denied(ctx, "Unit.RunAtCommand")) return ResultCode.NotPermitted;
        if (AtCommandRunner is not { } run) return ResultCode.Unavailable;
        var task = Task.Run(() => run(ctx.Caller, ctx.Subject, command)); // off this actor: its awaits never come back to it
        // A map actor never waits (review I1): the command runs on its own and a failure is only logged by the host.
        if (task.IsCompleted || !MapActor.InAnyActor || MapActor.Current is { WaitsOnMaps: true })
            return task.GetAwaiter().GetResult() ? ApiResult.Success : ResultCode.NotFound;
        return ApiResult.Success;
    }

    ApiResult<bool> IUnitApi.AddBonusScript(CallContext ctx, string script, long durationMs, int flag, int type, int icon) =>
        OnSubject(ctx, "Unit.AddBonusScript", (p, map) =>
            ApiResult<bool>.Success(Core.Status.BonusScripts.Add(map, p, _world.Data, script, durationMs, icon, flag, type)), true);

    ApiResult IUnitApi.ShowScript(CallContext ctx, int unitId, TextBytes message, int target)
    {
        if (Denied(ctx, "Unit.ShowScript")) return ResultCode.NotPermitted;
        if (FindUnit(unitId) is not var (u, map)) return ResultCode.NotFound;
        if (target == ScriptUnits.SendSelf && u is not Units.Player) return ResultCode.InvalidArgument; // self can't be used for non-players objects
        return Apply(map, () => { if (u.Map == map) ScriptUnits.ShowScript(map, u, message.Bytes, target); return ApiResult.Success; });
    }

    // Ported from rathena src/map/script.cpp:24753-24826 (BUILDIN_FUNC(hateffect), has_hateffect) (commit 1c33058), GPL-3.0
    ApiResult IUnitApi.HatEffect(CallContext ctx, int unitId, int effect, bool enable)
    {
        if (Denied(ctx, "Unit.HatEffect")) return ResultCode.NotPermitted;
        if (!HatEffects.Valid(effect)) return ResultCode.InvalidArgument;
        if (unitId == 0)
        {
            if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
            // an equip script at login runs before the player is on a map: the list is kept for clif_spawn
            if (p.Map is not { } pmap) { HatEffects.Set(null, p, effect, enable); return ApiResult.Success; }
            return Apply(pmap, () => { HatEffects.Set(p.Map == pmap ? pmap : null, p, effect, enable); return ApiResult.Success; });
        }
        if (FindUnit(unitId) is not var (u, map)) return ResultCode.NotFound;
        return Apply(map, () => { HatEffects.Set(u.Map == map ? map : null, u, effect, enable); return ApiResult.Success; });
    }

    ApiResult<bool> IUnitApi.HasHatEffect(CallContext ctx, int unitId, int effect)
    {
        if (Denied(ctx, "Unit.HasHatEffect")) return ResultCode.NotPermitted;
        if (!HatEffects.Valid(effect)) return ResultCode.InvalidArgument;
        Units.Unit? u = unitId == 0 ? Subject(ctx) : FindUnit(unitId)?.Unit;
        if (u is null) return unitId == 0 ? ResultCode.NoSubject : ResultCode.NotFound;
        return ApiResult<bool>.Success(u.HatEffects.Contains(effect));
    }

    ApiResult<int> IUnitApi.StatusUp(CallContext ctx, int type, int amount, bool spend) =>
        OnSubject(ctx, "Unit.StatusUp", (p, _) =>
        {
            var data = _world.Data;
            if (Core.Status.ScriptStats.IsTrait(type))
                return ApiResult<int>.Success(spend
                    ? Core.Status.ScriptStats.TraitStatusUp(p, data, type, amount) ? Core.Status.ScriptStats.GetTrait(p.Character, type) : 0
                    : Core.Status.ScriptStats.TraitStatusUp2(p, data, type, amount));
            return ApiResult<int>.Success(spend
                ? Core.Status.StatPoints.Raise(p, data, type, amount) ? Core.Status.StatPoints.Get(p.Character, type) : 0
                : Core.Status.ScriptStats.StatusUp2(p, data, type, amount));
        }, -1);

    ApiResult<int> IUnitApi.NeededStatusPoints(CallContext ctx, int type, int amount)
    {
        if (Denied(ctx, "Unit.NeededStatusPoints")) return ResultCode.NotPermitted;
        if (SubjectOrCalculating(ctx) is not { } p) return ResultCode.NoSubject;
        // scalars (review I1)
        return ApiResult<int>.Success(Core.Status.ScriptStats.IsTrait(type)
            ? Core.Status.ScriptStats.NeedTraitPoints(p, _world.Data, type, amount)
            : type is >= Sp.Str and <= Sp.Luk ? Core.Status.StatPoints.NeedPoints(p, _world.Data, type, amount) : 0);
    }

    ApiResult IUnitApi.RecalculateStatus(CallContext ctx) =>
        OnSubject(ctx, "Unit.RecalculateStatus", (p, _) =>
        {
            Core.Status.StatusNotify.Recalc(p, _world.Data);
            return ApiResult.Success;
        });

    ApiResult<int> IUnitApi.ClearBonusScripts(CallContext ctx, bool withPermanent) =>
        OnSubject(ctx, "Unit.ClearBonusScripts", (p, map) => ApiResult<int>.Success(Core.Status.BonusScripts.Clear(map, p, _world.Data,
            withPermanent ? Core.Status.BonusScripts.BsfPermanent : Core.Status.BonusScripts.BsfRemAll)), -1);

    ApiResult<int> IUnitApi.SkillId(CallContext ctx, string skill)
    {
        if (Denied(ctx, "Unit.SkillId")) return ResultCode.NotPermitted;
        var id = SkillIdOf(skill);
        return ApiResult<int>.Success(_world.Data.Skills.Get(id) is null ? 0 : id);
    }

    ApiResult<int> IUnitApi.CheckSkill(CallContext ctx, string skill)
    {
        if (Denied(ctx, "Unit.CheckSkill")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var id = SkillIdOf(skill);
        if (id <= 0) return ApiResult<int>.Success(0);
        return OnMapSync(p, () => ApiResult<int>.Success(p.Skills.GetValueOrDefault(id))); // pc_checkskill
    }

    /// <summary>The flags setbattleflag reloads the monster data for (script.cpp:17024-17033).</summary>
    private static readonly HashSet<string> ExpDropFlags = new(StringComparer.OrdinalIgnoreCase)
    {
        "base_exp_rate", "job_exp_rate", "mvp_exp_rate", "quest_exp_rate", "heal_exp", "resurrection_exp",
        "item_rate_common", "item_rate_common_boss", "item_rate_common_mvp", "item_drop_common_min", "item_drop_common_max",
        "item_rate_heal", "item_rate_heal_boss", "item_rate_heal_mvp", "item_rate_heal_min", "item_rate_heal_max",
        "item_rate_use", "item_rate_use_boss", "item_rate_use_mvp", "item_rate_use_min", "item_rate_use_max",
        "item_rate_equip", "item_rate_equip_boss", "item_rate_equip_mvp", "item_rate_equip_min", "item_rate_equip_max",
        "item_rate_card", "item_rate_card_boss", "item_rate_card_mvp", "item_rate_card_min", "item_rate_card_max",
        "item_rate_mvp", "item_rate_mvp_min", "item_rate_mvp_max", "item_rate_mvp_mode",
        "item_rate_treasure", "item_rate_treasure_min", "item_rate_treasure_max",
        "item_logarithmic_drops", "drop_rate0item", "drop_rateincrease",
    };

    ApiResult IUnitApi.SetBattleFlag(CallContext ctx, string name, string value, bool reload)
    {
        if (Denied(ctx, "Unit.SetBattleFlag")) return ResultCode.NotPermitted;
        if (!_world.Data.Battle.Set(name, value)) return ResultCode.NotFound;
        if (name.Equals("monster_ai", StringComparison.OrdinalIgnoreCase)) // 0x20: the hard timer runs on maps without players
            foreach (var m in _world.LoadedMaps) Units.MobAi.Wake(m);
        // Only attempt to reload monster data if told to; only certain flags require a reload (mob_reload)
        if (reload && ExpDropFlags.Contains(name)) _world.Data.Mobs.ReloadRates(_world.Data.Battle);
        return ApiResult.Success;
    }
}
