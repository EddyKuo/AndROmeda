# ro_agent/src/ro_agent/behavior

決定下一步做什麼。`planner.py` 每次看一張畫面，由最急的開始問，只挑一步。

| 檔案 | 用途 |
| --- | --- |
| `planner.py`、`situation.py` | 挑出下一步的順序表；一張畫面在各步驟眼中的樣子 |
| `memory.py`、`until.py`、`once.py` | 記得的事、每件事記到什麼時候、同一張畫面只算一次的東西 |
| `combat.py`、`targets.py`、`monsters.py` | 用技能和普通攻擊；選哪一隻；哪些怪可以打、多重要 |
| `needs.py`、`casts.py`、`close_up.py`、`thrift.py` | 伺服器會因為缺什麼拒絕技能；怪在施法時走開；法師被貼身；SP 不夠時先用在哪一招 |
| `spell_fist.py`、`mild_wind.py`、`hatred.py`、`hiding.py`、`mech.py`、`one_blow.py`、`steal.py` | 單一職業的技能：魔力拳、溫暖的風、拳聖的憎恨、忍者的隱身、魔導機甲、補師每隻打一下、偷竊 |
| `recovery.py`、`boosts.py`、`mend.py` | 喝水、坐下；戰鬥藥水；起身或重傷後先補血再出發 |
| `escape.py`、`hazards.py`、`ground_risk.py`、`setbacks.py`、`rests.py` | 飛走；避開地上的傷害；這張圖對現在的角色會不會太危險；失敗後隔多久再試 |
| `respawn.py`、`orphans.py`、`keeping.py` | 倒下以後；遊戲斷掉時還沒有結果的動作；程式重開也不能忘的事 |
| `loot.py`、`claims.py`、`groups.py` | 撿東西；一樣東西誰還要用；整類物品的名稱 |
| `weapons.py`、`bows.py`、`shafts.py`、`gear.py`、`outfit.py`、`wishes.py` | 不賣掉唯一的武器；弓；配弓的箭；照規則換武器；穿上更好的裝備；這個職業現在想要的裝備 |
| `growth.py`、`aims.py`、`survey.py`、`earning.py`、`routes.py` | 點素質和技能；接下來的目標；給面板看的進度；缺錢時去哪裡；下一張練功圖 |
| `movement.py`、`stand.py`、`sights.py`、`mounts.py`、`voyage.py` | 走路；趕路時被追要不要打；剛才看到過什麼；上下坐騎；喵族離開小島 |
| `cart.py`、`companions.py` | 手推車；寵物、生命體和傭兵 |
| `party.py`、`company.py`、`follow.py`、`regroup.py`、`raising.py`、`encounter.py` | 補隊友；自動組隊；跟隊長；走散後會合；等復活；打王 |
| `login.py` | 從登入畫面到進入地圖 |
| `__init__.py` | 空的 |

| 資料夾 | 內容 |
| --- | --- |
| [`town/`](town/README.md) | 回城：存倉、賣、買、鑑定、精煉、轉職、傳送 |
| [`job_quest/`](job_quest/README.md) | 轉職、伊甸園、劇情和討伐任務 |

順序和理由見 [263](../../../../docs/2-dev/26-agent/263-client-agent.md)，打法見 [264](../../../../docs/2-dev/26-agent/264-agent-job-profiles.md)。
