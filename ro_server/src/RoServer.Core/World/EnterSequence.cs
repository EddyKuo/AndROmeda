// What a player is sent when entering a map, in rathena's order:
// pc_authok -> clif_authok (before CZ_NOTIFY_ACTORINIT) and clif_parse_LoadEndAck
// (upstream/rathena/src/map/clif.cpp:10747-11183; order recorded in
// ro_server/tests/golden/rathena-login-tester.jsonl; research notes in
// docs/5-research/54-csharp-port/542-protocol-scope.md §5).
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.World;

/// <summary>rathena _sp ids (upstream/rathena/src/map/map.hpp:498-536).</summary>
public static class Sp
{
    public const ushort Speed = 0, BaseExp = 1, JobExp = 2, Karma = 3, Manner = 4, Hp = 5, MaxHp = 6, Sp_ = 7, MaxSp = 8,
        StatusPoint = 9, BaseLevel = 11, SkillPoint = 12, Str = 13, Agi = 14, Vit = 15, Int = 16, Dex = 17, Luk = 18,
        Class = 19, Zeny = 20, Sex = 21, NextBaseExp = 22, NextJobExp = 23, Weight = 24, MaxWeight = 25,
        UStr = 32, UAgi = 33, UVit = 34, UInt = 35, UDex = 36, ULuk = 37,
        Atk1 = 41, Atk2 = 42, Matk1 = 43, Matk2 = 44, Def1 = 45, Def2 = 46, Mdef1 = 47, Mdef2 = 48,
        Hit = 49, Flee1 = 50, Flee2 = 51, Critical = 52, Aspd = 53, JobLevel = 55;
}

public static class EnterSequence
{
    /// <summary>Sent on CZ_ENTER2 once the ticket is good (clif_parse_WantToConnection + pc_authok).</summary>
    /// <param name="data">For the login messages of pc_authok (version and MOTD); null sends none (unit tests).</param>
    public static void Authok(Player p, long now, GameData? data = null)
    {
        if (data is not null) KeepHideOnlyWithTheCommand(p, data);
        // clif_authok sends sd->ud.dir, still 0 from unit_dataset at login: the saved body_direction is only applied
        // in clif_parse_LoadEndAck, and only with spawn_direction (clif.cpp:10985-10986; LoadEndDirection).
        p.Dir = Dir.North;
        p.Send(new ZcAid { Aid = (uint)p.AccountId });
        PlayerIdle.Set(p, PlayerIdle.Now(p)); // pc_authok: sd->idletime = last_tick (pc.cpp:2150)
        Items.AutoLoot.Login(p, data?.Battle ?? (p.Map ?? p.PendingMap)?.Data?.Battle); // pc_authok: item_auto_get (pc.cpp:2158-2159)
        p.Send(Items.InventoryExpansion.Info(p)); // clif_inventory_expansion_info (pc.cpp:2238)
        p.Send(new ZcAcceptEnter { StartTime = (uint)now, PosDir = new Pos((ushort)p.X, (ushort)p.Y, (byte)p.Dir), XSize = 5, YSize = 5, Font = (ushort)p.Character.Font });
        // clif_friendslist_send (pc_authok): the list, then which friends are online
        if ((p.Map ?? p.PendingMap)?.Social is { } social) social.Friends.SendList(p);
        else p.Send(new ZcFriendsList());
        if (data is not null) LoginMessages(p, data); // !changing_mapservers (pc.cpp:2257-2268)
        p.Send(new ZcNpcackMapmove { MapName = Encoding.ASCII.GetBytes((p.PendingMap?.ClientName ?? p.Character.LastMap) + ".gat"), X = (ushort)p.X, Y = (ushort)p.Y });
    }

    /// <summary>
    /// pc_authok (pc.cpp:2180-2182): a character saved hidden (OPTION_INVISIBLE from @hide) comes back visible when its
    /// group may not use @hide (conf/groups.yml, pc_can_use_command by name), e.g. after the account left the GM group.
    /// </summary>
    // Ported from rathena src/map/pc.cpp:2180-2182 (commit 1c33058), GPL-3.0
    public static void KeepHideOnlyWithTheCommand(Player p, GameData data)
    {
        if ((p.Character.Option & UnitOption.OptionInvisible) != 0 && !data.Groups.CanUseCommand(p.GroupId, "hide", charCommand: false))
            p.Character.Option &= ~UnitOption.OptionInvisible;
    }

