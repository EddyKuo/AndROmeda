// Code review round 4 (docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §2.3), R4-3: a per-player cloak entry
// of an older Player.CloakSession (a relog or a map change ended it, pc.cpp:7035-7036) stayed in Npc.CloakToggled
// until the NPC's own cloak changed for the whole map. CloakListed now removes such an entry when it reads it.
using System.Collections.Concurrent;
using System.Reflection;
using RoServer.Core.Data;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

public sealed class CodeReview4Tests
{
    private static Player NewPlayer() => new(new FakeClient(), 2_000_123, 0, new CharacterRow
    {
        CharId = 150123, AccountId = 2_000_123, Name = "Cloak", LastMap = "prt", LastX = 5, LastY = 5, SaveMap = "prt",
        Hp = 100, MaxHp = 100,
    });

    private static ConcurrentDictionary<int, long> Toggled(Npc nd) =>
        (ConcurrentDictionary<int, long>)typeof(Npc).GetProperty("CloakToggled", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(nd)!;

    private static void Invoke(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);

    [Fact]
    public void AStaleCloakEntryIsRemovedWhenItIsRead()
    {
        var nd = new Npc(new NpcSpawn { Subtype = NpcSubtype.Script, Map = "prt", X = 5, Y = 5, Name = "Shadow"u8.ToArray(), ExName = "Shadow", Class = 111 }, 110_000_001);
        var p = NewPlayer();
        Invoke(nd, "SetCloakListed", p, true); // cloakoffnpcself on an NPC that is not cloaked: listed for p
        Assert.True(nd.IsCloakedFor(p));
        Assert.True(Toggled(nd).ContainsKey(p.AccountId));

        Invoke(p, "NewCloakSession"); // a map change or a relog: sd->cloaked_npc is empty again
        Assert.False(nd.IsCloakedFor(p));
        Assert.False(Toggled(nd).ContainsKey(p.AccountId)); // before R4-3 the old entry stayed

        Invoke(nd, "SetCloakListed", p, true); // a new entry under the current session is kept
        Assert.True(nd.IsCloakedFor(p));
        Assert.True(Toggled(nd).ContainsKey(p.AccountId));
    }
}
