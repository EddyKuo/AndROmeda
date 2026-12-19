// Dialog output as NPC dialog packets (rathena clif.cpp: clif_scriptmes 2469,
// clif_scriptnext, clif_scriptclose, clif_scriptclear, clif_scriptmenu 2629,
// clif_scriptinput, clif_scriptinputstr, clif_cutin). The generated `text`
// encoder adds the terminating zero rathena sends (strlen + 1).
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Api;

public sealed class DialogPackets(GameWorld world) : IDialogOutput
{
    private void To(int charId, IPacket p) => world.OnlineByChar(charId)?.Send(p);

    public void Say(int charId, int npcId, byte[] text) => To(charId, new ZcSayDialog { NpcId = (uint)npcId, Message = text });
    public void NextButton(int charId, int npcId) => To(charId, new ZcWaitDialog { NpcId = (uint)npcId });
    public void Menu(int charId, int npcId, byte[] menu) => To(charId, new ZcMenuList { NpcId = (uint)npcId, Menu = menu });
    public void InputNumber(int charId, int npcId) => To(charId, new ZcOpenEditdlg { NpcId = (uint)npcId });
    public void InputText(int charId, int npcId) => To(charId, new ZcOpenEditdlgstr { NpcId = (uint)npcId });
    public void CloseButton(int charId, int npcId) => To(charId, new ZcCloseDialog { NpcId = (uint)npcId });
    public void Clear(int charId, int npcId) => To(charId, new ZcClearDialog { NpcId = (uint)npcId });
    public void Cutin(int charId, byte[] image, int position) => To(charId, new ZcShowImage { Image = image, Type = (byte)position });
}
