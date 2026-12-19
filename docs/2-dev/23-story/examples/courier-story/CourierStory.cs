using RoServer.Content.Authoring;
using RoServer.GameApi;

namespace RoServer.Content.Npcs;

/// <summary>失蹤的信差：隊長（普隆德拉）→ 信差（南門外）打 5 隻波利 → 隊長領獎。</summary>
internal static class CourierStory
{
    public const int QuestId = 900001;

    // 主線進度，跟著角色存檔：0 沒接、1 去找信差、2 打波利、3 回報、4 完成
    public const string Stage = "CN_CourierStage";
}

public sealed class CourierCaptain : ContentNpc
{
    protected override ContentNpcSpec Spec => new("衛兵隊長::CourierCaptain#prt", "prontera", 158, 188, Dir: 4, Sprite: 105);

    protected override async Task OnClick(Talk talk)
    {
        talk.Say("[衛兵隊長]");
        switch (talk.GetVar(CourierStory.Stage))
        {
            case 0:
                talk.Say("有個信差昨天出了南門，到現在還沒回來。");
                await talk.Next();
                talk.Say("[衛兵隊長]");
                talk.Say("你願意去找找看嗎？");
                if (await talk.Choose("我去找", "現在沒空") == 1 && talk.SetVar(CourierStory.Stage, 1) == ResultCode.Ok)
                {
                    talk.Say("[衛兵隊長]");
                    talk.Say("他應該在南門外不遠的地方，拜託了。");
                }
                break;
            case 1 or 2:
                talk.Say("找到信差了嗎？他應該就在南門外。");
                break;
            case 3:
                // 先改進度再給獎勵，重複點也不會領兩次
                if (talk.SetVar(CourierStory.Stage, 4) != ResultCode.Ok) break;
                if (talk.Give(501, 5) != ResultCode.Ok) // 背包放不下：進度改回去，下次再領
                {
                    talk.SetVar(CourierStory.Stage, 3);
                    talk.Say("你的背包放不下了，整理一下再來找我領謝禮。");
                    break;
                }
                talk.Say("信收到了，辛苦你了。這是謝禮。");
                talk.Api.Unit.GainExp(talk.Context, 500, 200);
                break;
            case 4:
                talk.Say("多虧有你，信都準時送到了。");
                break;
            default: // null：角色資料還沒載入完
                talk.Say("等一下再來找我。");
                break;
        }
        await talk.Close();
    }
}

public sealed class LostCourier : ContentNpc
{
    protected override ContentNpcSpec Spec => new("迷路的信差::LostCourier#prt_f08", "prt_fild08", 165, 360, Dir: 4, Sprite: 97);

    protected override async Task OnClick(Talk talk)
    {
        talk.Say("[迷路的信差]");
        switch (talk.GetVar(CourierStory.Stage))
        {
            case 1:
                talk.Say("是隊長叫你來的？太好了！");
                talk.Say("信被波利黏走了，幫我打倒 5 隻就能拿回來。");
                await talk.Next();
                if (talk.Api.Quest.Set(talk.Context, CourierStory.QuestId).Ok)
                    talk.SetVar(CourierStory.Stage, 2);
                talk.Say("[迷路的信差]");
                talk.Say("目標寫在任務視窗裡，按 Alt+U 就看得到。");
                break;
            case 2 when talk.Api.Quest.State(talk.Context, CourierStory.QuestId, QuestCheckType.Hunting) is { Ok: true, Value: 2 }:
                if (talk.Api.Quest.Complete(talk.Context, CourierStory.QuestId).Ok)
                    talk.SetVar(CourierStory.Stage, 3);
                talk.Say("信都找回來了！請替我交給隊長。");
                break;
            case 2:
                talk.Say("還沒打完 5 隻波利嗎？小心別被黏住。");
                break;
            case 3 or 4:
                talk.Say("謝謝你，我休息一下就回城。");
                break;
            default:
                talk.Say("呼……這裡的波利真多。");
                break;
        }
        await talk.Close();
    }
}
