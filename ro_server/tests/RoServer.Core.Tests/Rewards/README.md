# ro_server/tests/RoServer.Core.Tests/Rewards

打倒魔物之後的獎勵：經驗、掉寶、自動撿取、地上物品。

## 內容

- `RewardEnv.cs` — 共用環境：60x60 的空地、手動時鐘、依序給值的亂數、會記錄封包的假玩家。
- `ExperienceTests.cs` — 經驗表、升級時得到的能力點數、一次升好幾級、死亡時扣經驗和防止扣經驗的道具。
- `MobRewardTests.cs` — Renewal 的等級差懲罰對經驗和掉寶率的影響。
- `FloorItemTests.cs` — 地上物品的顯示、消失時間、撿取距離和撿取優先權。
- `AutoLootTests.cs` — `@autoloot` 的自動撿取。
- `HomIdleShareTests.cs` — 只有生命體出手時，閒置主人的經驗。
- `SpecialItemBroadcastTests.cs` — 物品表標了公告的掉寶，以及不給獎勵的魔物身上它撿過的道具。
- `MapDropTests.cs` — 地圖額外的掉落、掉落物的隨機屬性、寶箱。
- `MapFlagRewardTests.cs` — 地圖旗標對掉寶、經驗和死亡懲罰的影響，例如城鎮和轉職地圖不扣經驗。

## 怎麼修改

用 `RewardEnv` 搭環境，把亂數排好要的值，掉寶和機率才會固定。預期值在註解寫出依據的 rAthena 程式位置。

```powershell
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~RoServer.Core.Tests.Rewards"
```
