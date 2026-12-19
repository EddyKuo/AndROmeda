// The weather effects of a map. Ported from rathena src/map/clif.cpp:1583-1618 clif_weather_check (commit 1c33058),
// GPL-3.0; the map flags are e_mapflag (map.hpp:633-642) and the effects e_special_effects (script.hpp:928-1282).
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.World;

public static class Weather
{
    /// <summary>MF_SNOW, MF_FOG, MF_SAKURA, MF_LEAVES, MF_CLOUDS, MF_CLOUDS2, MF_FIREWORKS.</summary>
    public const int Snow = 16, Fog = 17, Sakura = 18, Leaves = 19, Clouds = 23, Clouds2 = 24, Fireworks = 25;

    private const int EfSnow = 162, EfSakura = 163, EfCloud3 = 233, EfPokjuk = 297, EfThrowItem2 = 299, EfPokjukSound = 301,
        EfMaple = 333, EfCloud4 = 515, EfCloud5 = 516;

    /// <summary>clif_weather_check: the map's weather to the player alone (clif_specialeffect_single).</summary>
    public static void Check(MapInstance map, Player sd)
    {
        if (map.World?.MapFlags is not { } flags) return;
        bool On(int flag) => flags.On(map.Name, flag);
        void Effect(int type) => sd.Send(new ZcNotifyEffect2 { Aid = (uint)sd.Id, EffectId = (uint)type });
        if (On(Snow)) Effect(EfSnow);
        if (On(Clouds)) Effect(EfCloud3);
        if (On(Clouds2)) Effect(EfCloud5);
        if (On(Fog)) Effect(EfCloud4);
        if (On(Fireworks))
        {
            Effect(EfPokjuk);
            Effect(EfThrowItem2);
            Effect(EfPokjukSound);
        }
        if (On(Sakura)) Effect(EfSakura);
        if (On(Leaves)) Effect(EfMaple);
    }
}
