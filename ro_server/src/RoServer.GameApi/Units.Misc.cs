namespace RoServer.GameApi;

/// <summary>
/// One getinventorylist row (rathena struct item plus pc_can_trade_item). Expire is the unix time the rental ends, 0 for
/// none; Options are the five random option slots (id, value, param).
/// </summary>
public sealed record InventoryRow(int Index, int ItemId, int Amount, int Equip, int Refine, bool Identify, int Attribute,
    IReadOnlyList<int> Cards, long Expire, int Bound, int EnchantGrade, IReadOnlyList<RandomOptionValue> Options, bool Tradable,
    bool Favorite);

/// <summary>A unit as getunittype and rid2name see it: Type is the BL_* value (BL_PC 0x1 .. BL_ELEM 0x200), Name its name.</summary>
public sealed record UnitIdentity(int Type, string Name);

/// <summary>
/// The last script commands of the Unit group: stylist and look, merge window, skill effects, area monster skills,
/// reputation, options, level / stat resets, mercenary guild faith, broken items, the bank window, free cells,
/// homunculus morph / mutate, exact item counts and the inventory list.
/// </summary>
public partial interface IUnitApi
{
    /// <summary>openstylist: the stylist window (clif_ui_open OUT_UI_STYLIST). Unavailable with feature.stylist off.</summary>
    ApiResult OpenStylist(CallContext ctx);
    /// <summary>
    /// specialpopup: ZC_SPECIALPOPUP with the popup id to the subject (clif_specialpopup; the client shows it only after a
    /// map change). (0.47)
    /// </summary>
    ApiResult SpecialPopup(CallContext ctx, int popupId);
    /// <summary>setlook: pc_changelook (LOOK_* type, value; stored on the character). InvalidArgument for a type outside LOOK_BASE..LOOK_BODY2.</summary>
    ApiResult SetLook(CallContext ctx, int type, int value);
    /// <summary>
    /// changebase: shows the subject as another class (sd->vd.look[LOOK_BASE]) without changing its job, until a job change,
    /// an undisguise, @hide off or the end of the flying sprite sets the view back. Nothing while disguised, for the view
    /// it already has, or for JOB_WEDDING without wedding_modifydisplay or on a baby class. (0.54)
    /// </summary>
    ApiResult ChangeBase(CallContext ctx, int viewClass);
    /// <summary>getlook: the subject's LOOK_* value; -1 for an unknown type.</summary>
    ApiResult<int> GetLook(CallContext ctx, int type);
    /// <summary>mergeitem: clif_merge_item_open; value = stacks offered (fewer than 2: msg 2183 instead of the window).</summary>
    ApiResult<int> OpenMergeItem(CallContext ctx);
    /// <summary>
    /// skilleffect / npcskilleffect: the skill's animation on the unit (0: the subject) as its cast type shows it.
    /// InvalidArgument for an unknown skill (a name such as "AL_HEAL" or a number), NotFound for no such unit.
    /// </summary>
    ApiResult SkillEffect(CallContext ctx, int unitId, string skill, int level);
    /// <summary>
    /// areamobuseskill: monsters of mob (id or AegisName) within range of (x, y) cast the skill (level capped at
    /// mob_max_skilllvl) on target 0 themselves, 1 their target, 2 their master, else a random enemy in range, and show
    /// emotion. NotFound for an unknown map, InvalidArgument for an unknown monster or skill. Value = monsters that
    /// cast (-1 when posted to another map).
    /// </summary>
    ApiResult<int> AreaMobUseSkill(CallContext ctx, string map, int x, int y, int range, string mob, string skill, int level,
        int casttime, bool cancel, int emotion, int target);
    /// <summary>get_reputation_points: the subject's points of the type, capped to its range. NotFound for an unknown type.</summary>
    ApiResult<long> ReputationPoints(CallContext ctx, long type);
    /// <summary>add_reputation_points: adds (capped), stores and shows ZC_REPUTE_INFO. NotFound for an unknown type. Value = new points.</summary>
    ApiResult<long> AddReputationPoints(CallContext ctx, long type, long points);
    /// <summary>
    /// setoption: flag null with option 0 removes OPTION_FALCON|OPTION_RIDING; flag != 0 adds (OPTION_WEDDING only with
    /// wedding_modifydisplay), 0 removes (pc_setoption).
    /// </summary>
    ApiResult SetOption(CallContext ctx, int option, int? flag);
    /// <summary>resetlvl: pc_resetlvl type 1 (all back to novice level 1), 2 (levels), 3 (base level), 4 (job level).</summary>
    ApiResult ResetLevel(CallContext ctx, int type);
    /// <summary>resetstatus: pc_resetstate, stats back to 1 with the points returned.</summary>
    ApiResult ResetStats(CallContext ctx);
    /// <summary>getunittype / rid2name: the unit's BL_* type and name. NotFound for no such unit.</summary>
    ApiResult<UnitIdentity> Identify(CallContext ctx, int unitId);
    /// <summary>message: clif_displaymessage of text to the online player named name. NotFound when nobody has that name.</summary>
    ApiResult DisplayMessage(CallContext ctx, string name, string text);
    /// <summary>mercenary_get_faith: the subject's faith with guild 0 (archer), 1 (spear) or 2 (sword); 0 otherwise.</summary>
    ApiResult<int> MercenaryFaith(CallContext ctx, int guild);
    /// <summary>mercenary_set_faith: adds value (capped to 0..INT_MAX). InvalidArgument for an unknown guild.</summary>
    ApiResult AddMercenaryFaith(CallContext ctx, int guild, int value);
    /// <summary>getbrokenid: the item id of the num-th broken item (1-based); 0 for none.</summary>
    ApiResult<int> BrokenItem(CallContext ctx, int num);
    /// <summary>repair: repairs the num-th broken item (1-based). NotFound when there is none.</summary>
    ApiResult Repair(CallContext ctx, int num);
    /// <summary>repairall: repairs every broken item. Value = items repaired (-1 when posted to another map).</summary>
    ApiResult<int> RepairAll(CallContext ctx);
    /// <summary>openbank: the bank window. Unavailable with feature.banking off.</summary>
    ApiResult OpenBank(CallContext ctx);
    /// <summary>
    /// getfreecell: map_search_freecell on map ("this": the subject's) around (x, y) with flag&amp;1, else around the
    /// subject, within rx / ry (-1: the whole map). Value = the cell, or the center when none is free. NotFound for an
    /// unknown map.
    /// </summary>
    ApiResult<MapPosition> FreeCell(CallContext ctx, string map, int x, int y, int rx, int ry, int flag);
    /// <summary>morphembryo: a level 99 evolved homunculus becomes a Strange Embryo. Value = it did.</summary>
    ApiResult<bool> MorphEmbryo(CallContext ctx);
    /// <summary>hommutate: a morphed homunculus with a Strange Embryo mutates to homunId (0: random S class). Value = it did.</summary>
    ApiResult<bool> MutateHomunculus(CallContext ctx, int homunId);
    /// <summary>countitem2: stacks of the item without an expiry that match every attribute. NotFound for an unknown item.</summary>
    ApiResult<int> CountItemExact(CallContext ctx, int itemId, ItemDetails details);
    /// <summary>
    /// delitem2: deletes amount of the item matching every attribute (unequipped stacks first). NotEnoughItems leaves
    /// the inventory unchanged; NotFound for an unknown item.
    /// </summary>
    ApiResult DeleteItemExact(CallContext ctx, int itemId, int amount, ItemDetails details);
    /// <summary>getinventorylist: the subject's stacks in inventory order.</summary>
    ApiResult<IReadOnlyList<InventoryRow>> InventoryList(CallContext ctx);
    /// <summary>geteleminfo: the elemental of an online character; NotFound when offline or without one.</summary>
    ApiResult<ElementalInfo> GetElemental(CallContext ctx, int charId);
    /// <summary>cooking: clif_cooking_list(sd, trigger, AM_PHARMACY, 1, 1), the dishes the subject can cook with that kit.</summary>
    ApiResult OpenCookingList(CallContext ctx, int trigger);
    /// <summary>produce: clif_skill_produce_mix_list(sd, -1, trigger), the list of items the subject can make with that trigger.</summary>
    ApiResult OpenProduceList(CallContext ctx, int trigger);
    /// <summary>makerune: clif_skill_produce_mix_list(sd, RK_RUNEMASTERY, 24), the runes the subject can make; bonus is the % success bonus (sd->itemid).</summary>
    ApiResult OpenRuneList(CallContext ctx, int bonus);
    /// <summary>
    /// atcommand / charcommand: is_atcommand type 0 for the subject (a script bypasses the group's command list).
    /// Unavailable when the server has no command runner; NotFound when the command failed or is unknown.
    /// </summary>
    ApiResult RunAtCommand(CallContext ctx, string command);
    /// <summary>
    /// bonus_script: the script runs with every status calculation of the subject for durationMs (flag BSF_*, type 0
    /// none / 1 buff / 2 debuff, icon EFST_* or -1). Value = added (false: the same script runs already, or only its
    /// time was extended with BSF_FORCE_REPLACE; -1 posted counts as added).
    /// </summary>
    ApiResult<bool> AddBonusScript(CallContext ctx, string script, long durationMs, int flag, int type, int icon);
    /// <summary>recalculatestat: status_calc_pc(sd, SCO_FORCE), for bonus scripts whose variables have changed.</summary>
    ApiResult RecalculateStatus(CallContext ctx);
    /// <summary>
    /// showscript: ZC_SHOWSCRIPT over the unit (a player, NPC, monster ...) to target (send_target: 1 same map,
    /// 2 area, 3 area without the unit, 24 the player itself; others as area). SELF on a non-player: InvalidArgument.
    /// </summary>
    ApiResult ShowScript(CallContext ctx, int unitId, TextBytes message, int target);
    /// <summary>
    /// hateffect: turns the HAT_EF_* equipment effect on or off on the unit (unitId 0: the subject player); a change goes
    /// to the area as ZC_EQUIPMENT_EFFECT unless the player has not loaded a map yet, and whoever sees the unit later gets
    /// the whole list. InvalidArgument outside 1 .. HAT_EF_MAX - 1, NotFound when there is no such unit (0.57).
    /// </summary>
    ApiResult HatEffect(CallContext ctx, int unitId, int effect, bool enable);
    /// <summary>has_hateffect: the effect is on for the unit (unitId 0: the subject player); InvalidArgument / NotFound as HatEffect (0.57).</summary>
    ApiResult<bool> HasHatEffect(CallContext ctx, int unitId, int effect);
    /// <summary>
    /// statusup / traitstatusup (spend: status or trait points, as the client's raise) and statusup2 /
    /// traitstatusup2 (not spend: the stat changes by amount, capped). type SP_STR..SP_LUK or SP_POW..SP_CRT.
    /// Value = the new stat (0 when refused; -1 when posted).
    /// </summary>
    ApiResult<int> StatusUp(CallContext ctx, int type, int amount, bool spend);
    /// <summary>needed_status_point / needed_trait_point: the points needed to change the stat by amount.</summary>
    ApiResult<int> NeededStatusPoints(CallContext ctx, int type, int amount);
    /// <summary>bonus_script_clear: removes the subject's bonus_script entries, the permanent ones too with withPermanent. Value = removed (-1 posted).</summary>
    ApiResult<int> ClearBonusScripts(CallContext ctx, bool withPermanent);
    /// <summary>getskilllv in an NPC script (pc_checkskill): the subject's level of the skill (id or name), learned or not in its tree.</summary>
    ApiResult<int> CheckSkill(CallContext ctx, string skill);
    /// <summary>skill_name2id (or a number as text): the skill's id, 0 when the skill db does not have it.</summary>
    ApiResult<int> SkillId(CallContext ctx, string skill);
    /// <summary>setbattleflag: battle_set_value; NotFound for a setting the configuration does not have.</summary>
    ApiResult SetBattleFlag(CallContext ctx, string name, string value, bool reload = false);
}
