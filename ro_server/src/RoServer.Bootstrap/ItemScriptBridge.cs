// Connects Core's item script calls (status_calc_pc, pc_useitem) to the script layer (PRD §6.4 S4):
// Core cannot reference Scripting, so the Host turns an ItemScriptCall into the context the
// item script host reads. Written for ro_server, not ported.
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Scripting;
using CoreParams = RoServer.Core.Status.PlayerParams;

namespace RoServer.Bootstrap;

public sealed class ItemScriptBridge(ItemScriptRunner runner, GameData data) : IItemScriptRunner
{
    public ItemScriptRunner Runner => runner;

    public void Run(ItemScriptCall call)
    {
        var p = call.Player;
        InventoryItem?[]? slots = null;
        var kind = call.Kind switch
        {
            ItemScriptKind.Use => ItemScriptRunKind.Use,
            ItemScriptKind.OnEquip => ItemScriptRunKind.OnEquip,
            ItemScriptKind.OnUnequip => ItemScriptRunKind.OnUnequip,
            _ => ItemScriptRunKind.Bonus,
        };
        runner.Run(new ItemScriptContext(
            p.Character.CharId, call.CardId != 0 ? call.CardId : call.Item.Id, kind, call.Script,
            EquipItemId: call.Equip?.NameId ?? 0, Refine: call.Equip?.Refine ?? 0, EnchantGrade: call.Equip?.EnchantGrade ?? 0,
            EquipIdAt: eqi => ((slots ??= EquipSlots.Index(p))[eqi]?.NameId) ?? -1,
            ReadParam: type => CoreParams.Read(p, data.Jobs, type),
            SkillLevel: skill => int.TryParse(skill, out var id) ? p.Skills.GetValueOrDefault(id) : 0,
            OptionIndex: call.Option is null ? -1 : call.OptionIndex,
            OptionId: call.Option?.Id ?? 0, OptionValue: call.Option?.Value ?? 0, OptionParam: call.Option?.Param ?? 0,
            EquipPos: (int)(call.Equip?.Equip ?? 0)));
    }
}
