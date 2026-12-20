// Genetic -> Biolo (job 4259), the fourth-job quest rAthena has no script for. NPC names, cells, quest ids and amounts
// come from the twRO client (navi_npc_tw.lub, quest_db.tsv); the order of events from the guides listed in
// docs/2-dev/23-story/239-fourth-job-quests.md §5.6. The dialog is our own.
using RoServer.Content.Authoring;
using RoServer.GameApi;

namespace RoServer.Content.Npcs;

/// <summary>貝魯茲的臭味：阿爾迪納 → 垃圾場 → 克雷爾的研究室 → 培養機 → 轉職。</summary>
internal static class BioloQuest
{
    public const int GeneticTrans = 4078, Biolo = 4259;
    public const int GasMask = 1000268, SealingBox = 1000269, Incubator = 1000270, Necklace = 490087;
    public const int ReportQuest = 8623;

    /// <summary>The character's progress (Step), which fourth material set was asked for (0..2) and the books read (bits).</summary>
    public const string StepVar = "CN_BioloStep", SetVar = "CN_BioloSet", BooksVar = "CN_BioloBooks";

    /// <summary>How many of the five books make the notes complete.</summary>
    public const int BooksNeeded = 3;

    public enum Step
    {
        None, SearchDump, MakeMask, OpenHeap, ReportSmell, GetTicket, FindLab, MeetGregor, Exam, AskList, Materials, Books, Desk,
        Report, NecklaceDue, Done,
    }

    /// <summary>The client's quest text for a step, 0 when it has none.</summary>
    private static int QuestOf(Step step, long set) => step switch
    {
        Step.SearchDump or Step.MakeMask or Step.OpenHeap => 8606,
        Step.ReportSmell => 8607,
        Step.GetTicket => 8608,
        Step.FindLab => 8609,
        Step.MeetGregor => 8610,
        Step.Exam => 8611,
        Step.AskList => 8612,
        Step.Materials => 8613 + (int)set,
        Step.Desk => 8621,
        Step.Report => 8622,
        _ => 0,
    };

    public static readonly ItemAmount[] MaskMaterials = [new(7205, 20), new(7213, 1), new(6251, 10)];

    public static readonly ItemAmount[][] IncubatorMaterials =
    [
        [new(7221, 10), new(7013, 10), new(604, 1), new(6511, 10)],
        [new(7221, 10), new(7013, 10), new(7939, 10), new(6509, 1)],
        [new(7221, 10), new(7013, 10), new(711, 10), new(6510, 10)],
    ];

    private static readonly Dictionary<int, string> Names = new()
    {
        [7205] = "黑色布條", [7213] = "繡針包", [6251] = "備長炭", [7221] = "糾纏鐵鍊", [7013] = "珊瑚", [604] = "枯樹枝",
        [6511] = "美麗花朵", [7939] = "古老樹枝", [6509] = "神秘花朵", [711] = "芽苗", [6510] = "典雅花朵",
    };

    /// <summary>The step the character is at; null while its variables are not loaded.</summary>
    public static Step? At(Talk talk) => talk.GetVar(StepVar) is { } v ? (Step)v : null;

    /// <summary>Moves to the next step and swaps the quest shown in the log. False when nothing was saved.</summary>
    public static bool MoveTo(Talk talk, Step from, Step to)
    {
        if (talk.SetVar(StepVar, (long)to) != ResultCode.Ok) return false;
        var set = talk.GetVar(SetVar) ?? 0;
        int old = QuestOf(from, set), next = QuestOf(to, set);
        if (old == next) return true;
        if (old != 0) talk.Api.Quest.Complete(talk.Context, old);
        if (next != 0 && !talk.Api.Quest.Set(talk.Context, next).Ok)
        {
            talk.Api.Quest.Erase(talk.Context, next); // going back a step: its quest is in the log as complete
            talk.Api.Quest.Set(talk.Context, next);
        }
        return true;
    }

    public static bool HasAll(Talk talk, ItemAmount[] items) => items.All(i => talk.Count(i.ItemId) >= i.Amount);

