"""What the start menu says about permissions and about things that go wrong."""

from __future__ import annotations

# The permissions that the client leaves unticked at first (plugin_permissions.cpp, high_risk), by its names for them.
RISKY = {
    "act.char.create": "建立角色",
    "act.dialog": "與 NPC 對話",
    "act.shop.buy": "向 NPC 買東西",
    "act.shop.sell": "賣東西給 NPC",
    "act.shop.repair": "修理裝備",
    "act.refine": "精煉、插卡",
    "act.storage.deposit": "存入倉庫",
    "act.storage.withdraw": "從倉庫取出",
    "act.allocate.stat": "分配素質點數",
    "act.allocate.skill": "分配技能點數",
}

# What costs Zeny. The client allows none until the player says how much.
SPENDING = ("act.shop.buy", "act.shop.repair", "act.refine")
SPENDING_LIMIT = (
    "這個方案會花 Zeny，直接開的遊戲花費上限預設是 0，什麼都買不了。進地圖後輸入 /plugin，"
    "在「花費上限」填好三個數字再按儲存。"
)

FIRST_QUESTION = "\n第一次用這個方案，遊戲視窗會先問要不要允許 ro-agent。看過清單，按「允許」才會繼續。"

# A name, and below it what happens when it is chosen.
MENU = (
    "開始玩\n選一個方案，它會開遊戲、登入、走到練功地圖自動打怪。平常用這個",
    "連接已經開著的遊戲\nro-agent 視窗關掉了、遊戲還開著時，用這個接回去。只找得到從這裡開的遊戲",
    "只觀察\n開遊戲讓你自己登入和玩，它只在旁邊顯示「現在會怎麼做」，不會動你的角色。想先看方案適不適合時用",
    "檢查方案有沒有寫錯\n改過方案之後用。寫錯會說是哪個檔案第幾行，也會列出角色、伺服器和帳號設好了沒。不會開遊戲",
    "伺服器、帳號密碼和遊戲位置\n設定連到哪個伺服器、用哪個帳號登入、ro_client.exe 在哪裡",
    "打開設定檔\n用記事本改「設定.yaml」：練功地圖、喝水時機、買賣、花費上限、什麼時候停",
    "遇到問題時怎麼辦\n列出常見的狀況和處理方法，例如突然停下來、角色死掉、不肯買東西",
)

SETTING = (
    "寫成「位址:連接埠」，例如 127.0.0.1:7900。127.0.0.1 是這台電腦",
    "會依序問帳號、密碼、PIN 碼和伺服器名稱。存在「設定.yaml」的帳號那一段（account），沒有加密",
    "ro_client.exe 的完整路徑。遊戲搬過位置，或 ro-agent 沒有放在遊戲旁邊時才要改",
    "開遊戲時加上的參數，例如 --mute 是靜音。不需要就不用設",
)

ACCOUNT = (
    "現在輸入，只給這個方案用\n寫在這個方案裡。不同方案用不同帳號時選這個",
    "現在輸入，所有方案共用\n存一次，每個方案都用它登入。只有一個帳號時選這個",
    "不輸入，我自己在遊戲視窗登入\n什麼都不存。每次都要自己打帳號密碼、選角色",
)

CONFIRM = (
    "在遊戲視窗裡問我（建議）\n進地圖後跳出確認框，按「允許」才開始動",
    "這次不用問，進地圖就直接開始\n只有這一次有效。自動轉職也不會再問。權限和花費上限還是有效",
)

