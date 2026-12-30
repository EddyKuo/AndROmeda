// The fixed steps of a unit entering and leaving a map, moved out of MapInstance.Add / Remove (Wave 2,
// docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §4.2-4.3). The order is rathena's and the live-compare tests
// pin it: clif_spawn / clif_getareachar for entering (clif.cpp), unit_remove_map_ for leaving (unit.cpp:3600-3900,
// commit 1c33058). Do not reorder these calls; a step that needs a new place goes in by hand at the matching rathena line.
// Plugins (L2) watch through IMapPluginListener: told after every built-in enter step and before every leave step.
// Written for ro_server.
using RoServer.Core.Units;

namespace RoServer.Core.World;

/// <summary>A plugin that wants to know when units enter or leave maps. Runs on the map's actor.</summary>
public interface IMapPluginListener
{
    /// <summary>After the unit was placed and shown (the last step of MapInstance.Add).</summary>
    void OnAfterUnitEntered(MapInstance map, Unit unit);
    /// <summary>Before anything of MapInstance.Remove runs for a unit that is on the map.</summary>
    void OnBeforeUnitLeave(MapInstance map, Unit unit);
}

public sealed class UnitMapLifecycle
{
    /// <summary>For maps without a GameWorld (tests): the built-in steps only, no listener can be added.</summary>
    internal static UnitMapLifecycle NoPlugins { get; } = new(allowListeners: false);

    private readonly bool _allowListeners;
    private readonly Lock _gate = new();
    private IMapPluginListener[] _listeners = [];

    public UnitMapLifecycle() : this(allowListeners: true) { }
    private UnitMapLifecycle(bool allowListeners) => _allowListeners = allowListeners;

    /// <summary>A listener that threw; the map keeps going (the remaining steps and listeners still run).</summary>
    public Action<IMapPluginListener, Exception> OnListenerError { get; set; } =
        static (l, e) => Console.Error.WriteLine($"map listener {l.GetType().Name}: {e.Message}");

    /// <summary>Adds a listener; dispose the result to take it off again. Safe from any thread.</summary>
    public IDisposable RegisterPluginListener(IMapPluginListener listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        if (!_allowListeners) throw new InvalidOperationException("this map has no GameWorld, so it takes no plugin listeners");
        lock (_gate) _listeners = [.. _listeners, listener];
        return new Registration(this, listener);
    }

    private void Unregister(IMapPluginListener listener)
    {
        lock (_gate)
        {
            var i = Array.IndexOf(_listeners, listener);
            if (i >= 0) _listeners = [.. _listeners[..i], .. _listeners[(i + 1)..]];
        }
    }