    /// <summary>Takes every stack, or gives back what it took and answers false.</summary>
    public static bool TakeAll(Talk talk, ItemAmount[] items)
    {
        if (!HasAll(talk, items)) return false;
        for (var n = 0; n < items.Length; n++)
        {
            if (talk.Take(items[n].ItemId, items[n].Amount) == ResultCode.Ok) continue;
            GiveAll(talk, items[..n]);
            return false;
        }
        return true;
    }

    public static void GiveAll(Talk talk, ItemAmount[] items)
    {
        foreach (var i in items) talk.Give(i.ItemId, i.Amount);
    }

    public static void SayList(Talk talk, ItemAmount[] items)
    {
        foreach (var i in items) talk.Say($"^3355FF{Names[i.ItemId]}^000000 {i.Amount} 個（有 {talk.Count(i.ItemId)} 個）");
    }

    public static async Task Page(Talk talk, string who, params string[] lines)
    {
        Speak(talk, who, lines);
        await talk.Next();
    }

    public static void Speak(Talk talk, string who, params string[] lines)
    {
        talk.Say($"[{who}]");
        foreach (var line in lines) talk.Say(line);
    }
}

/// <summary>Gives the job: the town hall's cleaner, tired of the smell.</summary>
public sealed class BioloArdina : ContentNpc
{
    private const string Me = "阿爾迪納";

    protected override ContentNpcSpec Spec => new("阿爾迪納::BioloArdina#ver", "verus04", 157, 165, Dir: 4, Sprite: 90); // 4_F_01

    protected override async Task OnClick(Talk talk)
    {
        switch (BioloQuest.At(talk))
        {
            case BioloQuest.Step.None: await Offer(talk); break;
            case BioloQuest.Step.SearchDump or BioloQuest.Step.MakeMask or BioloQuest.Step.OpenHeap:
                BioloQuest.Speak(talk, Me, "垃圾場在考古地的西南邊。", "聞著味道走就到了，想迷路都難。");
                break;
            case BioloQuest.Step.ReportSmell: await TakeReport(talk); break;
            case BioloQuest.Step.GetTicket: await HandTicket(talk); break;
            case >= BioloQuest.Step.FindLab and < BioloQuest.Step.NecklaceDue:
                BioloQuest.Speak(talk, Me, "研究室在西北邊傳送點旁的屋子。", "沒有門牌，敲門就對了。罰單別弄丟喔！");
                break;
            case BioloQuest.Step.NecklaceDue or BioloQuest.Step.Done: await Congratulate(talk); break;
            default:
                BioloQuest.Speak(talk, Me, "我找一下你的資料，等一下再來。");
                break;
        }
        await talk.Close();
    }

