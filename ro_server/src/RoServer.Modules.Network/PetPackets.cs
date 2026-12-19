// The pet packets of the map server (clif_parse_CatchPet, clif_parse_PetMenu, clif_parse_ChangePetName,
// clif_parse_SelectEgg, clif_parse_SendEmotion, clif_parse_pet_evolution and
// clif_parse_configuration (all its types, World/PlayerConfiguration.cs); upstream/rathena/src/map/clif.cpp:14713-14773, 21920-21933, 17726-17764, commit 1c33058).
// Each runs on the player's map queue (Register adds the routes); the work is in RoServer.Core/Units/PetPort.cs. Written for ro_server.
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static class PetPackets
{
    /// <summary>Adds the routes (MapServer.Routes.cs); each job runs only while the player is on the map.</summary>
    public static void Register(MapPacketRouter r, GameWorld world)
    {
        r
            .OnMapActor(CzTrycaptureMonster.PacketId, JobGuard.OnMap, c =>
            {
                var target = (int)CzTrycaptureMonster.Decode(c.Bytes).TargetAid;
                return map => PetPort.CatchEnd(map, c.Player, target, world.Data);
            })
            .OnMapActor(CzCommandPet.PacketId, JobGuard.OnMap, c =>
            {
                var menu = CzCommandPet.Decode(c.Bytes).Type;
                return map => PetPort.Menu(map, c.Player, menu, world.Data);
            })
            .OnMapActor(CzRenamePet.PacketId, JobGuard.OnMap, c =>
            {
                var name = Encoding.Latin1.GetString(CzRenamePet.Decode(c.Bytes).Name);
                return map => PetPort.ChangeName(map, c.Player, name, world.Data);
            })
            .OnMapActor(CzSelectPetegg.PacketId, JobGuard.OnMap, c =>
            {
                var index = CzSelectPetegg.Decode(c.Bytes).Index - 2;
                return _ => PetPort.SelectEgg(c.Player, index, world.Data, world.NewUnitId);
            })
            .OnMapActor(CzPetAct.PacketId, JobGuard.OnMap, c =>
            {
                var act = CzPetAct.Decode(c.Bytes).Data;
                return map => { if (PetPort.PetOf(c.Player) is { Map: not null } pd && pd.Map == map) PetPort.Emotion(map, pd, act); };
            })
            .OnMapActor(CzPetEvolution.PacketId, JobGuard.OnMap, c =>
            {
                var egg = (int)CzPetEvolution.Decode(c.Bytes).EvolvedPetEggId;
                return map => PetPort.Evolve(map, c.Player, egg, world.Data);
            })
            .OnMapActor(CzConfig.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzConfig.Decode(c.Bytes);
                // clif_parse_configuration: every type (RoServer.Core/World/PlayerConfiguration.cs)
                return _ => PlayerConfiguration.Set(c.Player, x.ConfigType, x.Enabled != 0, world.Data);
            });
    }
}