    /// <summary>
    /// pc_authok (pc.cpp:2257-2268): display_version -> pc_show_version (pc.cpp:14987-15001), then the MOTD, one
    /// clif_displaymessage each (motd_type 0) or clif_messagecolor light green (motd_type 1).
    /// </summary>
    public static void LoginMessages(Player p, GameData data)
    {
        // get_svn_revision / get_git_hash are rathena's build stamps; ro_server has neither, so it is the
        // "unknown version" branch: msg_txt(1296) "Cannot determine SVN/Git version."
        if (data.Battle.Get("display_version", 1) == 1) DisplayMessage(p, data.Msg(1296));
        foreach (var line in data.Reputation.Motd)
        {
            if (data.Battle.Get("motd_type", 0) != 0)
                p.Send(new ZcNpcChat { Gid = (uint)p.Id, Color = GameConstants.ColorLightGreen, Message = Encoding.Latin1.GetBytes(line) }); // clif_messagecolor SELF, color_table[COLOR_LIGHT_GREEN]
            else DisplayMessage(p, line);
        }
    }

    /// <summary>clif_displaymessage: ZC_NOTIFY_PLAYERCHAT with the text.</summary>
    public static void DisplayMessage(Player p, string text) => p.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes(text) });

    /// <summary>
    /// What reaches the client between pc_authok and CZ_NOTIFY_ACTORINIT once the char server has answered
    /// (pc_reg_received, pc.cpp:2354-2514): the inventory arrives -> status_calc_pc(SCO_FIRST|SCO_FORCE) and
    /// status_calc_weight(CALCWT_ITEM|CALCWT_MAXBONUS) (intif.cpp:3505-3506). The mail inbox, achievements and
    /// clif_weight_limit follow from their own char server answers (callers: RoServer.Host MapServer.OnEnter).
    /// </summary>
    public static void InventoryReceived(Player p, GameData data)
    {
        PartyBoundCheck(p, data);
        ViewData.Reset(p); // status_set_viewdata(sd, sd->status.class_) after the party bound check (intif.cpp:3498-3499)
        var bWeight = p.Status.Weight; // pc_setnewpc's 0, less the party-bound items just deleted
        Items.EquipScripts.RunAtLogin(p, data); // status_calc_pc SCO_FIRST: the equip scripts (status.cpp:3918-3924, 4124-4128)
        var st = Status.StatusNotify.Recalc(p, data, first: true);
        // status_calc_weight(CALCWT_ITEM|CALCWT_MAXBONUS): b_weight != sd->weight -> clif_updatestatus(SP_WEIGHT), which
        // runs pc_updateweightstatus first (status.cpp:3692-3693, clif.cpp:3638-3640)
        if (st.Weight != bWeight) Status.WeightStatus.Par(p, data);
    }

    /// <summary>
    /// The party bound item check of intif_parse_StorageReceived TABLE_INVENTORY (src/map/intif.cpp:3489-3496, commit
    /// 1c33058, GPL-3.0; local batch 31): with no party (it was deleted while the character was offline, or the char
    /// left it then), every BOUND_PARTY stack goes with pc_delitem(sd, i, amount, 4, 1, LOG_TYPE_OTHER), before
    /// status_calc_pc. Type 4 still sends ZC_DELETE_ITEM_FROM_BODY and the weight, but an equipped stack comes off without
    /// a status calculation (pc_unequipitem flag 2): nothing was calculated yet, so it is just taken off here. The weight
    /// is still pc_setnewpc's 0 at this point, so the weight sent goes below 0 as in rAthena; status_calc_weight right
    /// after sends the real one.
    /// </summary>
    internal static void PartyBoundCheck(Player p, GameData data)
    {
        if ((p.Character.PartyId ?? 0) != 0) return;
        foreach (var it in p.Inventory.Where(i => i.NameId > 0 && i.Amount > 0 && i.Bound == Social.PartyService.BoundParty)
                     .OrderBy(i => i.Index).ToList())
        {
            var amount = it.Amount;
            p.Status.Weight -= (data.Items.Get(it.NameId)?.Weight ?? 0) * amount;
            it.Equip = 0;
            p.Inventory.Remove(it);
            p.Send(new ZcDeleteItemFromBody { DeleteType = 1, Index = (ushort)(it.Index + 2), Count = (short)amount });
            // clif_updatestatus(SP_WEIGHT): pc_updateweightstatus with max_weight still 0 sets regen.state.overweight, but
            // battle_status.hp is 0 too, so no status starts (live batch 36: no icon here)
            Status.WeightStatus.Update(p, data, noHp: true);
            Par(p, Sp.Weight, p.Status.Weight);
        }
    }

    /// <summary>
    /// clif_parse_LoadEndAck with battle_config.spawn_direction (default 0, battle.cpp:8744): on a fresh login
    /// unit_setdir(sd, body_direction) (clif.cpp:10985-10986), and at the end clif_changed_dir(*sd, SELF) when
    /// alive (clif.cpp:11157-11158).
    /// </summary>
    public static void LoadEndDirection(Player p, GameData data, bool connectNew)
    {
        if (data.Battle.Get("spawn_direction", 0) == 0) return;
        if (connectNew) p.Dir = (Dir)Math.Clamp(p.Character.BodyDirection, (short)0, (short)7);
        if (!p.IsDead) p.Send(new ZcChangeDirection { SrcId = (uint)p.Id, HeadDir = (ushort)p.HeadDir, Dir = (byte)p.Dir });
    }

    /// <summary>pc_scdata_received -> clif_weight_limit (pc.cpp:14791-14794, clif.cpp:22038-22049): natural_heal_weight_rate.</summary>
    public static void WeightLimit(Player p, GameData data) =>
        p.Send(new ZcOverweightPercent { Percent = (uint)data.Battle.Get("natural_heal_weight_rate", 70) }); // RENEWAL default 70 (battle.cpp:8391)

    /// <summary>
    /// The sd->state.changemap part of clif_parse_LoadEndAck up to the reputation (clif.cpp:11014-11041):
    /// clif_partyinvitationstate (ZC_PARTY_CONFIG), clif_equipcheckbox (ZC_CONFIG_NOTIFY), clif_pet_autofeed_status,
    /// CONFIG_CALL, the homunculus autofeed, CONFIG_DISABLE_SHOWCOSTUMES (PACKETVER >= 20230419), clif_reputation_list.
    /// The caller runs it after the units around and the login event (npc_script_event NPCE_LOGIN, clif.cpp:10974-10976),
    /// so an OnPCLoginEvent's ZC_CLOSE_DIALOG comes before ZC_PARTY_CONFIG as in rathena (order46).
    /// </summary>
    public static void ChangeMapConfig(Player p, GameData data, Items.ICharVariables? vars = null)
    {
        p.Send(new ZcPartyConfig { DenyPartyInvites = (byte)(Social.SocialState.Of(p).DisablePartyInvite ? 1 : 0) }); // clif_partyinvitationstate
        p.Send(new ZcConfigNotify { Flag = (byte)(p.Character.ShowEquip ? 1 : 0) }); // clif_equipcheckbox
        Units.PetPort.SendAutofeedStatus(p, data, force: false); // clif_pet_autofeed_status(sd, false)
        // sd->status.disable_call (char column, set by CZ_CONFIG: World/PlayerConfiguration.cs). disable_showcostumes
        // has no column and CZ_CONFIG does not set it, so it stays 0 like a new rathena character.
        p.Send(new ZcConfig { ConfigType = ConfigCall, Enabled = (uint)(p.Character.DisableCall ? 1 : 0) });
        var feature = data.Battle.Get("feature.homunculus_autofeed", 1) != 0;
        if (data.Battle.Get("homunculus_autofeed_always", 1) != 0)
            p.Send(new ZcConfig { ConfigType = ConfigHomunculusAutofeed, Enabled = (uint)(p.Homun is { } hd && feature && hd.Autofeed ? 1 : 0) });
        else if (p.Homun is { Autofeed: true } && feature)
            p.Send(new ZcConfig { ConfigType = ConfigHomunculusAutofeed, Enabled = 1 });
        p.Send(new ZcConfig { ConfigType = ConfigDisableShowcostumes, Enabled = 0 });
        SendReputation(p, data, vars);
    }

    private const uint ConfigCall = 1, ConfigHomunculusAutofeed = 3, ConfigDisableShowcostumes = 5; // e_config_type (clif.hpp:719-726)

    /// <summary>
    /// clif_reputation_list (clif.cpp:24270-24293): every reputation type with pc_readreg2(variable), the
    /// permanent character variable; 0 when no variable store is connected (Core unit tests).
    /// </summary>
    public static void SendReputation(Player p, GameData data, Items.ICharVariables? vars = null) =>
        p.Send(new ZcReputeInfo
        {
            Success = 1,
            Reputes = data.Reputation.Entries.Select(e => new ZcReputeInfoSub { Type = (ulong)e.Id, Points = vars?.GetNum(p.CharId, e.Variable) ?? 0 }).ToList(),
        });

    /// <summary>clif_parse_LoadEndAck up to the changemap part. <paramref name="spawn"/> is the caller's map_addblock ..
    /// clif_getareachar (guild_send_memberinfoshort, pc_setinvincibletimer, MapInstance.Add): it runs after the map
    /// property and before the connect_new part (skill list, hotkeys, clif_initialstatus) or, on a map change, the
    /// stats the client "loses" (clif.cpp:10794-10847, 10903-11003). Without it the map adds the unit after this.</summary>
    public static void LoadEnd(Player p, GameData data, bool connectNew, bool changeMap = true, Action? spawn = null)
    {
        var items = data.Items;
        var c = p.Character;
        var st = p.Status = data.Status.Calc(p);
        c.MaxHp = st.MaxHp;
        c.MaxSp = st.MaxSp;
        c.Hp = Math.Clamp(c.Hp, 0, c.MaxHp);
        c.Sp = Math.Clamp(c.Sp, 0, c.MaxSp);
        var lookBefore = p.RefreshLook(data, p.PendingMap ?? p.Map);

        // clif_changelook(LOOK_WEAPON) -> ZC_SPRITE_CHANGE2 type 2 with weapon and shield. Its target is AREA (SELF under
        // OPTION_INVISIBLE): clif_send walks the cells around the player's position, so the players near the cell the
        // player is loading into get it too, before map_addblock / clif_spawn (clif.cpp:10773, 10807-10809, 4085-4105).
        // Then pc_set_costume_view (clif.cpp:10776): the headgears and robe that differ from the stored ones, the same way
        // (a costume shown again, a nocostume map, the stored look of an older ro_server).
        // Ported from rathena src/map/clif.cpp:4085-4105 and 10773-10776 (commit 1c33058), GPL-3.0
        void Look(int type, int val, int val2)
        {
            var look = new ZcSpriteChange2 { Aid = (uint)p.AccountId, Type = (byte)type, Val = (uint)val, Val2 = (uint)val2 };
            p.Send(look);
            if (!MapInstance.GmHidden(p) && (p.PendingMap ?? p.Map) is { } lookMap) lookMap.SendArea(p.X, p.Y, look, p);
        }
        Look(2, p.WeaponLook, p.ShieldLook);
        p.SendCostumeView(lookBefore, (type, val) => Look(type, val, 0));
        SendInventory(p, items);
        p.Send(new ZcSendSwapEquipitemInfo());
        Status.WeightStatus.Par(p, data); // clif_updatestatus(SP_WEIGHT): pc_updateweightstatus first (clif.cpp:10791-10792)
        Par(p, Sp.MaxWeight, st.MaxWeight);
        // clif_spawn (clif.cpp:10816) sends clif_sendbgemblem_area to AREA, the player included (clif.cpp:1721-1722,
        // 18558-18567), before the map properties; MapInstance.Add only reaches the others (live batch 41)
        if (!MapInstance.GmHidden(p) && (p.PendingMap ?? p.Map) is { World: { } bgWorld } bgMap && bgWorld.Battlegrounds.EmblemPacket(p, bgMap) is { } camp)
            p.Send(camp);
        p.Send(Battle.Pvp.EnterPacket(p)); // clif_map_property(sd, MAPPROPERTY_*, SELF): PvP / GvG / duel, USECART, SUNMOONSTAR_MIRACLE (Battle/Pvp.cs)
        if (connectNew) Skills.SkillTree.Calc(p, data); // pc_calc_skilltree (pc.cpp:1980) runs at pc_authok, long before
        // map_addblock, clif_spawn and clif_getareachar (clif.cpp:10807-10847) come before the connect_new part: the units
        // around reach the client ahead of the skill list at login and ahead of the stats on a warp (live batch 46)
        spawn?.Invoke();
        if (connectNew)
        {
            // clif_skillinfoblock (clif.cpp:10965)
            Skills.SkillTree.SendList(p, data);
            Skills.UnitSkill.LoadCooldowns(p, (p.PendingMap ?? p.Map)?.Now ?? 0); // chrif_skillcooldown_load
            SendHotkeys(p, 0);
            SendHotkeys(p, 1);
            LongPar(p, Sp.BaseExp, c.BaseExp);
            LongPar(p, Sp.NextBaseExp, Status.Experience.NextBaseExp(p, data));
            LongPar(p, Sp.JobExp, c.JobExp);
            LongPar(p, Sp.NextJobExp, Status.Experience.NextJobExp(p, data));
            Par(p, Sp.SkillPoint, c.SkillPoint);
            SendStatus(p, st, data);
            if ((p.PendingMap ?? p.Map) is { } nochatMap) Status.Manner.OnLogin(nochatMap, p); // clif.cpp:10927-10928: a negative manner mutes
        }
        else
        {
            // "For some reason the client "loses" these on warp/map-change." (clif.cpp:10990-11003): clif_updatestatus
            // SP_STR..SP_LUK and, RENEWAL, SP_POW..SP_CRT. HP, SP, levels and zeny are not sent again here: the client
            // got them at login (pc_reg_received / clif_initialstatus) and from every change since.
            SendCoupleStats(p, st);
            SendTraitStats(p);
        }
        if (!changeMap) return; // the rest only when the map changed (clif.cpp:11014-11017: sd->state.changemap)
        // clif.cpp:11084-11087: only here, so a GM warped on the same map stops counting (unit_remove_map took it off).
        // The map being loaded: LoadEnd runs before MapInstance.Add, so p.Map is not set yet (live batch 41: the GM
        // never counted and nobody got ZC_NOTIFY_HP_TO_GROUPM outside a party).
        if ((p.PendingMap ?? p.Map) is { } here && data.Groups.Loaded && p.HasPermission(data.Groups, PcPermission.ViewHpMeter) && !p.HpMeterVisible)
        {
            here.HpMeterVisible++;
            p.HpMeterVisible = true;
        }
        // clif_partyinvitationstate and clif_equipcheckbox open the changemap part after clif_getareachar and the login
        // event (clif.cpp:11014-11019): ChangeMapConfig (order46; before, they went here, ahead of the units around)
    }

    /// <summary>
    /// clif_updatestatus SP_HP with 0 HP: "On officials the HP never go below 1, even if you die" - 1, or half the max HP
    /// for the novice classes ((class_ &amp; MAPID_SECONDMASK) == MAPID_NOVICE).
    /// </summary>
    // Ported from rathena src/map/clif.cpp:3682-3690 (commit 1c33058), GPL-3.0
    public static int DeadHp(Player p)
    {
        var novice = p.Map?.Data?.Jobs.Get(p.Character.Class) is { } job && (job.MapId & JobDb.SecondMask) == 0;
        return novice ? p.Character.MaxHp / 2 : 1;
    }

    public static void Par(Player p, ushort id, int value)
    {
        p.Send(new ZcParChange { VarId = id, Count = id == Sp.Hp && value == 0 ? DeadHp(p) : value });
        // The login's first status calculation (InventoryReceived) runs before the player is on its map and off the
        // map queue: the party, battleground and HP meter updates need the map, and come with LoadEnd anyway.
        if (!p.OnMap) return;
        // clif_updatestatus: SP_HP -> clif_update_hp (party HP bars), SP_BASELEVEL -> the party's member level
        if (id is Sp.Hp or Sp.BaseLevel && p.Character.PartyId is > 0 && p.Map?.Social is { } social)
        {
            if (id == Sp.Hp) social.Parties.OnHpChanged(p);
            else social.Parties.OnBaseLevelChanged(p);
        }
        if (id == Sp.Hp && Battle.Battlegrounds.BgIdOf(p) != 0) p.Map?.World?.Battlegrounds.SendHp(p); // clif_update_hp: clif_bg_hp
        if (id == Sp.Hp) HpMeter(p);
    }

    /// <summary>
    /// clif_update_hp -> clif_hpmeter (clif.cpp:3510-3541): every player around (self included) whose group has
    /// view_hpmeter gets ZC_NOTIFY_HP_TO_GROUPM, but only while mapdata->hpmeter_visible counts someone (MapInstance.HpMeterVisible:
    /// raised in LoadEnd on a map change, lowered when the player leaves the map, clif.cpp:11084-11087, unit.cpp:3722-3725;
    /// so a GM warped on the same map stops counting until the next map change, as in rathena).
    /// Only with a loaded conf/groups.yml (an empty GameData grants every permission).
    /// </summary>
    /// <summary>
    /// clif_getareachar_pc (clif.cpp:5008-5013): a viewer who comes into sight of another player gets that player's HP
    /// (ZC_NOTIFY_HP_TO_GROUPM) when they are in the same party or the viewer's group has view_hpmeter. The battleground
    /// team case is sent by Battle/Battlegrounds.cs.
    /// </summary>
    // Ported from rathena src/map/clif.cpp:5008-5013 (commit 1c33058), GPL-3.0
    public static void HpMeterSeen(Player viewer, Unit other)
    {
        if (other is not Player dst || viewer.Map?.Data is not { } data) return;
        var party = viewer.Character.PartyId ?? 0;
        if ((party != 0 && dst.Character.PartyId == party)
            || (data.Groups.Loaded && viewer.HasPermission(data.Groups, PcPermission.ViewHpMeter)))
            viewer.Send(new ZcNotifyHpToGroupm { Aid = (uint)dst.AccountId, Hp = dst.Character.Hp, Maxhp = dst.Character.MaxHp });
    }

    private static void HpMeter(Player p)
    {
        // Not before the player is on the map (the login's first status calculation runs off the map queue, with
        // p.Map already set): nobody sees it yet, and map.InSight may only be read on the map's actor.
        if (!p.OnMap || p.Map is not { Data: { Groups.Loaded: true } data } map || !map.Actor.IsCurrent) return;
        if (map.HpMeterVisible == 0) return; // clif.cpp:3539: mapdata->hpmeter_visible
        ZcNotifyHpToGroupm? packet = null;
        foreach (var u in map.ForRange(p.X, p.Y, MapInstance.AreaSize)) // InSight without its own copy
            if (u is Player t && t.OnMap && t.HasPermission(data.Groups, PcPermission.ViewHpMeter))
                t.Send(packet ??= new ZcNotifyHpToGroupm { Aid = (uint)p.AccountId, Hp = p.Character.Hp, Maxhp = p.Character.MaxHp });
    }
    public static void LongPar(Player p, ushort id, long value) => p.Send(new ZcLonglongparChange { VarId = id, Amount = value });

    /// <summary>clif_initialstatus (clif.cpp:4122-4198): ZC_STATUS, then clif_updatestatus for each stat, range and ASPD.</summary>
    /// <remarks>standardX = pc_need_status_point(sd, SP_X, 1) (clif.cpp:4129-4139): 0 once the job max is
    /// reached. Without <paramref name="data"/> (unit tests) the plain cost is sent.</remarks>
    public static void SendStatus(Player p, StatusData st, GameData? data = null)
    {
        var c = p.Character;
        byte Need(int sp, int value) =>
            (byte)(data is null ? StatusCalcPort.RaiseCost(value) : Status.StatPoints.NeedPoints(p, data, sp, 1));
        p.Send(new ZcStatus
        {
            Point = (ushort)Math.Min(c.StatusPoint, short.MaxValue),
            Str = (byte)Math.Min((int)c.Str, 255), StandardStr = Need(Sp.Str, c.Str),
            Agi = (byte)Math.Min((int)c.Agi, 255), StandardAgi = Need(Sp.Agi, c.Agi),
            Vit = (byte)Math.Min((int)c.Vit, 255), StandardVit = Need(Sp.Vit, c.Vit),
            Int = (byte)Math.Min((int)c.Int, 255), StandardInt = Need(Sp.Int, c.Int),
            Dex = (byte)Math.Min((int)c.Dex, 255), StandardDex = Need(Sp.Dex, c.Dex),
            Luk = (byte)Math.Min((int)c.Luk, 255), StandardLuk = Need(Sp.Luk, c.Luk),
            AttPower = (short)st.LeftAtk, RefiningPower = (short)st.RightAtk,
            MaxMattPower = (short)st.RightMatk, MinMattPower = (short)st.LeftMatk,
            ItemdefPower = (short)st.Def2, PlusdefPower = (short)st.Def,
            MdefPower = (short)st.Mdef2, PlusmdefPower = (short)st.Mdef,
            HitSuccessValue = (short)st.Hit, AvoidSuccessValue = (short)st.Flee,
            PlusAvoidSuccessValue = (short)(st.Flee2 / 10), CriticalSuccessValue = (short)(st.Cri / 10),
            Aspd = (short)st.Amotion, PlusAspd = 0,
        });
        SendCoupleStats(p, st);
        p.Send(new ZcAttackRange { CurrentAttRange = (short)st.Rhw.Range });
        Par(p, Sp.Aspd, st.Amotion);
        // RENEWAL: trait stats (clif.cpp:4175-4196), and what the next point of each costs. With 0 the client takes a trait
        // for full: until 2026-12-26 nobody of a 4th job could spend trait points after a new login.
        var c2 = p.Character;
        SendTraitStats(p);
        int[] derived = [st.Patk, st.Smatk, st.Res, st.Mres, st.Hplus, st.Crate, c2.TraitPoint, c2.Ap, c2.MaxAp];
        for (var i = 0; i < derived.Length; i++) Par(p, (ushort)(225 + i), derived[i]);
        for (var sp = ScriptStats.Pow; sp <= ScriptStats.Crt; sp++)
            p.Send(new ZcStatusChange
            {
                StatusId = (ushort)(ScriptStats.UPow + sp - ScriptStats.Pow),
                Value = (byte)(data is null ? 0 : ScriptStats.NeedTraitPoints(p, data, sp, 1)),
            });
    }

    /// <summary>
    /// clif_updatestatus SP_POW..SP_CRT (RENEWAL, clif.cpp:3814-3832): ZC_COUPLESTATUS 219-224 with the base trait stat and
    /// battle_status minus it. Until live batch 27 the bonus was always 0; rathena sent POW +1 for a Dragon Knight at job
    /// level 1 (the job bonus).
    /// </summary>
    public static void SendTraitStats(Player p)
    {
        for (var sp = ScriptStats.Pow; sp <= ScriptStats.Crt; sp++) SendTraitStat(p, sp);
    }

    /// <summary>clif_updatestatus for one of SP_POW..SP_CRT.</summary>
    public static void SendTraitStat(Player p, int sp)
    {
        var c = p.Character;
        var st = p.Status;
        var (b, total) = sp switch
        {
            ScriptStats.Pow => (c.Pow, st.Pow), 220 => (c.Sta, st.Sta), 221 => (c.Wis, st.Wis),
            222 => (c.Spl, st.Spl), 223 => (c.Con, st.Con), _ => (c.Crt, st.Crt),
        };
        p.Send(new ZcCouplestatus { StatusType = (uint)sp, DefaultStatus = b, PlusStatus = total - b });
    }

    /// <summary>clif_updatestatus SP_STR..SP_LUK: ZC_COUPLESTATUS base and bonus (clif.cpp:3780-3797).</summary>
    public static void SendCoupleStats(Player p, StatusData st)
    {
        var c = p.Character;
        (ushort Id, int Base, int Total)[] stats =
        [
            (Sp.Str, c.Str, st.Str), (Sp.Agi, c.Agi, st.Agi), (Sp.Vit, c.Vit, st.Vit),
            (Sp.Int, c.Int, st.Int), (Sp.Dex, c.Dex, st.Dex), (Sp.Luk, c.Luk, st.Luk),
        ];
        foreach (var (id, b, total) in stats)
            p.Send(new ZcCouplestatus { StatusType = id, DefaultStatus = b, PlusStatus = total - b });
    }

    /// <summary>clif_inventorylist (clif.cpp:3061-3150): start, normal items, equipment, end.</summary>
    public static void SendInventory(Player p, ItemDb items)
    {
        p.Send(new ZcInventoryStart { InvType = 0, InvName = [] });
        var normal = new List<NormalitemInfo>();
        var equip = new List<EquipitemInfo>();
        foreach (var it in p.Inventory)
        {
            var d = items.Get(it.NameId);
            if (d is null) continue;
            var slot = new Equipslotinfo { Card0 = (uint)it.Cards[0], Card1 = (uint)it.Cards[1], Card2 = (uint)it.Cards[2], Card3 = (uint)it.Cards[3] };
            if (!Items.InventoryOps.IsStackable(d)) // clif_inventorylist (clif.cpp:3082): ammo goes in the normal list
                equip.Add(new EquipitemInfo
                {
                    Index = (short)(it.Index + 2), Itid = (uint)it.NameId, Type = (byte)d.ClientType, Location = (uint)d.Locations,
                    WearState = it.Equip, Slot = slot, HireExpireDate = 0, BindOnEquipType = (ushort)(it.Bound != 0 ? 2 : d.BindOnEquip ? 1 : 0),
                    WItemSpriteNumber = (ushort)((d.Locations & EquipPos.Visible) != 0 ? d.View : 0),
                    OptionCount = (byte)it.Options.Length,
                    OptionData = Enumerable.Range(0, 5).Select(k => k < it.Options.Length
                        ? new ItemOptions { Index = it.Options[k].Id, Value = it.Options[k].Value, Param = it.Options[k].Param }
                        : new ItemOptions()).ToArray(),
                    RefiningLevel = it.Refine, Grade = it.EnchantGrade,
                    Flag = (byte)((it.Identify ? 1 : 0) | (it.Attribute != 0 ? 2 : 0) | (it.Favorite ? 4 : 0)),
                });
            else
                normal.Add(new NormalitemInfo
                {
                    Index = (short)(it.Index + 2), Itid = (uint)it.NameId, Type = (byte)d.ClientType, Count = (short)it.Amount,
                    WearState = (uint)d.Locations, Slot = slot, HireExpireDate = 0,
                    Flag = (byte)((it.Identify ? 1 : 0) | (it.Favorite ? 2 : 0)),
                });
        }
        if (normal.Count > 0) p.Send(new ZcInventoryItemlistNormal { InvType = 0, Items = normal });
        // clif_inventorylist (clif.cpp:3124-3125): the worn ammo between the normal and the equipment list
        if (p.Inventory.FirstOrDefault(i => i.Equip == (uint)EquipPos.Ammo) is { } ammo) Items.InventoryOps.ArrowEquip(p, ammo, equipped: false);
        if (equip.Count > 0) p.Send(new ZcInventoryItemlistEquip { InvType = 0, Items = equip });
        p.Send(new ZcInventoryEnd { InvType = 0, Flag = 0 });
    }

    /// <summary>clif_hotkeys_send (clif.cpp:11216-11244); 38 keys per tab.</summary>
    public static void SendHotkeys(Player p, int tab)
    {
        const int perTab = 38;
        var keys = Enumerable.Range(0, perTab).Select(i =>
        {
            var h = p.Hotkeys.FirstOrDefault(k => k.Slot == tab * perTab + i);
            return h is null ? new HotkeyData() : new HotkeyData { IsSkill = (sbyte)(h.IsSkill ? 1 : 0), Id = (uint)h.Id, Count = (short)h.Level };
        }).ToArray();
        p.Send(new ZcShortcutKeyList { Rotate = (sbyte)(tab == 0 ? p.Character.HotkeyRowshift : p.Character.HotkeyRowshift2), Tab = (short)tab, Hotkey = keys });
    }
}
