// sd->canlog_tick and the prevent_logout check. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/pc.hpp:99-105 e_prevent_logout_trigger; pc.cpp:1453-1454 (PLT_LOGIN in pc_setnewpc),
//   pc.cpp:9706-9707 (PLT_DAMAGE in pc_damage), pc.cpp:10144-10145 (pc_dead resets it),
//   unit.cpp:2570-2571 / 2770-2771 (PLT_SKILL, unit_skilluse_id2 / unit_skilluse_pos2),
//   unit.cpp:3340-3341 (PLT_ATTACK, unit_attack_timer_sub),
//   clif.cpp:11449-11463 clif_parse_QuitGame and clif.cpp:11845-11853 clif_parse_Restart type 1.
using System.Runtime.CompilerServices;
using RoServer.Core.Data;

namespace RoServer.Core.Units;

public static class PreventLogout
{
    [Flags]
    public enum Trigger { None = 0, Login = 1, Attack = 2, Skill = 4, Damage = 8 }

    /// <summary>SC_CLOAKING, SC_HIDING, SC_CHASEWALK, SC_CLOAKINGEXCEED, SC_SUHIDE, SC_NEWMOON (status.hpp sc_type values).</summary>
    private static readonly int[] HidingStates = [Status.Sc.Cloaking, Status.Sc.Hiding, 124, 364, 628, 713];

    private sealed class State { public long CanlogTick; }
    private static readonly ConditionalWeakTable<Player, State> States = new();

    /// <summary>sd->canlog_tick (0 = never set).</summary>
    public static long CanlogTick(Player p) => States.TryGetValue(p, out var s) ? s.CanlogTick : 0;

    /// <summary>"if (battle_config.prevent_logout_trigger &amp; trigger) sd->canlog_tick = gettick();".</summary>
    public static void Touch(Unit? u, Trigger trigger, BattleConfig? bc, long now)
    {
        if (u is not Player p || bc is null) return;
        if ((bc.Get("prevent_logout_trigger", 0xE) & (int)trigger) == 0) return; // default 0xE (battle.cpp:8523)
        States.GetOrCreateValue(p).CanlogTick = now;
    }

    /// <summary>pc_dead: "if (battle_config.prevent_logout) sd->canlog_tick = gettick() - battle_config.prevent_logout;".</summary>
    public static void Died(Player p, BattleConfig? bc, long now)
    {
        if (bc is null) return;
        var delay = bc.Get("prevent_logout", 10000);
        if (delay != 0) States.GetOrCreateValue(p).CanlogTick = now - delay;
    }

    /// <summary>
    /// The prevent_logout part of clif_parse_QuitGame / clif_parse_Restart: true when the player may leave now
    /// ("!battle_config.prevent_logout || sd->canlog_tick == 0 || DIFF_TICK(gettick(), sd->canlog_tick) &gt; prevent_logout").
    /// </summary>
    public static bool CanLog(Player p, BattleConfig bc, long now)
    {
        foreach (var sc in HidingStates) if (p.Sc.Has(sc)) return false;
        var delay = bc.Get("prevent_logout", 10000); // battle.cpp:8522
        var tick = CanlogTick(p);
        return delay == 0 || tick == 0 || now - tick > delay;
    }
}