    private static async Task Offer(Talk talk)
    {
        var p = talk.Player;
        if (p.Class != BioloQuest.GeneticTrans)
        {
            BioloQuest.Speak(talk, Me, "咳、咳……你也聞到了吧？", "貝魯茲這陣子臭得不像話。");
            if (p.Class == 4071) // JOB_GENETIC: the fourth jobs start from the transcendent third job
                BioloQuest.Speak(talk, Me, "你是基因學者？可惜還差一點。", "這件事得請^3355FF轉生過^000000的基因學者幫忙。");
            return;
        }
        if (p.BaseLevel < 200 || p.JobLevel < 70)
        {
            await BioloQuest.Page(talk, Me, "你是基因學者？來得正好……", "啊，不過你看起來還不太行。");
            BioloQuest.Speak(talk, Me, "那股臭味可不是鬧著玩的。", "等你 ^3355FFBase 200、Job 70^000000 再來找我。");
            return;
        }
        await BioloQuest.Page(talk, Me, "咳、咳！請別靠太近，我身上都是那個味道。");
        await BioloQuest.Page(talk, Me, "我是貝魯茲環境美化課的阿爾迪納。", "說是一個課，其實只有我一個人。");
        await BioloQuest.Page(talk, Me, "前陣子垃圾場飄出一股怪味，", "挖掘隊的人吃不下飯，連魔物都繞路走。");
        BioloQuest.Speak(talk, Me, "你身上有藥草味，是基因學者吧？", "能不能幫我查出臭味是哪來的？");
        if (await talk.Choose("交給我吧", "我鼻子過敏") != 1)
        {
            BioloQuest.Speak(talk, Me, "鼻子過敏啊……真羨慕你。");
            return;
        }
        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.None, BioloQuest.Step.SearchDump)) return;
        BioloQuest.Speak(talk, Me, "太好了！垃圾場在考古地的西南邊。", "對了，記得先深呼吸。到了那邊就沒機會了。");
    }

    private static async Task TakeReport(Talk talk)
    {
        await BioloQuest.Page(talk, Me, "你回來了！咦，味道變淡了？");
        await BioloQuest.Page(talk, talk.Player.Name, "臭味是從一株快枯死的曼陀羅魔花來的。", "我先把它裝進密封箱了。");
        await BioloQuest.Page(talk, Me, "曼陀羅魔花？那不是天然長在這裡的東西。", "也就是說，有人亂丟實驗廢棄物！");
        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.ReportSmell, BioloQuest.Step.GetTicket)) return;
        BioloQuest.Speak(talk, Me, "等我一下，這要填三份表格。", "寫好了我再叫你……不對，你再來找我。");
    }

    private static async Task HandTicket(Talk talk)
    {
        await BioloQuest.Page(talk, Me, "寫好了！違規傾倒、妨害呼吸、嚇到魔物，", "三項加起來的罰單。");
        await BioloQuest.Page(talk, Me, "會碰這種植物的人，貝魯茲只有一個。", "西北邊有間沒門牌的屋子，住著一位生命締造者。");
        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.GetTicket, BioloQuest.Step.FindLab)) return;
        BioloQuest.Speak(talk, Me, "我就不去了，我是內勤。", "罰款麻煩你收一下，謝謝！");
    }

    private static async Task Congratulate(Talk talk)
    {
        if (talk.Api.Quest.State(talk.Context, BioloQuest.ReportQuest, QuestCheckType.HaveQuest) is not { Ok: true, Value: 2 })
        {
            talk.Api.Quest.Set(talk.Context, BioloQuest.ReportQuest);
            talk.Api.Quest.Complete(talk.Context, BioloQuest.ReportQuest);
            await BioloQuest.Page(talk, Me, "臭味完全消失了！罰款呢？");
            await BioloQuest.Page(talk, talk.Player.Name, "……他拿培養機抵了。我還順便轉職了。");
            await BioloQuest.Page(talk, Me, "你去收罰款，結果變成他的同行？");
        }
        BioloQuest.Speak(talk, Me, "總之恭喜你成為生命締造者。", "你可別亂丟垃圾喔，我會開單的。");
    }
}

/// <summary>The heap in the south-west corner: make a mask, then look what smells.</summary>
public sealed class BioloDump : ContentNpc
{
    private const string Me = "垃圾堆";

    protected override ContentNpcSpec Spec => new("垃圾堆::BioloDump#ver", "verus04", 28, 115, Dir: 4, Sprite: 10429); // 4_POINT_BLUE

    protected override async Task OnClick(Talk talk)
    {
        switch (BioloQuest.At(talk))
        {
            case BioloQuest.Step.SearchDump: await PlanMask(talk); break;
            case BioloQuest.Step.MakeMask: await MakeMask(talk); break;
            case BioloQuest.Step.OpenHeap: await OpenHeap(talk); break;
            case BioloQuest.Step.None or null:
                BioloQuest.Speak(talk, Me, "堆得像山一樣的垃圾，臭得睜不開眼。", "沒事還是別靠近比較好。");
                break;
            default:
                BioloQuest.Speak(talk, Me, "只剩普通的垃圾味，還可以忍受。");
                break;
        }
        await talk.Close();
    }

