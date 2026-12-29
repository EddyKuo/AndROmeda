// Which caller may use which operation (P8, §5.11). Operation names are
// "Group.Operation". Anything not listed is allowed for System only.
namespace RoServer.GameApi;

public static class Permissions
{
    /// <summary>Scripts, new content, GMs of level 10+ and MCP control or admin (the M2 write operations).</summary>
    private static bool ScriptGmOrControl(Caller c) => c.Kind is CallerKind.NpcScript or CallerKind.Content
                                                      || (c.Kind == CallerKind.Gm && c.GmLevel >= 10)
                                                      || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control);

    private static readonly Dictionary<string, Func<Caller, bool>> Rules = new()
    {
        ["Dialog.*"] = c => c.Kind is CallerKind.System or CallerKind.NpcScript or CallerKind.Content,
        ["Player.Get"] = _ => true,
        ["Player.GetByName"] = _ => true,
        ["Player.Online"] = _ => true,
        ["Player.CharOfAccount"] = _ => true,
        ["Player.IdleSeconds"] = _ => true,
        ["Movement.Warp"] = c => c.Kind is CallerKind.System or CallerKind.NpcScript or CallerKind.Content
                                 || (c.Kind == CallerKind.Gm && c.GmLevel >= 10)
                                 || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control),
        ["Movement.WarpPlayer"] = ScriptGmOrControl,
        // GM 10+ since live batch 27: @save (ACMD_FUNC(save), atcommand.cpp:954-972) answered msg 81 before
        ["Movement.SetSavePoint"] = c => c.Kind is CallerKind.System or CallerKind.NpcScript or CallerKind.Content
                                         || (c.Kind == CallerKind.Gm && c.GmLevel >= 10)
                                         || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control),
        ["Inventory.Count"] = _ => true,
        ["Inventory.FindItem"] = _ => true,
        ["Inventory.CheckWeight"] = _ => true,
        ["Inventory.Give"] = c => c.Kind is CallerKind.NpcScript or CallerKind.Content
                                  || (c.Kind == CallerKind.Gm && c.GmLevel >= 10)
                                  || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control),
        ["Inventory.Take"] = c => c.Kind is CallerKind.NpcScript or CallerKind.Content
                                  || (c.Kind == CallerKind.Gm && c.GmLevel >= 10)
                                  || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control),
        ["Player.GetDetail"] = _ => true,
        ["Player.ReadParam"] = _ => true,
        ["Player.HasPermission"] = _ => true,
        // permission_add / permission_remove and @addperm / @rmvperm (groups.yml decides who may type those)
        ["Player.SetPermission"] = ScriptGmOrControl,
        ["Player.Heal"] = ScriptGmOrControl,
        ["Player.HealAsCommand"] = ScriptGmOrControl, // @heal; checked as Player.Heal before 0.45, same rule
        ["Player.HealAp"] = ScriptGmOrControl,
        ["Player.Kill"] = ScriptGmOrControl,
        ["Player.Revive"] = ScriptGmOrControl,
        ["Player.SetBaseLevel"] = ScriptGmOrControl,
        ["Player.SetJobLevel"] = ScriptGmOrControl,
        ["Player.AddZeny"] = ScriptGmOrControl,
        ["Player.AdjustAllStats"] = ScriptGmOrControl,
        ["Player.AdjustAllTraits"] = ScriptGmOrControl,
        ["Player.CloneStats"] = ScriptGmOrControl,
        ["Player.AdjustStat"] = ScriptGmOrControl,
        ["Player.ToggleKillable"] = ScriptGmOrControl,
        ["Player.ToggleNoAsk"] = c => c.Kind == CallerKind.Gm || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control), // a player command (groups.yml group 0)
        ["Player.ResetFeelHate"] = ScriptGmOrControl,
        ["Player.ResetItems"] = ScriptGmOrControl,
        ["Player.AddFame"] = ScriptGmOrControl,
        ["Player.FameRank"] = _ => true,
        ["Monster.Find"] = _ => true,
        ["Monster.SearchName"] = _ => true,
        ["Monster.List"] = _ => true,
        ["Monster.ShowOnMinimap"] = ScriptGmOrControl,
        ["Monster.Spawn"] = ScriptGmOrControl,
        ["Monster.Clone"] = ScriptGmOrControl,
        ["Monster.CountSlaves"] = _ => true,
        ["Monster.KillAll"] = ScriptGmOrControl,
        ["Monster.KillScripted"] = ScriptGmOrControl,
        ["Monster.KillEverything"] = ScriptGmOrControl,
        ["Monster.CountByEvent"] = _ => true,
        ["Monster.Template"] = _ => true,
        ["World.UsersInArea"] = _ => true,
        ["Inventory.ItemInfo"] = _ => true,
        ["Inventory.ItemLink"] = _ => true,
        ["World.GetMapFlag"] = _ => true,
        ["World.GetSkillDamageMapFlag"] = _ => true,
        ["World.SetMapFlag"] = ScriptGmOrControl,
        ["Broadcast.*"] = ScriptGmOrControl,
        ["World.GetMap"] = _ => true,
        // @mapinfo is only in groups.yml's admin group; it lists player positions and chat room passwords, so GM chat
        // (groups.yml decides who types it) and MCP Control+, not scripts or MCP Observe. Since 0.43.
        ["World.MapReport"] = c => c.Kind == CallerKind.Gm || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control),
        ["World.Info"] = _ => true,
        // @reloadbarterdb (groups.yml: Admin only, through all_commands)
        ["World.ReloadBarterDb"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Gm && c.GmLevel >= 10) || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        ["World.BattleFlag"] = _ => true,
        ["World.JobMapId"] = _ => true,
        ["World.JobCanEnterMap"] = _ => true,
        ["Movement.MapWarp"] = ScriptGmOrControl,
        ["Status.AddModifier"] = c => c.Kind is CallerKind.NpcScript or CallerKind.Content,
        ["Status.AddAutoBonus"] = c => c.Kind is CallerKind.NpcScript or CallerKind.Content,
        ["Status.AddPetAutoBonus"] = c => c.Kind is CallerKind.NpcScript or CallerKind.Content,
        ["Status.ItemHeal"] = c => c.Kind is CallerKind.NpcScript or CallerKind.Content,
        ["Status.PercentHeal"] = ScriptGmOrControl,
        ["Status.AreaPercentHeal"] = ScriptGmOrControl,
        ["Skill.ItemSkill"] = c => c.Kind is CallerKind.NpcScript or CallerKind.Content,
        ["Npc.*"] = c => c.Kind is CallerKind.System or CallerKind.NpcScript or CallerKind.Content,
        ["Npc.Get"] = _ => true,
        ["Npc.Find"] = _ => true,
        // @shownpc / @hidenpc (atcommand.cpp:5302-5352) call npc_enable like enablenpc / disablenpc
        ["Npc.SetView"] = c => c.Kind == CallerKind.System || ScriptGmOrControl(c),
        ["Admin.Kick"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Gm && c.GmLevel >= 10) || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        ["Admin.Who"] = c => c.Kind is CallerKind.System or CallerKind.Gm or CallerKind.Mcp,
        ["Admin.CommandList"] = c => c.Kind is CallerKind.System or CallerKind.Gm or CallerKind.Mcp,
        ["Admin.MacroChecker"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Gm && c.GmLevel >= 10) || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        ["Admin.StartMacroDetector"] = ScriptGmOrControl,
        // Item windows (ItemUi.cs): opening a window and acting in it change the subject's items. Reads are listed one by one.
        ["ItemUi.*"] = ScriptGmOrControl,
        // Random options and roulette (ItemUi.RandomOption.cs, ItemUi.Roulette.cs): reads for everyone
        ["ItemUi.GetEquipOptions"] = _ => true,
        ["ItemUi.RollGroup"] = _ => true,
        ["ItemUi.GetRoulettePoints"] = _ => true,
        ["ItemUi.OpenEnchantGroup"] = _ => true,
        ["Admin.Hide"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Gm && c.GmLevel >= 10) || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        ["Admin.Trade"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Gm && c.GmLevel >= 10) || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        ["Admin.Refresh"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Gm && c.GmLevel >= 10) || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        ["Admin.RefreshAll"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Gm && c.GmLevel >= 10) || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        ["Admin.Mute"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Gm && c.GmLevel >= 10) || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        ["Admin.Unmute"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Gm && c.GmLevel >= 10) || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        ["Admin.MuteArea"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Gm && c.GmLevel >= 10) || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        // @jail / @jailfor / @unjail (0.56); @jailtime is a group 0 command (conf/groups.yml), a read for everyone
        ["Admin.Jail"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Gm && c.GmLevel >= 10) || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        ["Admin.JailTime"] = _ => true,
        // M3 quests and storage (QuestsStorage.cs): reads for everyone, changes for scripts, content, GMs 10+ and MCP control
        ["Quest.*"] = ScriptGmOrControl,
        ["Quest.State"] = _ => true,
        ["Quest.Get"] = _ => true,
        ["Quest.Exists"] = _ => true,
        // test tooling (server MCP quest_progress): never for players, scripts or GMs
        ["Quest.SetProgress"] = c => c.Kind == CallerKind.System || (c.Kind == CallerKind.Mcp && c.Mcp == McpLevel.Admin),
        ["Storage.Open"] = ScriptGmOrControl,
        ["Storage.Items"] = _ => true,
        // Instances (Instances.cs): reads for everyone; create/destroy/enter/warp for scripts, content, GMs 10+ and MCP control
        ["Instance.*"] = ScriptGmOrControl,
        // Guilds (Guilds.cs): reads for everyone; guildskill changes the subject's guild.
        ["Guild.Get"] = _ => true,
        ["Guild.Find"] = _ => true,
        ["Guild.IdOf"] = _ => true,
        ["Guild.Members"] = _ => true,
        ["Guild.SkillLevel"] = _ => true,
        ["Guild.SkillUp"] = ScriptGmOrControl,
        ["Guild.ChangeLevel"] = ScriptGmOrControl,
        ["Guild.Create"] = ScriptGmOrControl,
        // @breakguild is a groups.yml group 1 ("Super Player", level 0) command, so any GM-chat caller may break its own
        // guild (guild_break only acts on the subject's guild with the master's name and no other members; who may type
        // the command, or run it on another character with #, is groups.yml's call in MapServer). Scripts, content and
        // MCP Control+ as before (ScriptGmOrControl); MCP Observe still may not. Since 0.43.
        ["Guild.Break"] = c => ScriptGmOrControl(c) || c.Kind == CallerKind.Gm,
        ["Guild.ChangeGm"] = ScriptGmOrControl,
        ["Guild.HasPermission"] = _ => true,
        ["Guild.GiveExp"] = ScriptGmOrControl,
        ["Guild.OpenStorage"] = ScriptGmOrControl,
        ["Guild.StorageLog"] = ScriptGmOrControl,
        ["Guild.StorageItems"] = _ => true,
        ["Castle.Get"] = _ => true,
        ["Castle.Name"] = _ => true,
        ["Castle.GetData"] = _ => true,
        ["Castle.SetData"] = ScriptGmOrControl,
        ["Castle.AgitStart"] = ScriptGmOrControl,
        ["Castle.AgitEnd"] = ScriptGmOrControl,
        ["Castle.AgitActive"] = _ => true,
        ["Castle.FlagEmblem"] = ScriptGmOrControl,
        ["Castle.SpawnGuardian"] = ScriptGmOrControl,
        ["Castle.GuardianInfo"] = _ => true,
        ["Castle.RespawnGuild"] = ScriptGmOrControl,
        ["Guild.Alliance"] = _ => true,
        ["Guild.RequestInfo"] = ScriptGmOrControl,
        ["Instance.OfNpc"] = _ => true,
        ["Instance.OfSubject"] = _ => true,
        ["Instance.MapName"] = _ => true,
        ["Instance.NpcName"] = _ => true,
        ["Instance.CheckParty"] = _ => true,
        ["Instance.CheckGuild"] = _ => true,
        ["Instance.CheckClan"] = _ => true,
        ["Instance.Info"] = _ => true,
        ["Instance.LiveInfo"] = _ => true,
        ["Instance.List"] = _ => true,
        // M5 systems (M5Systems.cs): reads for everyone, changes for scripts, content, GMs 10+ and MCP control
        ["Achievement.*"] = ScriptGmOrControl,
        ["Achievement.Exists"] = _ => true,
        ["Achievement.Info"] = _ => true,
        ["Achievement.Get"] = _ => true,
        ["CashShop.*"] = ScriptGmOrControl,
        ["CashShop.GetPoints"] = _ => true,
        // the player's own purchase arrives as a System call from the packet handler
        ["CashShop.Buy"] = c => c.Kind is CallerKind.NpcScript or CallerKind.Content || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control),
        ["Bank.*"] = c => c.Kind is CallerKind.NpcScript or CallerKind.Content || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control),
        ["Bank.Balance"] = _ => true,
        ["Clan.*"] = ScriptGmOrControl,
        ["Clan.Get"] = _ => true,
        ["Clan.Of"] = _ => true,
        ["Family.*"] = ScriptGmOrControl,
        ["Family.Get"] = _ => true,
        // Homunculi and mercenaries (Companions.cs): writes for scripts, GMs and MCP control; reads for everyone
        ["Homunculus.*"] = ScriptGmOrControl,
        ["Homunculus.Get"] = _ => true,
        ["Mercenary.*"] = ScriptGmOrControl,
        ["Mercenary.Get"] = _ => true,
        // Pets (Pets.cs): writes for scripts, GMs 10+ and MCP control; reads for everyone
        ["Pet.*"] = ScriptGmOrControl,
        // Cart, vending, buying stores, mail and refining (Market.cs): reads for everyone; changes for scripts, content, GMs 10+ and MCP control
        ["Market.*"] = ScriptGmOrControl,
        ["Market.GetCart"] = _ => true,
        ["Market.GetVending"] = _ => true,
        ["Market.GetBuyingStore"] = _ => true,
        ["Market.Autotrade"] = c => c.Kind == CallerKind.Gm || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control), // a player command (groups.yml group 0)
        ["Market.GetEquip"] = _ => true,
        ["Market.RefineChance"] = _ => true,
        ["Market.Inbox"] = c => c.Kind is CallerKind.NpcScript or CallerKind.Content || (c.Kind == CallerKind.Gm && c.GmLevel >= 10)
                                || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control),
        ["Pet.GetInfo"] = _ => true,
        // Parties and friends (Social.cs): reads for everyone; party changes act for the subject
        ["Party.*"] = ScriptGmOrControl,
        ["Party.Get"] = _ => true,
        ["Party.Of"] = _ => true,
        ["Party.Find"] = _ => true,
        ["Party.IsLeader"] = _ => true,
        ["Friend.List"] = _ => true,
        // Jobs, skills and status changes (Skills.cs): reads for everyone; changes for scripts, content, GMs 10+ and MCP control
        ["Skill.*"] = ScriptGmOrControl,
        ["Skill.GetSkills"] = _ => true,
        ["Skill.GetStatuses"] = _ => true,
        // Script variables (Variables.cs): reads for everyone (character scopes need a subject); writes for scripts, content, GMs 10+ and MCP control
        ["Variables.*"] = ScriptGmOrControl,
        ["Variables.Get"] = _ => true,
        // Units for script commands (Units.cs): reads for everyone (player reads need a subject); the rest for scripts, content, GMs 10+ and MCP control
        ["Unit.*"] = ScriptGmOrControl,
        ["Unit.GetPcBlock"] = _ => true,
        ["Unit.GetData"] = _ => true,
        ["Unit.GetElemental"] = _ => true,
        ["Unit.GroupLevel"] = _ => true,
        ["Unit.CountRental"] = _ => true,
        ["Unit.IsNpcCloaked"] = _ => true,
        ["Unit.EquippedCount"] = _ => true,
        ["Unit.IsEquipped"] = _ => true,
        ["Unit.EquipCard"] = _ => true,
        ["Unit.ItemDetail"] = _ => true,
        ["Unit.Options"] = _ => true,
        ["Unit.WallExists"] = _ => true,
        ["Unit.JobName"] = _ => true,
        ["Unit.JobOfMapId"] = _ => true,
        ["Unit.GetCell"] = _ => true,
        ["Unit.BaseExpRatio"] = _ => true,
        ["Unit.GetLook"] = _ => true,
        ["Unit.HasHatEffect"] = _ => true,
        ["Unit.ReputationPoints"] = _ => true,
        ["Unit.Identify"] = _ => true,
        ["Unit.MercenaryFaith"] = _ => true,
        ["Unit.BrokenItem"] = _ => true,
        ["Unit.FreeCell"] = _ => true,
        ["Unit.CountItemExact"] = _ => true,
        ["Unit.InventoryList"] = _ => true,
        ["Unit.NeededStatusPoints"] = _ => true,
        ["Unit.CheckSkill"] = _ => true,
        ["Unit.SkillId"] = _ => true,
        ["Variables.GetText"] = _ => true,
        ["Variables.GetArray"] = _ => true,
        // Duels (PvpBattle.cs): the @duel family for GMs (groups.yml gives it to no player group) and MCP control
        ["Duel.Command"] = c => (c.Kind == CallerKind.Gm) || (c.Kind == CallerKind.Mcp && c.Mcp >= McpLevel.Control),
        ["Duel.DuelOf"] = _ => true,
        // Battlegrounds and NPC waiting rooms (PvpBattle.cs): reads for everyone; the rest for scripts, content, GMs 10+ and MCP control
        ["Battleground.*"] = ScriptGmOrControl,
        ["Battleground.Members"] = _ => true,
        ["Battleground.AreaUsers"] = _ => true,
        ["Battleground.Info"] = _ => true,
        ["Battleground.TeamOf"] = _ => true,
        ["WaitingRoom.*"] = ScriptGmOrControl,
        ["WaitingRoom.Users"] = _ => true,
        ["WaitingRoom.State"] = _ => true,
    };

    public static IReadOnlyCollection<string> Operations => Rules.Keys;

    /// <summary>
    /// The groups of IGameApi that serve the operations of older groups (Game API 0.45): Social has the Party and Friend
    /// operations, Economy the CashShop and Bank ones. The operations keep their old names, so a declaration of "Social"
    /// covers "Party.*" and "Friend.*" (R6-4).
    /// </summary>
    private static IReadOnlyDictionary<string, string[]> Aliases { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Social"] = ["Party", "Friend"],
        ["Economy"] = ["CashShop", "Bank"],
    };

    /// <summary>The operation groups of the table ("Player", "Inventory", ...) and the aliases: what a plugin can declare.</summary>
    public static IReadOnlySet<string> Groups { get; } = Rules.Keys.Select(k => k[..k.IndexOf('.')]).Concat(Aliases.Keys).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Every "Group.Operation" of IGameApi, by reflection: the methods of each group's interface and of the interfaces it
    /// extends that take a CallContext first and answer an ApiResult, named after the group that declares the interface
    /// (Party.Get inside Social), an *Async twin (PRD §5.12) under its blocking twin's name. The same list
    /// tests/RoServer.GameApi.Tests/ApiOperations.cs walks; the rules of the table are names too.
    /// </summary>
    private static IReadOnlySet<string> KnownOperations => KnownOps.Value;

    private static readonly Lazy<HashSet<string>> KnownOps = new(() =>
    {
        var groups = typeof(IGameApi).GetProperties().Where(p => p.PropertyType != typeof(IGameEvents)).ToList();
        var ops = new HashSet<string>(Rules.Keys.Where(k => !k.EndsWith(".*", StringComparison.Ordinal)), StringComparer.Ordinal);
        foreach (var g in groups)
            foreach (var m in new[] { g.PropertyType }.Concat(g.PropertyType.GetInterfaces()).SelectMany(t => t.GetMethods()))
            {
                var ps = m.GetParameters();
                if (ps.Length == 0 || ps[0].ParameterType != typeof(CallContext) || !ReturnsResult(m.ReturnType)) continue;
                var group = groups.FirstOrDefault(p => p.PropertyType == m.DeclaringType)?.Name ?? g.Name;
                ops.Add($"{group}.{(m.Name.EndsWith("Async", StringComparison.Ordinal) ? m.Name[..^5] : m.Name)}");
            }
        return ops;
    });

    private static bool ReturnsResult(Type t)
    {
        if (t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(Task<>) || t.GetGenericTypeDefinition() == typeof(ValueTask<>)))
            t = t.GetGenericArguments()[0];
        return t == typeof(ApiResult) || (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ApiResult<>));
    }

    public static bool Allowed(Caller caller, string operation)
    {
        if (caller.Kind == CallerKind.System) return true;
        if (caller.Kind == CallerKind.Plugin) return PluginAllowed(caller, operation);
        if (Rules.TryGetValue(operation, out var rule)) return rule(caller);
        var group = operation.Split('.')[0] + ".*";
        return Rules.TryGetValue(group, out var g) && g(caller);
    }

    /// <summary>
    /// A plugin (917-plugin-platform-architecture.md §7): only the areas it declared, and there what content may do, or for
    /// a command (GmLevel set) also what the GM who typed it may do.
    /// </summary>
    private static bool PluginAllowed(Caller caller, string operation) =>
        Declares(caller.PluginGrants, operation)
        && (Allowed(caller with { Kind = CallerKind.Content }, operation)
            || (caller.GmLevel > 0 && Allowed(caller with { Kind = CallerKind.Gm }, operation)));

    /// <summary>
    /// Whether a plugin's declaration covers "Group.Operation": "*", the group ("Player" or "Player.*") or the operation
    /// itself. Dialog is always covered: a plugin's NPC clicks open and close the dialog through it.
    /// </summary>
    public static bool Declares(IReadOnlyList<string>? grants, string operation)
    {
        var dot = operation.IndexOf('.');
        var group = dot < 0 ? operation : operation[..dot];
        if (group == "Dialog") return true;
        foreach (var g in grants ?? [])
        {
            if (g == "*" || Covers(g, group, operation)) return true;
            // "Social", "Social.*" or "Social.Get" for Party.Get (Aliases)
            var gDot = g.IndexOf('.');
            if (Aliases.TryGetValue(gDot < 0 ? g : g[..gDot], out var targets) && targets.Contains(group)
                && Covers(gDot < 0 ? group : group + g[gDot..], group, operation)) return true;
        }
        return false;
    }

    private static bool Covers(string grant, string group, string operation) =>
        grant == operation || grant == group
        || (grant.Length == group.Length + 2 && grant.EndsWith(".*", StringComparison.Ordinal) && grant.StartsWith(group, StringComparison.Ordinal));

    /// <summary>
    /// Why a declared entry is not one (null when it is): "*", a group of the table or an alias, "Group.*" or
    /// "Group.Operation" of an operation the Game API has.
    /// </summary>
    public static string? CheckGrant(string grant)
    {
        if (grant == "*") return null;
        var dot = grant.IndexOf('.');
        var group = dot < 0 ? grant : grant[..dot];
        if (!Groups.Contains(group)) return $"'{grant}': no Game API group '{group}' (one of {string.Join(", ", Groups.Order(StringComparer.Ordinal))})";
        if (dot < 0 || grant[(dot + 1)..] == "*") return null;
        var op = grant[(dot + 1)..];
        if (op.Length == 0 || !op.All(char.IsAsciiLetterOrDigit))
            return $"'{grant}': Group, Group.* or Group.Operation expected";
        // the operation must exist (R6-4): a typo would otherwise declare nothing without a word
        var targets = Aliases.TryGetValue(group, out var t) ? t : [group];
        if (!targets.Any(g => KnownOperations.Contains($"{g}.{op}")))
            return $"'{grant}': no operation '{op}' in the Game API group '{group}'";
        return null;
    }
}
