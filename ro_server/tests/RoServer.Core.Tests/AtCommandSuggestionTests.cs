// "Maybe you meant:" (Data/AtCommandSuggestions.cs): atcommand_get_suggestions with feature.atcommand_suggestions on,
// the stridb walk of atcommand_db and the libstdc++ unordered_map walk of atcommand_alias_db. rathena
// src/map/atcommand.cpp:11853-11925, 12062-12071, src/common/db.cpp:1057-1073, 1272-1330 (commit 1c33058). The expected
// alias order was printed by g++ 13.3 (Ubuntu 24.04, libstdc++) from an unordered_map<std::string, ...> filled with
// conf/atcommands.yml's commands in file order.
using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public sealed class AtCommandSuggestionTests
{
    private static readonly string[] GccAliasOrder =
    [
        "whomap3", "whomap2", "whomap", "who3", "who2", "whereis", "vip", "users", "unmute", "unloadnpcfile", "unloadnpc",
        "unjail", "undisguiseguild", "undisguiseall", "undisguise", "traitpoint", "storagelist", "storeall", "storage",
        "statuspoint", "stats", "stat_all", "sta", "spiritball", "soulball", "snow", "skillpoint", "skillon", "sizeguild",
        "sizeall", "int", "addwarp", "showexp", "identify", "speed", "disguise", "homtalk", "memo", "invite", "rates",
        "homevolution", "hidenpc", "font", "trait_all", "healap", "gvgoff", "trade", "baselevelup", "hair_style",
        "hair_color", "gvgon", "lkami", "guildstorage", "breakguild", "grade", "go", "zeny", "char_unblock", "size",
        "cash", "fontcolor", "reloadachievementdb", "useskill", "con", "exp", "showzeny", "homlevel", "effect",
        "disguiseguild", "partyspy", "duel", "unban", "displayskillcast", "luk", "erasequest", "doommap", "fullstrip",
        "fakename", "guildlevelup", "petrename", "slaveclone", "homshuffle", "email", "kickall", "displayskill",
        "whodrops", "misceffect", "displaystatus", "reloadquestdb", "guild", "dex", "skillid", "reloadinstancedb", "crt",
        "mapinfo", "model", "autotrade", "cleanmap", "raise", "clone", "broadcast", "idsearch", "hatch", "changelook",
        "send", "autoloottype", "fireworks", "recall", "feelreset", "allskill", "accept", "disguiseall", "addperm",
        "setcard", "allowks", "item", "bodystyle", "agi", "agitstart3", "points", "addfame", "autolootitem", "day",
        "autoloot", "reloadnpcfile", "agitstart", "char_unban", "cleargstorage", "costume", "adjgroup", "guildspy",
        "mount2", "skilloff", "hide", "guildrecall", "homfriendly", "reload", "agitend", "agitstart2", "agitend2",
        "resetskill", "marry", "cartlist", "wis", "noask", "ban", "kami", "agitend3", "changedress", "homstats",
        "identifyall", "enchantgradeui", "killmonster", "partyrecall", "clonestat", "dropall", "changeleader", "load",
        "refreshall", "resetcooltime", "vit", "cloneequip", "spl", "channel", "hatereset", "changesex", "clanspy",
        "refineui", "clearcart", "char_block", "item2", "gmotd", "fog", "changecharsex", "raisemap", "gat", "auction",
        "charcommands", "pvpoff", "tonpc", "cleanarea", "refine", "recallall", "cart", "version", "follow", "clearstorage",
        "heal", "ksprotection", "reloadscript", "npctalk", "adopt", "clouds", "makehomun", "jump", "reloadmsgconf",
        "summon", "itembound", "delitem", "completequest", "jobchange", "mapflag", "jailfor", "iteminfo", "itemlist",
        "monsterignore", "party", "showmobs", "displayskillunit", "itemreset", "homhungry", "jail", "jailtime",
        "joblevelup", "sound", "join", "clouds2", "jumpto", "reloadmotd", "kamib", "who", "checkquest", "localbroadcast",
        "alive", "servertime", "dye", "leave", "kamic", "kick", "loadnpc", "kill", "mobsearch", "itembound2", "killer",
        "langtype", "limitedsale", "pethungry", "evilclone", "lostskill", "makeegg", "stylist", "macrochecker", "mail",
        "str", "mapexit", "help", "pettalk", "reloadskilldb", "mapmove", "killable", "killmonster2", "me", "whogm",
        "refresh", "changegm", "mobinfo", "monster", "monsterbig", "sakura", "mount_peco", "mute", "mutearea", "night",
        "doom", "npcmove", "accinfo", "nuke", "resetstat", "divorce", "resurrect", "option", "clearweather", "partyoption",
        "partysharelvl", "uptime", "showdelay", "petfriendly", "leaves", "pow", "produce", "char_ban", "pvpon",
        "reloadmobdb", "where", "hommutate", "questskill", "reject", "reloadatcommand", "reloadcashdb", "monstersmall",
        "reloadattendancedb", "hominfo", "camerainfo", "reloadbarterdb", "reloadbattleconf", "reloaditemdb",
        "reloadlogconf", "reloadpcdb", "repairall", "reloadstatusdb", "request", "reset", "rmvperm", "stockall",
        "commands", "roulette", "save", "set", "skilltree", "setbattleflag", "setquest", "shownpc", "showrate",
    ];

    [Fact]
    public void TheStringHashIsLibstdcxxs()
    {
        // std::hash<std::string>{}(...) printed by the same g++ build
        Assert.Equal(11645468650922133194UL, AtCommandSuggestions.HashBytes("help"u8));
        Assert.Equal(6142509188972423790UL, AtCommandSuggestions.HashBytes(""u8));
        Assert.Equal(18042067762304121004UL, AtCommandSuggestions.HashBytes("abcdefghij"u8));
    }

    [Fact]
    public void TheAliasDbIsWalkedInTheOrderOfGccsUnorderedMap()
    {
        var groups = PlayerGroupDb.Load(TestData.Paths);
        var entries = groups.AliasEntries;
        Assert.Equal(313, entries.Count); // every command of conf/atcommands.yml is a command rAthena has
        Assert.Equal(GccAliasOrder, AtCommandSuggestions.AliasDbOrder(entries).Select(e => e.Command));
        // the aliases of one entry are a std::set: byte order
        Assert.Equal(["famepoint", "famepoints"], entries.Single(e => e.Command == "addfame").Aliases);
    }

    [Fact]
    public void TheCommandDbIsWalkedBucketByBucketInCaseInsensitiveOrder()
    {
        var order = AtCommandSuggestions.AtCommandDbOrder;
        Assert.Equal(AtCommandNames.All.Count, order.Count);
        for (var i = 1; i < order.Count; i++)
        {
            uint a = AtCommandSuggestions.IStringHash(order[i - 1]) % 283, b = AtCommandSuggestions.IStringHash(order[i]) % 283;
            Assert.True(a < b || (a == b && string.CompareOrdinal(order[i - 1], order[i]) < 0), $"{order[i - 1]} before {order[i]}");
        }
    }

    [Fact]
    public void SuggestionsAreOffByDefaultAndListPrefixMatchesFirstWhenOn()
    {
        var bc = BattleConfig.Load(TestData.Paths);
        var groups = PlayerGroupDb.Load(TestData.Paths);
        bool All(string _) => true;
        Assert.Null(AtCommandSuggestions.Suggest(bc, groups, "monst", All, "Maybe you meant: ")); // conf/battle/feature.conf:20
        Assert.True(bc.Set("feature.atcommand_suggestions", "on"));
        var text = AtCommandSuggestions.Suggest(bc, groups, "monst", All, "Maybe you meant: ")!;
        var lines = text.Split('\n');
        Assert.Equal("Maybe you meant: ", lines[0]);
        var words = lines[1].TrimEnd(' ').Split(' ');
        Assert.EndsWith(" ", lines[1]); // every suggestion is followed by a space
        // prefix matches of atcommand_db, then of the aliases, then the matches inside a name
        var prefix = AtCommandSuggestions.AtCommandDbOrder.Where(n => n.StartsWith("monst", StringComparison.Ordinal)).ToList();
        Assert.Equal(prefix, words.Take(prefix.Count));
        Assert.Contains("monsterignore", words);
        Assert.True(words.Length <= AtCommandSuggestions.MaxSuggestions);
        Assert.Null(AtCommandSuggestions.Suggest(bc, groups, "zzzz", All, "Maybe you meant: ")); // nothing matches: nothing is sent
        // pc_can_use_command: a group without the command gets no suggestion for it
        Assert.Null(AtCommandSuggestions.Suggest(bc, groups, "monst", _ => false, "Maybe you meant: "));
    }

    [Fact]
    public void AnAliasMatchComesAfterTheCommandMatchesAndCountsAgainstTheLimitOfTen()
    {
        var bc = BattleConfig.Load(TestData.Paths);
        Assert.True(bc.Set("feature.atcommand_suggestions", "on"));
        var groups = PlayerGroupDb.Load(TestData.Paths);
        // "famep" is only in the aliases of addfame
        var text = AtCommandSuggestions.Suggest(bc, groups, "famep", _ => true, "M")!;
        Assert.Equal("M\nfamepoint famepoints ", text);
        // "e" matches far more than ten: the prefix matches (commands, then aliases) and then the first matches inside a
        // name fill the ten places
        var words = AtCommandSuggestions.Suggest(bc, groups, "e", _ => true, "M")!.Split('\n')[1].TrimEnd().Split(' ');
        Assert.Equal(AtCommandSuggestions.MaxSuggestions, words.Length);
        var starts = words.TakeWhile(w => w.StartsWith('e')).Count();
        Assert.True(starts is > 0 and < AtCommandSuggestions.MaxSuggestions);
        Assert.All(words.Skip(starts), w => Assert.True(w.IndexOf('e', StringComparison.Ordinal) > 0));
        var commands = AtCommandSuggestions.AtCommandDbOrder.Where(n => n.StartsWith('e')).ToList();
        Assert.Equal(commands, words.Take(commands.Count)); // atcommand_db first
        Assert.Contains("eqclone", words.Skip(commands.Count).Take(starts - commands.Count)); // then the aliases (cloneequip)
    }
}