    private static async Task PlanMask(Talk talk)
    {
        await BioloQuest.Page(talk, Me, "才走近一步，眼淚就流下來了。", "這樣根本沒辦法調查。");
        var me = talk.Player.Name;
        BioloQuest.Speak(talk, me, "（怎麼辦？）");
        if (await talk.Choose("想想辦法", "先回去再說") != 1) return;
        await Ask(talk, "得先擋住臭味才行。", "做一個隔絕臭味的口罩", ["捏住鼻子衝進去", "一直憋氣"], "（不行，撐不過十秒。）");
        await Ask(talk, "一般的口罩擋不住這種味道。", "開發隔絕氣味的新材質", ["多戴幾層口罩"], "（先悶死的會是我。）");
        await Ask(talk, "外層要用什麼？", "織得很密的布", ["漁網", "玻璃"], "（戴上去沒有用吧……）");
        await Ask(talk, "布要怎麼固定成形？", "繡針包", ["口水", "史萊姆黏液"], "（光想就覺得更臭了。）");
        await Ask(talk, "最後，用什麼吸附氣味？", "備長炭", ["香水", "大蒜"], "（混在一起會出人命的。）");
        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.SearchDump, BioloQuest.Step.MakeMask)) return;
        BioloQuest.Speak(talk, me, "（就這麼辦，先湊齊材料。）");
        BioloQuest.SayList(talk, BioloQuest.MaskMaterials);
        talk.Say("（備長炭在艾爾帕蘭的鍊金術師公會有賣。）");
    }

    /// <summary>Asks until the right answer is chosen; it is always the first option.</summary>
    private static async Task Ask(Talk talk, string question, string right, string[] wrong, string no)
    {
        while (true)
        {
            BioloQuest.Speak(talk, talk.Player.Name, $"（{question}）");
            if (await talk.Choose([right, .. wrong]) == 1) return;
            await BioloQuest.Page(talk, talk.Player.Name, no);
        }
    }

    private static async Task MakeMask(Talk talk)
    {
        if (!BioloQuest.HasAll(talk, BioloQuest.MaskMaterials))
        {
            BioloQuest.Speak(talk, talk.Player.Name, "（還不能做口罩，材料不夠。）");
            BioloQuest.SayList(talk, BioloQuest.MaskMaterials);
            return;
        }
        await BioloQuest.Page(talk, talk.Player.Name, "（材料齊了。剪布、縫合，再塞進磨碎的備長炭……）");
        if (!BioloQuest.HasAll(talk, BioloQuest.MaskMaterials)) return; // dropped while the page was open
        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.MakeMask, BioloQuest.Step.OpenHeap)) return;
        if (!BioloQuest.TakeAll(talk, BioloQuest.MaskMaterials))
        {
            BioloQuest.MoveTo(talk, BioloQuest.Step.OpenHeap, BioloQuest.Step.MakeMask);
            return;
        }
        var mask = talk.Give(BioloQuest.GasMask);
        if (mask != ResultCode.Ok || talk.Give(BioloQuest.SealingBox) != ResultCode.Ok)
        {
            if (mask == ResultCode.Ok) talk.Take(BioloQuest.GasMask);
            BioloQuest.GiveAll(talk, BioloQuest.MaskMaterials);
            BioloQuest.MoveTo(talk, BioloQuest.Step.OpenHeap, BioloQuest.Step.MakeMask);
            BioloQuest.Speak(talk, talk.Player.Name, "（背包放不下成品，先整理一下。）");
            return;
        }
        BioloQuest.Speak(talk, talk.Player.Name, "（完成！剩下的布還夠做一個密封箱。）", "（這下可以好好調查了。）");
    }

    private static async Task OpenHeap(Talk talk)
    {
        await BioloQuest.Page(talk, Me, "戴上防毒面具，總算能呼吸了。", "……垃圾深處好像有聲音。");
        BioloQuest.Speak(talk, talk.Player.Name, "（要看看嗎？）");
        if (await talk.Choose("查看發出聲音的地方", "當作沒聽到") != 1)
        {
            BioloQuest.Speak(talk, Me, "聲音還在繼續，聽起來有點可憐。");
            return;
        }
        await BioloQuest.Page(talk, Me, "嗚……嗚嗚……", "一株枯掉一半的曼陀羅魔花，正在小聲地哭。");
        await BioloQuest.Page(talk, talk.Player.Name, "（臭味是它發出來的。不是它壞，是它快死了。）");
        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.OpenHeap, BioloQuest.Step.ReportSmell)) return;
        BioloQuest.Speak(talk, talk.Player.Name, "（先連土一起放進密封箱。）", "（回去跟阿爾迪納說一聲。）");
    }
}

