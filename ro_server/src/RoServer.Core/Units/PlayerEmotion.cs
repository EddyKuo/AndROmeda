// A player's emotion request (CZ_REQ_EMOTION). Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
// clif_parse_Emotion 11624-11668 and clif_emotion 9411-9419; emotion_type from clif.hpp:263-353.
// IDLE_EMOTION updates the idle time after the flood check (clif.cpp:11649-11650; Units/PlayerIdle.cs).
using System.Runtime.CompilerServices;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Units;

public static class PlayerEmotion
{
    /// <summary>emotion_type: ET_CHAT_PROHIBIT (the mute emote), ET_DICE1..ET_DICE6, ET_MAX (clif.hpp:263-353).</summary>
    public const int EtChatProhibit = 34, EtDice1 = 58, EtDice6 = 63, EtMax = 88;

    private sealed class State
    {
        /// <summary>sd->emotionlasttime: time(nullptr) of the last request that got past the mute check.</summary>
        public long LastTime;
    }

    private static readonly ConditionalWeakTable<Player, State> States = new();

    /// <summary>
    /// clif_parse_Emotion. <paramref name="nowSeconds"/> is time(nullptr) (Unix seconds), as rathena compares it.
    /// Each refusal is clif_skill_fail(sd, 1, USESKILL_FAIL_LEVEL, 1).
    /// </summary>
    public static void Request(MapInstance map, Player sd, int emotion, long nowSeconds, BattleConfig bc, IRandom rnd)
    {
        if (emotion is < 0 or >= EtMax) return; // p->emotion_type >= ET_MAX (an unsigned byte)
        if (bc.Get("basic_skill_check", 1) != 0 && sd.Skills.GetValueOrDefault(NvBasic) < 2 && sd.Skills.GetValueOrDefault(SuBasicSkill) < 1)
        {
            Fail(sd);
            return;
        }
        if (emotion == EtChatProhibit) { Fail(sd); return; } // prevent use of the mute emote
        var st = States.GetOrCreateValue(sd);
        if (st.LastTime + 1 >= nowSeconds) // not more than 1 per second; the refused one counts as the last
        {
            st.LastTime = nowSeconds;
            Fail(sd);
            return;
        }
        st.LastTime = nowSeconds;
        PlayerIdle.Touch(sd, PlayerIdle.Emotion, bc, nowSeconds);
        if ((ScriptUnits.BlockOf(sd) & ScriptUnits.PcBlockEmotion) != 0) { Fail(sd); return; } // PCBLOCK_EMOTION
        if (bc.Get("client_reshuffle_dice", 0) != 0 && emotion is >= EtDice1 and <= EtDice6) emotion = rnd.Next(6) + EtDice1; // re-roll dice
        map.SendArea(sd.X, sd.Y, new ZcEmotion { Gid = sd.Id, Type = (byte)emotion }); // clif_emotion: AREA
    }

    private static void Fail(Player sd) => UnitSkill.Fail(sd, 1, SkillFail.Level, 1);
}
