// Connects the instance manager (Core/Instances) to the NPC runtime: copies of script NPCs run their source's
// script, OnInstanceInit / OnInstanceDestroy run without a player, the 'name variables go with the instance
// (written for ro_server; what each step follows in rathena is cited in InstanceManager.cs and NpcRuntime.Instances.cs).
using RoServer.Core.Instances;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Bootstrap;

public static class InstanceSetup
{
    /// <summary>Called by NpcSetup.Load once the runtime exists. maps gives rathena's map ids (instance map names).</summary>
    public static void Connect(GameWorld world, NpcRuntime runtime, MapCatalog maps, Action<string> log)
    {
        var mgr = world.Instances;
        mgr.MapIdOf = name => maps.Find(name)?.Id ?? -1;
        mgr.Scripts = new Scripts(runtime);
        mgr.Log = log;
    }

    private sealed class Scripts(NpcRuntime runtime) : IInstanceScripts
    {
        public void Duplicated(Npc source, Npc copy, int instanceId)
        {
            if (runtime.Npc(source.Id) is not { } e) return; // the source is disabled (dev mode) or has no script
            runtime.Register(new NpcScriptEntry(copy.Id, copy.ExName, e.Name, e.Code)); // npc_parse_duplicate: w3 = "name::dup_..."
        }

        public void RunLabel(Npc npc, string label) => runtime.RunDetached(npc.Id, label);

        public void Removed(Npc npc) => runtime.Unregister(npc.Id);

        public void Destroyed(int instanceId) => runtime.DropInstance(instanceId);
    }
}
