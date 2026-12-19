// The names of rAthena's atcommands, for atcommand_exists and the "Unknown Command" check of is_atcommand.
// Ported from rathena src/map/atcommand.cpp:11501-11816 (atcommand_basecommands: the atcommand_base[] names of
// ACMD_DEF / ACMD_DEF2 / ACMD_DEFR / ACMD_DEF2R, in that order) and 11837-11840 atcommand_exists (atcommand_db is a
// stridb: names compare without case) (commit 1c33058), GPL-3.0.
// src/custom/atcommand_def.inc adds nothing in that commit. The list is rAthena's, not ro_server's: a command that
// rAthena has and Modules.Gm/GmCommands.cs does not still "exists" (GmCommands answers it with msg 153 itself).
namespace RoServer.Core.Data;

public static class AtCommandNames
{
    /// <summary>The names in atcommand_basecommands order.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        "mapmove", "where", "jumpto", "jump", "who", "who2", "who3", "whomap", "whomap2", "whomap3", "whogm", "save",
        "load", "speed", "storage", "guildstorage", "option", "hide", "resetcooltime", "jobchange", "kill", "alive",
        "kami", "kamib", "kamic", "lkami", "heal", "healap", "item", "item2", "itembound", "itembound2", "itemreset",
        "clearstorage", "cleargstorage", "clearcart", "baselevelup", "joblevelup", "help", "pvpoff", "pvpon", "gvgoff",
        "gvgon", "model", "go", "monster", "monstersmall", "monsterbig", "killmonster", "killmonster2", "refine",
        "grade", "produce", "memo", "gat", "displaystatus", "statuspoint", "traitpoint", "skillpoint", "zeny", "str",
        "agi", "vit", "int", "dex", "luk", "pow", "sta", "wis", "spl", "con", "crt", "guildlevelup", "makeegg",
        "hatch", "petfriendly", "pethungry", "petrename", "recall", "night", "day", "doom", "doommap", "raise",
        "raisemap", "kick", "kickall", "allskill", "questskill", "lostskill", "spiritball", "soulball", "party",
        "guild", "breakguild", "agitstart", "agitend", "mapexit", "idsearch", "broadcast", "localbroadcast",
        "recallall", "reload", "reloaditemdb", "reloadcashdb", "reloadmobdb", "reloadskilldb", "reloadscript",
        "reloadatcommand", "reloadbattleconf", "reloadstatusdb", "reloadpcdb", "reloadmotd", "reloadquestdb",
        "reloadmsgconf", "reloadinstancedb", "reloadachievementdb", "reloadattendancedb", "reloadbarterdb",
        "reloadlogconf", "partysharelvl", "mapinfo", "dye", "hair_style", "hair_color", "stat_all", "trait_all",
        "char_block", "ban", "char_ban", "char_unblock", "unban", "char_unban", "mount_peco", "guildspy", "partyspy",
        "clanspy", "repairall", "guildrecall", "partyrecall", "nuke", "shownpc", "hidenpc", "loadnpc", "unloadnpc",
        "reloadnpcfile", "servertime", "jail", "unjail", "jailfor", "jailtime", "disguise", "undisguise", "email",
        "effect", "follow", "addwarp", "skillon", "skilloff", "killer", "npcmove", "killable", "dropall", "stockall",
        "storeall", "skillid", "useskill", "displayskill", "displayskillcast", "displayskillunit", "snow", "sakura",
        "clouds", "clouds2", "fog", "fireworks", "leaves", "summon", "adjgroup", "trade", "send", "setbattleflag",
        "unmute", "clearweather", "uptime", "changesex", "changecharsex", "mute", "refresh", "refreshall", "identify",
        "identifyall", "gmotd", "misceffect", "mobsearch", "cleanmap", "cleanarea", "npctalk", "pettalk", "users",
        "reset", "skilltree", "marry", "divorce", "sound", "undisguiseall", "disguiseall", "changelook", "autoloot",
        "autolootitem", "autoloottype", "mobinfo", "exp", "version", "mutearea", "rates", "iteminfo", "whodrops",
        "whereis", "mapflag", "me", "monsterignore", "fakename", "size", "showexp", "showzeny", "showdelay",
        "autotrade", "changegm", "changeleader", "partyoption", "invite", "duel", "leave", "accept", "reject", "clone",
        "slaveclone", "evilclone", "tonpc", "commands", "noask", "request", "homlevel", "homevolution", "hommutate",
        "makehomun", "homfriendly", "homhungry", "homtalk", "hominfo", "homstats", "homshuffle", "showmobs",
        "feelreset", "hatereset", "auction", "mail", "ksprotection", "allowks", "cash", "points", "agitstart2",
        "agitend2", "resetskill", "resetstat", "storagelist", "cartlist", "itemlist", "stats", "delitem",
        "charcommands", "font", "accinfo", "set", "undisguiseguild", "disguiseguild", "sizeall", "sizeguild",
        "addperm", "rmvperm", "unloadnpcfile", "cart", "mount2", "join", "channel", "fontcolor", "langtype", "vip",
        "showrate", "fullstrip", "costume", "cloneequip", "clonestat", "bodystyle", "adopt", "agitstart3", "agitend3",
        "limitedsale", "changedress", "camerainfo", "resurrect", "setquest", "erasequest", "completequest",
        "checkquest", "refineui", "stylist", "addfame", "enchantgradeui", "roulette", "setcard", "macrochecker",
    ];

    private static readonly HashSet<string> Names = new(All, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// ro_server's own commands (not rAthena's, written for ro_server): the L2 plugin folders (Game API 0.55,
    /// Modules.Gm/GmCommands.Plugins.cs) and the rates (GmCommands.Rates.cs). They exist for groups.yml and is_atcommand like rAthena's names, so a group can
    /// be given them, a plugin cannot take them and nobody chats them by mistake; @commands does not list them.
    /// </summary>
    public static IReadOnlyList<string> RoServerOnly { get; } = ["plugins", "loadplugin", "reloadplugin", "unloadplugin", "exprate", "droprate"];

    private static readonly HashSet<string> OwnNames = new(RoServerOnly, StringComparer.OrdinalIgnoreCase);

    /// <summary>atcommand_exists(name): the name (no @ or #, no alias) is one of rAthena's commands, or RoServerOnly.</summary>
    public static bool Exists(string name) => Names.Contains(name) || OwnNames.Contains(name);

    public static int Count => Names.Count;
}