/// <summary>The lab's door, beside the north-west portal.</summary>
public sealed class BioloDoor : ContentNpc
{
    protected override ContentNpcSpec Spec => new("沒有門牌的門::BioloDoor#ver", "verus04", 53, 263, Dir: 4, Sprite: 10429); // 4_POINT_BLUE

    protected override async Task OnClick(Talk talk)
    {
        if (BioloQuest.At(talk) is not { } step || step < BioloQuest.Step.FindLab)
        {
            BioloQuest.Speak(talk, "沒有門牌的門", "門縫裡長出了藤蔓，看起來沒人住。");
            await talk.Close();
            return;
        }
        if (step == BioloQuest.Step.FindLab)
        {
            BioloQuest.Speak(talk, "沒有門牌的門", "門後有翻書的聲音。");
            if (await talk.Choose("敲門", "離開") != 1)
            {
                await talk.Close();
                return;
            }
            await BioloQuest.Page(talk, "門後的聲音", "不買報紙、不信教、沒有養貓。", "……環境美化課？門沒鎖，自己進來。");
            BioloQuest.MoveTo(talk, BioloQuest.Step.FindLab, BioloQuest.Step.MeetGregor);
        }
        else
        {
            BioloQuest.Speak(talk, "沒有門牌的門", "門沒鎖。");
            if (await talk.Choose("進去", "離開") != 1)
            {
                await talk.Close();
                return;
            }
        }
        await talk.Warp("job4_bio", 29, 17);
    }
}

/// <summary>The way out of the lab.</summary>
public sealed class BioloExit : ContentNpc
{
    protected override ContentNpcSpec Spec => new("出口::BioloExit#bio", "job4_bio", 28, 13, Dir: 4, Sprite: 10429); // 4_POINT_BLUE

    protected override async Task OnClick(Talk talk)
    {
        BioloQuest.Speak(talk, "出口", "要回貝魯茲考古地嗎？");
        if (await talk.Choose("出去", "再待一下") == 1) await talk.Warp("verus04", 50, 263);
        else await talk.Close();
    }
}

/// <summary>The Biolo who threw the plant away.</summary>
public sealed class BioloGregor : ContentNpc
{
    private const string Me = "克雷爾";

    protected override ContentNpcSpec Spec => new("克雷爾::BioloGregor#bio", "job4_bio", 31, 30, Dir: 4, Sprite: 883); // 4_M_ALCHE_D

    protected override async Task OnClick(Talk talk)
    {
        switch (BioloQuest.At(talk))
        {
            case BioloQuest.Step.MeetGregor: await Meet(talk); break;
            case BioloQuest.Step.Exam: await Exam(talk); break;
            case BioloQuest.Step.AskList: await AskMaterials(talk); break;
            case BioloQuest.Step.Materials: await TakeMaterials(talk); break;
            case BioloQuest.Step.Books:
                BioloQuest.Speak(talk, Me, "製作方法就寫在地上那些書裡。", "哪一本？我忘了，所以才丟在地上。");
                break;
            case BioloQuest.Step.Desk:
                BioloQuest.Speak(talk, Me, "看你的表情，是懂了吧？", "左上那張書桌借你，那是全屋唯一乾淨的地方。");
                break;
            case BioloQuest.Step.Report: await ChangeJob(talk); break;
            case BioloQuest.Step.NecklaceDue: GiveNecklace(talk); break;
            case BioloQuest.Step.Done:
                BioloQuest.Speak(talk, Me, "曼陀羅魔花長出新葉子了。", "它昨天還罵我，很有精神。");
                break;
            default:
                BioloQuest.Speak(talk, Me, "你是誰？怎麼進來的？");
                break;
        }
        await talk.Close();
    }

