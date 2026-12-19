// The test classes run in parallel (xunit's default: one collection per class). The shared ScriptEnvironment
// (ScriptTestEnv) allows that: its string table takes a lock for every add and search, and every parse into it goes
// through ScriptTestEnv.WithParser, one at a time, because a parse rewrites the label entries of str_data while it runs
// (ScriptParser.D). The classes that change the shared environment some other way are in SharedEnvWriters below.

namespace RoServer.Scripting.Tests;

/// <summary>
/// Classes that write to ScriptTestEnv.Env outside ScriptTestEnv.WithParser: an ItemScriptRunner or
/// AchievementScriptRunner on the shared environment parses under the runner's own lock (UnitCommandTests,
/// M5CommandTests), and ExecutorTests adds a function to UserFunctions, a plain Dictionary the other tests' callfunc
/// reads. xunit runs this collection after the parallel ones, with nothing beside it.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SharedEnvWriters
{
    public const string Name = "ScriptTestEnv writers outside its lock";
}
