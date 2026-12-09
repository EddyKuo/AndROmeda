# 技能測試總帳

> 本頁由 `tools/testing/skill_ledger.py` 產生，不要手改；人工註記寫在 [skill-ledger-notes.tsv](skill-ledger-notes.tsv)，逐列資料在 [skill-ledger.tsv](skill-ledger.tsv)。

每個技能只記一次（第一個學得到的職業）。狀態的意思：

- **已完成**：實測有效果或是被動技能，或人工看過確認。不再重測。
- **伺服器規則**：伺服器拒絕（地圖、目標職業、道具、機率等）。不再重測。
- **待重測**：沒測過，或上次測完之後 client 有修正。下一輪只測這些。
- **待處理**：測過但沒效果或伺服器沒回應，也還沒有修正。修好後在註記檔加一筆 `fixed`，才會排進重測。

| 狀態 | 技能數 |
| --- | --- |
| 已完成 | 897 |
| 伺服器規則 | 240 |
| 待重測 | 0 |
| 待處理 | 0 |
| 合計 | 1137 |

## 各職業

| 職業 | 已完成 | 伺服器規則 | 待重測 | 待處理 |
| --- | --- | --- | --- | --- |
| Novice | 3 | 0 | 0 | 0 |
| Swordman | 9 | 1 | 0 | 0 |
| Magician | 12 | 2 | 0 | 0 |
| Archer | 7 | 0 | 0 | 0 |
| Acolyte | 12 | 3 | 0 | 0 |
| Merchant | 11 | 0 | 0 | 0 |
| Thief | 8 | 2 | 0 | 0 |
| Knight | 12 | 0 | 0 | 0 |
| Priest | 13 | 4 | 0 | 0 |
| Wizard | 12 | 2 | 0 | 0 |
| Blacksmith | 23 | 1 | 0 | 0 |
| Hunter | 10 | 9 | 0 | 0 |
| Assassin | 11 | 1 | 0 | 0 |
| Crusader | 12 | 0 | 0 | 0 |
| Monk | 16 | 1 | 0 | 0 |
| Sage | 16 | 6 | 0 | 0 |
| Rogue | 11 | 6 | 0 | 0 |
| Alchemist | 10 | 10 | 0 | 0 |
| Bard | 8 | 11 | 0 | 0 |
| Dancer | 6 | 3 | 0 | 0 |
| Gunslinger | 22 | 0 | 0 | 0 |
| Ninja | 21 | 2 | 0 | 0 |
| Lord Knight | 7 | 1 | 0 | 0 |
| High Priest | 3 | 1 | 0 | 0 |
| High Wizard | 6 | 0 | 0 | 0 |
| White Smith | 4 | 1 | 0 | 0 |
| Sniper | 4 | 0 | 0 | 0 |
| Assassin Cross | 3 | 2 | 0 | 0 |
| Paladin | 4 | 0 | 0 | 0 |
| Champion | 3 | 1 | 0 | 0 |
| Professor | 6 | 2 | 0 | 0 |
| Stalker | 3 | 1 | 0 | 0 |
| Creator | 2 | 1 | 0 | 0 |
| Clown | 2 | 4 | 0 | 0 |
| Taekwon | 17 | 0 | 0 | 0 |
| Kwonsung | 9 | 9 | 0 | 0 |
| Soullinker | 7 | 20 | 0 | 0 |
| Rune Knight | 13 | 0 | 0 | 0 |
| Warlock | 12 | 12 | 0 | 0 |
| Ranger | 20 | 3 | 0 | 0 |
| Arch Bishop | 20 | 1 | 0 | 0 |
| Mechanic | 24 | 6 | 0 | 0 |
| Glt. Cross | 14 | 4 | 0 | 0 |
| Royal Guard | 20 | 0 | 0 | 0 |
| Sorcerer | 20 | 7 | 0 | 0 |
| Minstrel | 10 | 14 | 0 | 0 |
| Wanderer | 3 | 0 | 0 | 0 |
| Sura | 21 | 2 | 0 | 0 |
| Genetic | 18 | 0 | 0 | 0 |
| Shadow Chaser | 9 | 13 | 0 | 0 |
| Super Novice | 3 | 0 | 0 | 0 |
| Kagerou | 19 | 6 | 0 | 0 |
| Oboro | 2 | 1 | 0 | 0 |
| Rebellion | 16 | 4 | 0 | 0 |
| Summoner | 34 | 1 | 0 | 0 |
| Star Emperor | 11 | 9 | 0 | 0 |
| Soul Reaper | 10 | 7 | 0 | 0 |
| Dragon Knight | 12 | 1 | 0 | 0 |
| Meister | 16 | 1 | 0 | 0 |
| Shadow Cross | 10 | 1 | 0 | 0 |
| Arch Mage | 19 | 0 | 0 | 0 |
| Cardinal | 17 | 0 | 0 | 0 |
| Windhawk | 14 | 0 | 0 | 0 |
| Imperial Guard | 13 | 3 | 0 | 0 |
| Biolo | 15 | 2 | 0 | 0 |
| Abyss Chaser | 14 | 2 | 0 | 0 |
| Elemental Master | 10 | 8 | 0 | 0 |
| Inquisitor | 12 | 6 | 0 | 0 |
| Troubadour | 10 | 6 | 0 | 0 |
| Sky Emperor | 11 | 5 | 0 | 0 |
| Soul Ascetic | 13 | 4 | 0 | 0 |
| Shinkiro | 20 | 1 | 0 | 0 |
| Night Watch | 17 | 0 | 0 | 0 |
| Hyper Novice | 15 | 0 | 0 | 0 |
| Spirit Handler | 15 | 3 | 0 | 0 |

## 待重測（0）

| 技能 | 職業 | 對象 | 上次結果 | 原因 | 註記 |
| --- | --- | --- | --- | --- | --- |

## 待處理（0）

| 技能 | 職業 | 對象 | 上次結果 | 原因 | 註記 |
| --- | --- | --- | --- | --- | --- |