    private static async Task Meet(Talk talk)
    {
        await BioloQuest.Page(talk, Me, "罰單？喔，那個啊。", "放那邊就好，跟其他罰單疊在一起。");
        await BioloQuest.Page(talk, talk.Player.Name, "曼陀羅魔花是你丟的吧？它還活著。");
        await BioloQuest.Page(talk, Me, "……還活著？", "我檢查了三次，明明已經沒有反應了。");
        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.MeetGregor, BioloQuest.Step.Exam)) return;
        BioloQuest.Speak(talk, Me, "你能把它活著帶回來，表示有點本事。", "那我考你一題。準備好再跟我說。");
    }

    private static async Task Exam(Talk talk)
    {
        BioloQuest.Speak(talk, Me, "它離開土壤就會死，種回土裡又會發臭。", "想救它，該做什麼？");
        switch (await talk.Choose("特製肥料", "曼陀羅魔花培養機", "更大的花盆", "讓我想想"))
        {
            case 1: BioloQuest.Speak(talk, Me, "吃得越多，臭得越遠。再想想。"); return;
            case 3: BioloQuest.Speak(talk, Me, "那只是比較大的垃圾桶。再想想。"); return;
            case 4: BioloQuest.Speak(talk, Me, "慢慢想，反正罰單不會過期。"); return;
        }
        await BioloQuest.Page(talk, Me, "對。不是讓它適應環境，", "而是替它做一個剛剛好的環境。");
        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.Exam, BioloQuest.Step.AskList)) return;
        BioloQuest.Speak(talk, Me, "生命締造者做的就是這種事。", "材料我想一下，你等等再問我。");
    }

    private static async Task AskMaterials(Talk talk)
    {
        await BioloQuest.Page(talk, Me, "好，我想到了。", "鐵鍊做骨架，珊瑚過濾，剩下的用來養它。");
        if (talk.SetVar(BioloQuest.SetVar, Random.Shared.Next(BioloQuest.IncubatorMaterials.Length)) != ResultCode.Ok) return;
        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.AskList, BioloQuest.Step.Materials)) return;
        BioloQuest.Speak(talk, Me, "把這些帶來給我。");
        BioloQuest.SayList(talk, Wanted(talk));
    }

    private static ItemAmount[] Wanted(Talk talk) =>
        BioloQuest.IncubatorMaterials[(int)Math.Clamp(talk.GetVar(BioloQuest.SetVar) ?? 0, 0, BioloQuest.IncubatorMaterials.Length - 1)];

    private static async Task TakeMaterials(Talk talk)
    {
        var wanted = Wanted(talk);
        if (!BioloQuest.HasAll(talk, wanted))
        {
            BioloQuest.Speak(talk, Me, "還沒齊，我要的是這些。");
            BioloQuest.SayList(talk, wanted);
            return;
        }
        BioloQuest.Speak(talk, Me, "都帶來了？東西給我，我先處理。");
        if (await talk.Choose("交出材料", "等一下") != 1) return;
        if (!BioloQuest.HasAll(talk, wanted)) return;
        talk.SetVar(BioloQuest.BooksVar, 0);
        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.Materials, BioloQuest.Step.Books)) return;
        if (!BioloQuest.TakeAll(talk, wanted))
        {
            BioloQuest.MoveTo(talk, BioloQuest.Step.Books, BioloQuest.Step.Materials);
            return;
        }
        talk.Take(BioloQuest.GasMask); // the plant moves in with Gregor; gone already is fine
        talk.Take(BioloQuest.SealingBox);
        await BioloQuest.Page(talk, Me, "材料沒問題。密封箱也給我，", "我先幫它澆水。");
        BioloQuest.Speak(talk, Me, "培養機由你來做。", $"地上的書挑 {BioloQuest.BooksNeeded} 本看完，大概就會了。");
    }

    private static async Task ChangeJob(Talk talk)
    {
        var p = talk.Player;
        if (talk.Count(BioloQuest.Incubator) < 1)
        {
            BioloQuest.Speak(talk, Me, "培養機呢？弄丟了就再去書桌做一台。");
            BioloQuest.MoveTo(talk, BioloQuest.Step.Report, BioloQuest.Step.Desk);
            return;
        }
        if (p.Class != BioloQuest.GeneticTrans || p.BaseLevel < 200 || p.JobLevel < 70)
        {
            BioloQuest.Speak(talk, Me, "我只能教轉生過的基因學者。", "而且要 Base 200、Job 70。");
            return;
        }
        if (talk.Api.Player.GetDetail(talk.Context, talk.CharId) is not { Ok: true, Value: { } detail }) return;
        if (detail.SkillPoint > 0)
        {
            BioloQuest.Speak(talk, Me, "你還有沒用完的技能點。", "先點完再來，轉職後就回不去了。");
            return;
        }
        if (talk.Api.Unit.Options(talk.Context) is { Ok: true, Value.Mounting: true })
        {
            BioloQuest.Speak(talk, Me, "先從坐騎上下來，牠會踩到我的書。");
            return;
        }
        await BioloQuest.Page(talk, Me, "入口接著出口……沒有裡面，也沒有外面。", "你真的做出來了。");
        await BioloQuest.Page(talk, Me, "把它放進去。慢一點……好了。", "聽到了嗎？它不哭了。");
        BioloQuest.Speak(talk, Me, "創造生命的人，也要負責到最後。", "這點是你教我的。要成為生命締造者嗎？");
        if (await talk.Choose("我願意", "讓我準備一下") != 1) return;

        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.Report, BioloQuest.Step.NecklaceDue)) return;
        if (talk.Take(BioloQuest.Incubator) != ResultCode.Ok)
        {
            BioloQuest.MoveTo(talk, BioloQuest.Step.NecklaceDue, BioloQuest.Step.Report);
            return;
        }
        if (!talk.Api.Skill.JobChange(talk.Context, BioloQuest.Biolo).Ok)
        {
            talk.Give(BioloQuest.Incubator);
            BioloQuest.MoveTo(talk, BioloQuest.Step.NecklaceDue, BioloQuest.Step.Report);
            BioloQuest.Speak(talk, Me, "奇怪，沒有反應。等一下再試一次。");
            return;
        }
        await BioloQuest.Page(talk, Me, "從今天起，你也是生命締造者了。", "罰單的事，幫我跟阿爾迪納美言幾句。");
        GiveNecklace(talk);
    }

    private static void GiveNecklace(Talk talk)
    {
        if (!BioloQuest.MoveTo(talk, BioloQuest.Step.NecklaceDue, BioloQuest.Step.Done)) return;
        if (talk.Give(BioloQuest.Necklace) != ResultCode.Ok)
        {
            BioloQuest.MoveTo(talk, BioloQuest.Step.Done, BioloQuest.Step.NecklaceDue);
            BioloQuest.Speak(talk, Me, "有條項鍊要給你，可是你的背包滿了。", "整理好再來拿。");
            return;
        }
        BioloQuest.Speak(talk, Me, "這條沙漏項鍊送你。", "時間一到，裡面的力量就會消失，趁早用。");
    }
}

