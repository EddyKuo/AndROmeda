#pragma once

#include <array>
#include <cstdint>
#include <string_view>

// Emotions: rathena emotion_type (rathena/src/map/clif.hpp) with the action
// in data/sprite/이팩트/emotion.act that draws it and the chat commands
// ("/!", "/ho", ...). Converted from roBrowserLegacy src/DB/Emotions.js;
// action -1 has no sprite (ET_CHAT_PROHIBIT).
struct Emotion {
    std::uint8_t type;
    int action;
    std::array<std::string_view, 4> commands;
};

inline constexpr Emotion emotions[] = {
    {0, 0, {"!"}}, // ET_SURPRISE
    {1, 1, {"?"}}, // ET_QUESTION
    {2, 2, {"ho", "delight", "rlQma"}}, // ET_DELIGHT
    {3, 3, {"lv", "heart", "gkxm"}}, // ET_THROB
    {4, 5, {"swt", "sweat", "Eka"}}, // ET_SWEAT
    {5, 6, {"ic", "aha", "dkgk"}}, // ET_AHA
    {6, 7, {"an", "fret", "Wkwmd"}}, // ET_FRET
    {7, 8, {"ag", "ghk", "anger"}}, // ET_ANGER
    {8, 9, {"$", "money", "ehs"}}, // ET_MONEY
    {9, 10, {"..."}}, // ET_THINK
    {10, 12, {"scissors", "rkdnl", "gawi"}}, // ET_SCISSOR
    {11, 11, {"rock", "wnajr", "bawi", "qkdnl"}}, // ET_ROCK
    {12, 13, {"paper", "qh", "bo"}}, // ET_WRAP
    {13, 14, {}}, // ET_FLAG
    {14, 4, {"lv2"}}, // ET_BIGTHROB
    {15, 15, {"thx"}}, // ET_THANKS
    {16, 16, {"wah"}}, // ET_KEK
    {17, 17, {"sry", "sorry"}}, // ET_SORRY
    {18, 18, {"heh", "smile"}}, // ET_SMILE
    {19, 19, {"swt2"}}, // ET_PROFUSELY_SWEAT
    {20, 20, {"hmm"}}, // ET_SCRATCH
    {21, 21, {"no1"}}, // ET_BEST
    {22, 22, {"??"}}, // ET_STARE_ABOUT
    {23, 23, {"omg"}}, // ET_HUK
    {24, 24, {"oh", "o"}}, // ET_O
    {25, 25, {"X", "x"}}, // ET_X
    {26, 26, {"hlp", "help"}}, // ET_HELP
    {27, 27, {"go"}}, // ET_GO
    {28, 28, {"sob"}}, // ET_CRY
    {29, 29, {"gg"}}, // ET_KIK
    {30, 30, {"kis"}}, // ET_CHUP
    {31, 31, {"kis2"}}, // ET_CHUPCHUP
    {32, 32, {"pif"}}, // ET_HNG
    {33, 33, {"ok"}}, // ET_OK
    {34, -1, {}}, // ET_CHAT_PROHIBIT
    {35, 34, {}}, // ET_INDONESIA_FLAG
    {36, 35, {"bzz", "e1"}}, // ET_STARE
    {37, 36, {"rice", "e2"}}, // ET_HUNGRY
    {38, 37, {"awsm", "e3"}}, // ET_COOL
    {39, 38, {"meh", "e4"}}, // ET_MERONG
    {40, 39, {"shy", "e5"}}, // ET_SHY
    {41, 40, {"pat", "e6"}}, // ET_GOODBOY
    {42, 41, {"mp", "e7"}}, // ET_SPTIME
    {43, 42, {"slur", "e8"}}, // ET_SEXY
    {44, 43, {"com", "e9"}}, // ET_COMEON
    {45, 44, {"yawn", "e10"}}, // ET_SLEEPY
    {46, 45, {"grat", "e11"}}, // ET_CONGRATULATION
    {47, 46, {"hp", "e12"}}, // ET_HPTIME
    {48, 47, {}}, // ET_PH_FLAG
    {49, 48, {}}, // ET_MY_FLAG
    {50, 49, {}}, // ET_SI_FLAG
    {51, 50, {}}, // ET_BR_FLAG
    {52, 51, {"fsh", "e13"}}, // ET_SPARK
    {53, 52, {"spin", "e14"}}, // ET_CONFUSE
    {54, 53, {"sigh", "e15"}}, // ET_OHNO
    {55, 54, {"dum", "e16"}}, // ET_HUM
    {56, 55, {"crwd", "e17"}}, // ET_BLABLA
    {57, 56, {"desp", "otl", "e18"}}, // ET_OTL
    {58, 57, {"dice", "e19"}}, // ET_DICE1
    {59, 58, {}}, // ET_DICE2
    {60, 59, {}}, // ET_DICE3
    {61, 60, {}}, // ET_DICE4
    {62, 61, {}}, // ET_DICE5
    {63, 62, {}}, // ET_DICE6
    {64, 63, {}}, // ET_INDIA_FLAG
    {65, 64, {"love", "e20"}}, // ET_LUV
    {66, 65, {}}, // ET_FLAG8
    {67, 66, {}}, // ET_FLAG9
    {68, 67, {"mobile", "e21"}}, // ET_MOBILE
    {69, 68, {"mail", "e22"}}, // ET_MAIL
    {70, 69, {"antenna0", "e23"}}, // ET_ANTENNA0
    {71, 70, {"antenna1", "e24"}}, // ET_ANTENNA1
    {72, 71, {"antenna2", "e25"}}, // ET_ANTENNA2
    {73, 72, {"antenna3", "e26"}}, // ET_ANTENNA3
    {74, 73, {"hum", "e27"}}, // ET_HUM2
    {75, 74, {"abs", "e28"}}, // ET_ABS
    {76, 75, {"oops", "e29"}}, // ET_OOPS
    {77, 76, {"spit", "e30"}}, // ET_SPIT
    {78, 77, {"ene", "e31"}}, // ET_ENE
    {79, 78, {"panic", "e32"}}, // ET_PANIC
    {80, 79, {"whisp", "e33"}}, // ET_WHISP
};
