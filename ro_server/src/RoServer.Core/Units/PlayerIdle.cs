// A player's idle time (sd->idletime). Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/pc.hpp:1018-1034 enum idletime_option, 1152 pc_isidle_party; src/map/pc.cpp:2150 (pc_authok sets it)
//  - src/map/battle.cpp:8743 idletime_option (default 0x7C1F, conf/battle/player.conf:292), 8572 idle_no_share
//  - the updates: clif.cpp:10567 (clif_process_message, IDLE_CHAT), 11346 (progressbar), 11417 (WalkToXY), 11650 (Emotion),
//    11731 / 11765 / 11792 (ActionRequest_sub: attack, sit, stand), 12060 (DropItem), 12094 / 12147 / 12184 (UseItem,
//    EquipItem, UnequipItem), 12899 (skill_toid), 13031 (UseSkillToPosSub), 13337 / 13349 / 13368 / 13395 / 13414 (the NPC
//    dialog answers); atcommand.cpp:12026 (is_atcommand); unit.cpp:3334 (a continuous attack swing)
//  - the reads: script.cpp:18812-18820 (checkidle), party.cpp:1253, 1315, 1332, 1386 (idle_no_share)
//
// The time is time(nullptr) in seconds like rathena's last_tick, so idle_no_share and checkidle are seconds.
//
// sd->idletime_hom / sd->idletime_mer (perm48): the homunculus's and the mercenary's idle clocks. Ported from rathena
// (commit 1c33058), GPL-3.0:
//  - src/map/pc.hpp:512-513 (the fields, zero from the session's calloc: pc_authok never sets them, so they count as idle
//    until the first counted action), 1153-1154 pc_isidle_hom / pc_isidle_mer
//  - src/map/battle.cpp:8818-8819, 8837-8838 hom_idle_no_share / idletime_hom_option, mer_idle_no_share /
//    idletime_mer_option (conf/battle/homunc.conf:81, 100; drops.conf:187, 206: off, 0x1F)
//  - the updates, each "if (battle_config.hom_idle_no_share && sd->hd && battle_config.idletime_hom_option&flag)" (and the
//    same for the mercenary with sd->md): clif.cpp:10569-10572 chat, 11419-11422 walk, 11652-11655 emotion, 11733-11736
//    attack, 11767-11770 / 11794-11797 sit and stand, 12062-12065 drop, 12096-12099 / 12149-12152 / 12186-12189 items,
//    12901-12904 skill on a target, 13033-13036 skill on a cell; atcommand.cpp:12028-12031. Not the NPC answers, the
//    progress bar or unit.cpp:3334's continuous attack, which only move sd->idletime.
//  - the reads: script.cpp:18823-18842 checkidlehom / checkidlemer; mob.cpp:3177-3178 (a homunculus-only kill gives its
//    idle master no exp, Items/MobRewards.cs) and mob.cpp:2594 (homunculus / mercenary autoloot, with @autoloot).
// idle_no_autoloot (mob.cpp:2592-2594) reads sd->idletime, and the homunculus / mercenary autoloot pc_isidle_hom /
// pc_isidle_mer, in Items/AutoLoot.cs TryLoot (gm48).
using System.Runtime.CompilerServices;
using RoServer.Core.Data;

namespace RoServer.Core.Units;

public static class PlayerIdle
{
    /// <summary>enum idletime_option (pc.hpp:1018-1034).</summary>
    public const int Walk = 0x0001, UseSkillToId = 0x0002, UseSkillToPos = 0x0004, UseItem = 0x0008, Attack = 0x0010,
        Chat = 0x0020, Sit = 0x0040, Emotion = 0x0080, DropItem = 0x0100, AtCommand = 0x0200, NpcClose = 0x0400,
        NpcInput = 0x0800, NpcMenu = 0x1000, NpcNext = 0x2000, NpcProgress = 0x4000;

    /// <summary>battle_config.idletime_option's default (battle.cpp:8743).</summary>
    public const int DefaultOption = 0x7C1F;

    /// <summary>The flags that also move idletime_hom / idletime_mer (the clif.cpp and atcommand.cpp sites above).</summary>
    public const int CompanionFlags = Walk | UseSkillToId | UseSkillToPos | UseItem | Attack | Chat | Sit | Emotion | DropItem | AtCommand;

    /// <summary>idletime_hom_option / idletime_mer_option default (battle.cpp:8819, 8838).</summary>
    public const int DefaultCompanionOption = 0x1F;

    private sealed class State(long idleTime)
    {
        public long IdleTime = idleTime;
        /// <summary>sd->idletime_hom / sd->idletime_mer: 0 until the first counted action.</summary>
        public long HomIdleTime, MerIdleTime;
    }

    private static readonly ConditionalWeakTable<Player, State> States = new();