/// <summary>One of the five books on the floor of the lab.</summary>
public abstract class BioloBook : ContentNpc
{
    /// <summary>1..5, the number in the client's quest texts 8616..8620.</summary>
    protected abstract int Number { get; }
    protected abstract (int X, int Y) Cell { get; }
    protected abstract string[] Text { get; }

    protected override ContentNpcSpec Spec =>
        new($"滿是灰塵的書::BioloBook{Number}#bio", "job4_bio", Cell.X, Cell.Y, Dir: 4, Sprite: 10429); // 4_POINT_BLUE

    protected override async Task OnClick(Talk talk)
    {
        if (BioloQuest.At(talk) != BioloQuest.Step.Books)
        {
            BioloQuest.Speak(talk, "滿是灰塵的書", "灰塵厚得看不見書名。");
            await talk.Close();
            return;
        }
        var read = talk.GetVar(BioloQuest.BooksVar) ?? 0;
        var bit = 1L << (Number - 1);
        if ((read & bit) != 0)
        {
            BioloQuest.Speak(talk, "滿是灰塵的書", "這本讀過了，換一本吧。");
            await talk.Close();
            return;
        }
        BioloQuest.Speak(talk, "滿是灰塵的書", "灰塵厚得看不見書名。");
        if (await talk.Choose("抖掉灰塵，讀讀看", "放著就好") != 1)
        {
            await talk.Close();
            return;
        }
        await BioloQuest.Page(talk, "滿是灰塵的書", Text);
        read |= bit;
        if (talk.SetVar(BioloQuest.BooksVar, read) == ResultCode.Ok)
        {
            talk.Api.Quest.Set(talk.Context, 8615 + Number);
            talk.Api.Quest.Complete(talk.Context, 8615 + Number);
            var count = System.Numerics.BitOperations.PopCount((ulong)read);
            if (count >= BioloQuest.BooksNeeded && BioloQuest.MoveTo(talk, BioloQuest.Step.Books, BioloQuest.Step.Desk))
                BioloQuest.Speak(talk, talk.Player.Name, "（這些內容串起來了！）", "（去左上角的書桌試著做做看。）");
            else
                BioloQuest.Speak(talk, talk.Player.Name, $"（讀完 {count} 本，再找其他本來看。）");
        }
        await talk.Close();
    }
}

