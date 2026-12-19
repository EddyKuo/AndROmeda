// Sample content NPC (docs/2-dev/23-story/232-content-npc-howto.md): a greeter near the Prontera spawn that
// gives each character one Welcome Apple (item 990001, ro_server/data/import/db/item_db.yml).
using RoServer.Content.Authoring;
using RoServer.GameApi;

namespace RoServer.Content.Npcs;

public sealed class PronteraGreeter : ContentNpc
{
    /// <summary>Welcome Apple, defined in ro_server/data/import/db/item_db.yml.</summary>
    public const int GiftItem = 990001;

    /// <summary>JT_4_M_MANAGER (upstream/rathena/src/map/npc.hpp:314; JT_WARPNPC = 45 at line 250).</summary>
    private const int Sprite = 109;

    /// <summary>
    /// Character variable set to 1 once the gift is given: saved with the character (char_var), so it survives
    /// relogs, restarts and content reloads, and an rAthena script could read it as ContentGreeterGift.
    /// </summary>
    public const string GiftFlag = "ContentGreeterGift";

    protected override ContentNpcSpec Spec => new("迎賓員::ContentGreeter#prt", "prontera", 153, 188, Dir: 4, Sprite);

    protected override async Task OnClick(Talk talk)
    {
        talk.Say("[迎賓員]");
        talk.Say($"{talk.Player.Name}，歡迎來到普隆德拉！");
        await talk.Next();
        talk.Say("[迎賓員]");
        talk.Say("我是用 C# 寫的新內容 NPC。");
        talk.Say("第一次見面，送你一份見面禮。");
        if (await talk.Choose("收下見面禮", "不用了") == 2)
        {
            await talk.Close();
            return;
        }
        talk.Say("[迎賓員]");
        var given = talk.GetVar(GiftFlag);
        if (given is not 0)
            talk.Say(given is null ? "我這邊還查不到你的資料，等一下再來找我。" : "你已經收過見面禮了。");
        // the flag goes first, so a failed save can never mean a second gift
        else if (talk.SetVar(GiftFlag, 1) != ResultCode.Ok)
            talk.Say("我這邊還查不到你的資料，等一下再來找我。");
        else if (talk.Give(GiftItem) == ResultCode.Ok)
            talk.Say("這顆蘋果送你，旅途愉快！");
        else
        {
            talk.SetVar(GiftFlag, 0);
            talk.Say("你的背包放不下了，整理一下再來找我。");
        }
        await talk.Close();
    }
}