    private sealed class Registration(UnitMapLifecycle owner, IMapPluginListener listener) : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) owner.Unregister(listener); }
    }

    /// <summary>MapInstance.Add after map_addblock: show the unit around, show the area to a player, then the listeners.</summary>
    internal void OnAdded(MapInstance map, Unit unit, bool spawned)
    {
        if (unit is Player sbp) Skills.SpiritBalls.OnEnterMap(map, sbp); // spirit spheres: restart their timers here, show them
        if (unit is Player chp) Skills.SpiritCharms.OnEnterMap(map, chp); // the charms carried from the last map (Skills/NinjaSkills.cs)
        if (unit is Player ssp) Skills.ShadowCrossSkills.OnEnterMap(map, ssp); // the Shadow Scars carried from the last map
        if (unit is Player mdp) Units.MacroDetector.OnEnterMap(map, mdp); // a running macro check's timer, carried from the last map
        var now = map.Now;
        if (!MapInstance.GmHidden(unit))
        {
            // clif_spawn: not for JT_INVISIBLE; clif_spawn_unit leaves the others out when the disguise is the player's own
            // class and sends the disguise's copy to the player (clif.cpp:1342-1361)
            var appear = unit.AppearPacket(now, spawned);
            if (unit is not Player { Disguise: not 0 } dp || dp.Character.Class != dp.Disguise) map.SendArea(unit.X, unit.Y, appear, unit);
            Units.Disguise.SendSelfCopy(unit, appear);
        }
        if (unit is Mob zm && zm.SizeEffect != 0) map.SendArea(zm.X, zm.Y, MapInstance.SizeEffectPacket(zm)); // clif_spawn: tiny/big mobs (clif.cpp:1731-1734)
        if (unit is Mob sm) MobName.SendArea(map, sm); // clif_spawn BL_MOB: clif_name_area (clif.cpp:1737)
        if (unit is Mob hm && MobSummons.HasHpBar(hm)) MobSummons.SummonHpInit(hm); // clif_spawn BL_MOB: clif_summon_init (clif.cpp:1735-1736)
        if (unit is Player bgu && !MapInstance.GmHidden(unit) && map.World?.Battlegrounds.EmblemPacket(bgu) is { } bga) map.SendArea(unit.X, unit.Y, bga); // clif_spawn: clif_sendbgemblem_area
        if (unit is Player scu && !MapInstance.GmHidden(unit)) Skills.SpiritCounters.Spawned(map, scu); // clif_spawn: shields, charms, soul / servant / abyss balls
        if (unit is Npc && !MapInstance.GmHidden(unit)) Status.ScDisplay.Spawned(map, unit); // clif_spawn BL_NPC: clif_efst_status_change_sub (clif.cpp:1747)
        if (unit is not Player && !MapInstance.GmHidden(unit)) HatEffects.Spawned(map, unit); // clif_spawn: clif_hat_effects(bl, AREA, bl) last (clif.cpp:1760)
        if (unit is Player p)
        {
            p.OnMap = true;
            // clif_spawn's spheres, shields, souls and charms go to AREA, self included (clif.cpp:1707-1724). What went to the
            // area above has not reached the player, who was not OnMap: after each fly wing the client counted no spheres.
            if (!MapInstance.GmHidden(p)) Skills.SpiritCounters.Self(p);
            if (!MapInstance.GmHidden(p)) Status.ScDisplay.Spawned(map, p); // clif_spawn BL_PC: clif_efst_status_change_sub(bl, bl, AREA) (clif.cpp:1725)
            if (!MapInstance.GmHidden(p)) HatEffects.Spawned(map, p); // clif_spawn: clif_hat_effects(bl, AREA, bl), the player too (clif.cpp:1760)
            ShowAreaTo(map, p, now); // clif_getareachar for every unit around (clif.cpp:10847)
        }
        foreach (var l in Volatile.Read(ref _listeners))
            try { l.OnAfterUnitEntered(map, unit); }
            catch (Exception e) { OnListenerError(l, e); }
    }

    /// <summary>
    /// map_foreachinallrange(clif_getareachar, sd, AREA_SIZE, BL_ALL, sd): every unit around shown to the player, on entering
    /// a map and on @refresh (clif.cpp:9885, 10847). spiritBalls: the others' spirit spheres too (clif_getareachar_pc,
    /// clif.cpp:4998-4999); on entering a map Skills.SpiritBalls.OnEnterMap sends them instead.
    /// </summary>
    internal static void ShowAreaTo(MapInstance map, Player p, long now, bool spiritBalls = false)
    {
        var unit = p;
        // clif_getareachar: map_foreachinallrange(..., BL_ALL) in block order (clif.cpp:9885, live batch 43); the skill units
        // are in the same blocks (skill_initunit's map_addblock, skill.cpp:11728)
        foreach (var other in map.ForRange(unit.X, unit.Y, MapInstance.AreaSize, skills: true))
        {
            if (other == unit) continue; // clif_getareachar: sd == bl
            if (other is Skills.SkillUnitBl su) // BL_SKILL: skill_getareachar_skillunit_visibilty_single (clif.cpp:5588-5590)
            {
                if (su.Group is { } sg) Skills.SkillUnits.ShowTo(map, sg, su.Cell, p);
                continue;
            }
            if (MapInstance.HiddenFrom(other, p)) continue; // clif_getareachar_unit: JT_INVISIBLE and others' dynamic NPCs are not shown
            var otherAppear = other.AppearPacketFor(p, now, false);
            p.Send(otherAppear);
            Units.Disguise.SendSelfCopy(other, otherAppear); // clif_set_unit_idle / _walking: the disguise's copy to it (clif.cpp:1196-1208)
            if (other is Mob zo && zo.SizeEffect != 0) p.Send(MapInstance.SizeEffectPacket(zo)); // clif_specialeffect_single (clif.cpp:5112-5115)
            if (other is Mob om) MobName.SendArea(map, om); // clif_getareachar_unit BL_MOB: clif_name_area (clif.cpp:5126)
            RoServer.Core.Social.ChatRooms.OwnerSeen(other); // clif_getareachar_pc: a room owner's chat room
            if (other is Player bgp && map.World?.Battlegrounds.EmblemPacket(bgp) is { } bge) p.Send(bge); // clif_getareachar_unit: clif_sendbgemblem_single
            Items.Market.Seen(p, other); // clif_getareachar_pc: a vending / buying store board (Items/MarketStore.cs)
            Skills.Devotion.Seen(map, p, other); // clif_getareachar_pc: devotion links
            if (other is Player scp) Skills.SpiritCounters.Seen(p, scp, spiritBalls); // clif_getareachar_pc (clif.cpp:4998-5009)
            EnterSequence.HpMeterSeen(p, other); // clif_getareachar_pc: party mates' HP, view_hpmeter
            Status.ScDisplay.Seen(map, p, other); // clif_getareachar_unit BL_PC / BL_NPC: clif_efst_status_change_sub (clif.cpp:5082, 5105)
            HatEffects.Seen(map, p, other); // clif_getareachar_unit: clif_hat_effects(bl, SELF, sd) last (clif.cpp:5138)
        }
    }

    /// <summary>MapInstance.Remove before map_delblock: the listeners, then the statuses that end on a map change.</summary>
    internal void OnRemoving(MapInstance map, Unit unit)
    {
        foreach (var l in Volatile.Read(ref _listeners))
            try { l.OnBeforeUnitLeave(map, unit); }
            catch (Exception e) { OnListenerError(l, e); }
        Status.StatusMapChange.OnRemove(map, unit); // unit_remove_map_: the SCF_REMOVEONCHANGEMAP statuses (unit.cpp:3612-3627)
    }

    /// <summary>MapInstance.Remove after map_delblock: the rest of unit_remove_map_ and clif_clearunit_area.</summary>
    internal void OnRemoved(MapInstance map, Unit unit, VanishType how, bool notify)
    {
        if (unit is Player lp) map.NpcLeaveMap(lp); // unit_remove_map_: npc_touchnext_areanpc(sd, true)
        if (unit is Player tp) // unit_remove_map_: trade_tradecancel if a partner is set; the storage closes (storage_flag = 0)
        {
            Items.Trade.Left(map, tp); // trade_tradecancel if a partner is set, or the cross-map steps of the trade (Items/Trade.Remote.cs)
            Items.Storage.Quit(tp);
            Items.GuildStorage.Quit(tp, map.World, broken: false); // storage_flag == 2: storage_guild_storage_quit(sd, 0)
            // unit.cpp:3656-3663 (rathena commit 1c33058, GPL-3.0): open party / guild / alliance invitations are refused, so
            // the inviter gets ZC_PARTY_JOIN_REQ_ACK 1 (live batch 27: the invited player logged out; ro_server sent nothing)
            var social = RoServer.Core.Social.SocialState.Of(tp);
            if (social.PartyInvite > 0) map.Social?.Parties.ReplyInvite(tp, social.PartyInvite, 0);
            if (map.World is { } gw)
            {
                if (tp.GuildState.InviteGuild > 0) gw.Guilds.ReplyInvite(tp, tp.GuildState.InviteGuild, 0);
                if (tp.GuildState.AllianceGuild > 0) gw.Guilds.ReplyAlliance(tp, tp.GuildState.AllianceAccount, 0);
            }
        }
        if (unit is Player mp) Items.Market.Left(mp); // map_quit: vending_closevending, buyingstore_close (Items/MarketStore.cs)
        if (unit is Player op) RoServer.Core.Units.PetPort.OwnerLeft(map, op, how); // unit_remove_map_pc: the pet leaves too (Units/PetPort.cs)
        if (unit is Player hp) // unit_remove_map_pc: the homunculus and mercenary leave too (Units/HomunculusPort.cs, MercenaryPort.cs)
        {
            RoServer.Core.Units.HomunculusPort.OwnerLeftMap(map, hp);
            RoServer.Core.Units.MercenaryPort.OwnerLeftMap(map, hp);
            RoServer.Core.Units.ElementalPort.OwnerLeftMap(map, hp); // unit.cpp:3881-3882
        }
        if (unit is Player hmp && hmp.HpMeterVisible) // unit.cpp:3722-3725
        {
            map.HpMeterVisible--;
            hmp.HpMeterVisible = false;
        }
        if (unit is Player sp) // unit_remove_map_: chat_leavechat, party_send_dot_remove
        {
            if (RoServer.Core.Social.SocialState.Of(sp).ChatId != 0) RoServer.Core.Social.ChatRooms.Leave(sp);
            map.Social?.Parties.OnRemovedFromMap(map, sp);
        }
        if (unit is Player gp) map.World?.Guilds.DotRemove(gp); // unit_remove_map_: guild_send_dot_remove
        if (unit is Player vp) // unit_remove_map_: the PvP ranking timer, duel_leave, bg_send_dot_remove (Battle/Pvp.cs, Battle/Battlegrounds.cs)
        {
            Battle.Pvp.OnRemovedFromMap(map, vp);
            map.World?.Battlegrounds.SendDotRemove(vp);
        }
        if (unit is Mob bgmob) map.World?.Battlegrounds.ForgetMob(bgmob.Id); // a dead or removed bg_monster: its map is no longer known
        if (unit is Player or Mob or Companion) Skills.SkillTimers.Clear(unit); // unit.cpp:3812-3815 (BL_CHAR|BL_PET): skill_cleartimerskill
        if (unit is Player slp) Skills.SpiritBalls.OnLeaveMap(map, slp); // the sphere timers belong to this map's actor
        if (unit is Player clp) Skills.SpiritCharms.OnLeaveMap(map, clp); // the charm timers too
        if (unit is Player ssp) Skills.ShadowCrossSkills.OnLeaveMap(map, ssp); // the Shadow Scar timers too
        if (unit is Player mdp) Units.MacroDetector.OnLeaveMap(map, mdp); // the macro check's timer too
        if (notify)
        {
            map.SendArea(unit.X, unit.Y, MapInstance.VanishPacket(unit, how), unit);
            Units.Disguise.SendSelfVanish(unit, how); // clif_clearunit_area: the disguise's copy (clif.cpp:978-981)
        }
        if (unit is Player p) p.OnMap = false;
    }
}
