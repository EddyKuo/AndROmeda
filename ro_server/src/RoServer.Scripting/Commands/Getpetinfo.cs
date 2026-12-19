// Ported from rathena src/map/script.cpp:15960-15990 (BUILDIN_FUNC(getpetinfo)) (commit 1c33058), GPL-3.0.
// The pet is read through Game API Pet.GetInfo (it also answers while the owner's status is being calculated,
// which is when pet_db bonus scripts ask).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getpetinfo(&lt;type&gt;{,&lt;char id&gt;})</summary>
public sealed class Getpetinfo : IScriptCommand
{
    // PETINFO_* (script.hpp)
    private const int Id = 0, Class = 1, Name = 2, Intimate = 3, Hungry = 4, Renamed = 5, Level = 6, BlockId = 7, EggId = 8, FoodId = 9;

    public IReadOnlyList<string> Names { get; } = ["getpetinfo"];

    public bool Run(ScriptState st)
    {
        var type = st.GetNum(2);
        PetInfo? pet = null;
        if (st.Vm.CharId2Sd(st, 3, "buildin_getpetinfo", out var charId) && CommandApi.Api(st) is { } api
            && api.Pet.GetInfo(CommandApi.Context(st, charId), charId) is { Ok: true } r)
            pet = r.Value;
        if (pet is null)
        {
            if (type == Name) st.PushConstStr(Encoding.Latin1.GetBytes("null"));
            else st.PushInt(0);
            return true;
        }
        switch (type)
        {
            case Id: st.PushInt(pet.PetId); break;
            case Class: st.PushInt(pet.Class); break;
            case Name: st.PushStr(Encoding.Latin1.GetBytes(pet.Name)); break;
            case Intimate: st.PushInt(pet.Intimacy); break;
            case Hungry: st.PushInt(pet.Hunger); break;
            case Renamed: st.PushInt(pet.Renamed ? 1 : 0); break;
            case Level: st.PushInt(pet.Level); break;
            case BlockId: st.PushInt(pet.BlockId); break;
            case EggId: st.PushInt(pet.EggId); break;
            case FoodId: st.PushInt(pet.FoodId); break;
            default: st.PushInt(0); break;
        }
        return true;
    }
}