public sealed class BioloBook1 : BioloBook
{
    protected override int Number => 1;
    protected override (int X, int Y) Cell => (22, 33);
    protected override string[] Text => ["曼陀羅魔花的哭聲不是攻擊，", "是在告訴同伴，這裡的土不能住。"];
}

public sealed class BioloBook2 : BioloBook
{
    protected override int Number => 2;
    protected override (int X, int Y) Cell => (16, 36);
    protected override string[] Text => ["珊瑚能留下髒東西，只讓乾淨的水通過。", "用舊了拿去曬太陽，就能再用。"];
}

public sealed class BioloBook3 : BioloBook
{
    protected override int Number => 3;
    protected override (int X, int Y) Cell => (27, 23);
    protected override string[] Text => ["把燒瓶的瓶口接回瓶底，", "裡面的空氣就會一直循環，不會往外跑。"];
}

public sealed class BioloBook4 : BioloBook
{
    protected override int Number => 4;
    protected override (int X, int Y) Cell => (37, 24);
    protected override string[] Text => ["植物枯萎時會放出求救的氣味。", "人類覺得臭，其他植物卻聽得懂。"];
}

public sealed class BioloBook5 : BioloBook
{
    protected override int Number => 5;
    protected override (int X, int Y) Cell => (40, 33);
    protected override string[] Text => ["鐵鍊打結的地方最牢固。", "不必解開，順著它的形狀做骨架就好。"];
}

/// <summary>The clean desk in the north-west of the lab.</summary>
public sealed class BioloDesk : ContentNpc
{
    private const string Me = "乾淨的書桌";

    protected override ContentNpcSpec Spec => new("乾淨的書桌::BioloDesk#bio", "job4_bio", 27, 37, Dir: 4, Sprite: 10429); // 4_POINT_BLUE

    protected override async Task OnClick(Talk talk)
    {
        if (BioloQuest.At(talk) != BioloQuest.Step.Desk)
        {
            BioloQuest.Speak(talk, Me, "只有這張書桌乾乾淨淨的。");
            await talk.Close();
            return;
        }
        BioloQuest.Speak(talk, Me, "紙、筆和處理好的材料都擺好了。");
        if (await talk.Choose("開始製作培養機", "還沒準備好") != 1)
        {
            await talk.Close();
            return;
        }
        await BioloQuest.Page(talk, talk.Player.Name, "（畫一條線當作界線……不對。）", "（這條線不是牆，是讓裡外相連的路。）");
        if (BioloQuest.MoveTo(talk, BioloQuest.Step.Desk, BioloQuest.Step.Report))
        {
            if (talk.Give(BioloQuest.Incubator) == ResultCode.Ok)
                BioloQuest.Speak(talk, talk.Player.Name, "（曼陀羅魔花培養機完成了！）", "（拿去給克雷爾看看。）");
            else
            {
                BioloQuest.MoveTo(talk, BioloQuest.Step.Report, BioloQuest.Step.Desk);
                BioloQuest.Speak(talk, talk.Player.Name, "（背包放不下，先整理一下。）");
            }
        }
        await talk.Close();
    }
}