    private static readonly ConditionalWeakTable<Player, State>.CreateValueCallback NewState = p => new State(Now(p));

    /// <summary>last_tick: time(nullptr) on the wall clock of the player's world.</summary>
    public static long Now(Player p) => WallClock.Of(p).UnixSeconds();

    /// <summary>last_tick: time(nullptr) on the wall clock of the map's world.</summary>
    public static long Now(World.MapInstance? map) => WallClock.Of(map).UnixSeconds();

    /// <summary>sd->idletime (Unix seconds). A player this server has not seen log in counts from its first use.</summary>
    public static long IdleTime(Player p) => Volatile.Read(ref States.GetValue(p, NewState).IdleTime);

    /// <summary>pc_authok: sd->idletime = last_tick.</summary>
    public static void Set(Player p, long now) => Volatile.Write(ref States.GetValue(p, NewState).IdleTime, now);

    /// <summary>
    /// if (battle_config.idletime_option&amp;flag) sd->idletime = last_tick; then, for the flags of CompanionFlags unless
    /// <paramref name="companions"/> is false (unit.cpp:3334's continuous attack), the homunculus's and mercenary's clocks
    /// under hom_idle_no_share / mer_idle_no_share, sd->hd / sd->md and idletime_hom_option / idletime_mer_option.
    /// </summary>
    public static void Touch(Player p, int flag, BattleConfig? bc, long now, bool companions = true)
    {
        if (((bc?.Get("idletime_option", DefaultOption) ?? DefaultOption) & flag) != 0) Set(p, now);
        if (!companions || (flag & CompanionFlags) == 0 || bc is null) return;
        if (bc.Get("hom_idle_no_share", 0) != 0 && p.Homun is not null && (bc.Get("idletime_hom_option", DefaultCompanionOption) & flag) != 0)
            Volatile.Write(ref States.GetValue(p, NewState).HomIdleTime, now);
        if (bc.Get("mer_idle_no_share", 0) != 0 && p.Merc is not null && (bc.Get("idletime_mer_option", DefaultCompanionOption) & flag) != 0)
            Volatile.Write(ref States.GetValue(p, NewState).MerIdleTime, now);
    }

    /// <summary><see cref="Touch(Player, int, BattleConfig?, long, bool)"/> at the current time with the player's map config.</summary>
    public static void Touch(Player p, int flag, BattleConfig? bc = null, bool companions = true) =>
        Touch(p, flag, bc ?? (p.Map ?? p.PendingMap)?.Data?.Battle ?? (p.Map ?? p.PendingMap)?.World?.Data.Battle, Now(p), companions);

    /// <summary>sd->idletime_hom (Unix seconds; 0 before the first counted action).</summary>
    public static long HomIdleTime(Player p) => Volatile.Read(ref States.GetValue(p, NewState).HomIdleTime);

    /// <summary>sd->idletime_mer (Unix seconds; 0 before the first counted action).</summary>
    public static long MerIdleTime(Player p) => Volatile.Read(ref States.GetValue(p, NewState).MerIdleTime);

    /// <summary>
    /// pc_isidle_hom (pc.hpp:1153): has a homunculus and is in a chat room, vending, a buying store, or its homunculus clock
    /// is hom_idle_no_share seconds old. The callers check hom_idle_no_share first.
    /// </summary>
    public static bool IdleForHom(Player p, BattleConfig bc, long now) =>
        p.Homun is not null && (Busy(p) || now - HomIdleTime(p) >= bc.Get("hom_idle_no_share", 0));

    /// <summary>pc_isidle_mer (pc.hpp:1154), the same with the mercenary and mer_idle_no_share.</summary>
    public static bool IdleForMer(Player p, BattleConfig bc, long now) =>
        p.Merc is not null && (Busy(p) || now - MerIdleTime(p) >= bc.Get("mer_idle_no_share", 0));

    /// <summary>sd->chatID || sd->state.vending || sd->state.buyingstore.</summary>
    private static bool Busy(Player p) =>
        Social.SocialState.Of(p).ChatId != 0 || Items.VendingState.Of(p).Open || Items.BuyingStoreState.Of(p).Open;

    /// <summary>DIFF_TICK(last_tick, sd->idletime): seconds since the last counted action (checkidle).</summary>
    public static long Seconds(Player p, long now) => now - IdleTime(p);

    /// <summary>
    /// battle_config.idle_no_share &amp;&amp; pc_isidle_party (pc.hpp:1152): in a chat room, vending, a buying store, or idle for
    /// idle_no_share seconds. False while idle_no_share is off (the default).
    /// </summary>
    public static bool IdleForParty(Player p, BattleConfig bc, long now)
    {
        var noShare = bc.Get("idle_no_share", 0);
        if (noShare == 0) return false;
        return Busy(p) || Seconds(p, now) >= noShare;
    }
}