# (what happened, words in a message that mean it, what to do)
TROUBLES: tuple[tuple[str, tuple[str, ...], str], ...] = (
    (
        "找不到遊戲",
        ("找不到遊戲程式", "請用 --client 指定"),
        "在「設定.yaml」的遊戲位置（client）寫上 ro_client.exe 在哪裡，或到選單的「伺服器、帳號密碼和遊戲位置」指定。",
    ),
    (
        "遊戲一開就關掉",
        ("已經結束（代碼",),
        "先直接點 ro_client.exe 看能不能開。上面有遊戲自己寫的原因，常見的是找不到遊戲的資料檔（assets/twro）。",
    ),
    (
        "遊戲少了資料表",
        ("agent_catalog.tsv",),
        "遊戲資料夾不完整。把整包遊戲重新解壓縮，確定 agent_catalog.tsv 和 appearance_db.json 在一起，再開一次。",
    ),
    (
        "方案寫錯了",
        ("設定有誤", "找不到方案"),
        "訊息裡有檔名和行號，用記事本改好、存成 UTF-8，再選「檢查方案有沒有寫錯」。",
    ),
    (
        "帳號、密碼或 PIN 被拒絕",
        ("密碼被拒絕", "PIN"),
        "不會自動再試，免得帳號被鎖。到「伺服器、帳號密碼和遊戲位置」重新輸入。",
    ),
    (
        "停在登入畫面，說沒有這個角色",
        ("沒有角色「",),
        "檢查方案裡的角色名稱。想讓它建立角色，把自動建立角色（create_if_missing）改成 true。",
    ),
    (
        "不肯買東西，說超過花費上限",
        (),
        "改「設定.yaml」的花費上限（spending）：0 是不限制。存檔後自動生效。",
    ),
    (
        "說沒有權限",
        ("權限",),
        "「設定.yaml」的不准清單（deny）寫了不准做的事，把需要的那一項刪掉，存檔後自動生效。",
    ),
    (
        "你在遊戲裡按了拒絕",
        ("拒絕了這個外掛",),
        "關掉那個遊戲視窗再開始一次，它會重新問。",
    ),
    (
        "一直顯示「等待授權」",
        (),
        "遊戲視窗裡有一個確認框，按允許才會動。不想被問，把「設定.yaml」的先問我（ask_in_game）寫成 false。",
    ),
    (
        "突然停下來",
        (),
        "你動了鍵盤或滑鼠就會先停，30 秒沒再動會自己接著玩，急的話按 F1。到了你設定的目標也會停。"
        "其他情況畫面上會寫原因，處理好按 F1。",
    ),
    (
        "角色死掉",
        (),
        "它會自己回儲存點、補血、再出發。短時間連死會先休息，或換弱一點的地圖。真的停住時畫面上會寫原因，處理好按 F1。",
    ),
    (
        "說已經有一個 ro-agent",
        ("已經有一個 ro-agent",),
        "先找工作列上另一個 ro-agent 視窗。真的找不到，就在工作管理員結束 ro_agent.exe，再開始一次。",
    ),
    (
        "按過緊急停止",
        (),
        "之前給的同意全部收回，選過「這次不用問」也一樣。想繼續就按 F1，再到遊戲視窗按「允許」。",
    ),
    (
        "和伺服器斷線",
        (),
        "不用處理，遊戲會自己重新連線，連上後接著玩。「設定.yaml」的意外處理（safety）寫了「keep_going: false」的話，"
        "連上後要按 F1；寫了「login_again: false」就不會重新連線，請關掉遊戲視窗，再開始一次。",
    ),
    (
        "ro-agent 視窗被關掉，遊戲還開著",
        (),
        "角色會停在原地。再開始同一個方案，它會接回原本的遊戲視窗，自己接著玩，不會開第二個。"
        "「設定.yaml」的先問我（ask_in_game）寫成 true 的話，接回後要按 F1。",
    ),
    (
        "找不到開著的遊戲",
        ("找不到開著的遊戲",),
        "只找得到從 ro-agent 開的遊戲。直接點 ro_client.exe 開的請先關掉，再選「開始玩」。",
    ),
)


def advice_for(message: str) -> list[str]:
    return [advice for _, words, advice in TROUBLES if any(word in message for word in words)]


def everything() -> str:
    rows = ["", "遇到問題時怎麼辦", ""]
    for what, _, advice in TROUBLES:
        rows += [f"● {what}", f"  {advice}"]
    rows += ["", "想馬上停下來，按 F3，或在遊戲裡按 Ctrl+Shift+F12（緊急停止）。"]
    return "\n".join(rows)
