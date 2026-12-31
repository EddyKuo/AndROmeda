# ro_server/tests/RoServer.Core.Tests/Battle

`RoServer.Core/Battle` 傷害計算的測試。亂數固定，每一次擲骰和每個數字都是確定的。

## 內容

- `WeaponAttackTests.cs` — 普攻傷害（`WeaponAttack.Calc`），預期值依 rAthena Renewal 的公式手算。
- `AttrSizeFixTests.cs` — 讀進來的屬性表（`db/re/attr_fix.yml`）和體型修正表（`db/size_fix.yml`），以及 Renewal 的屬性修正捨入。
- `WeaponPassiveTests.cs` — 各職業的武器修練、命中、爆擊和狀態，怎麼加進普攻和武器技能。

## 怎麼修改

傷害公式的新測試放這裡；某個技能的傷害放在根目錄該職業的技能測試檔。預期值在註解寫出算式和 rAthena 的出處。

```powershell
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~RoServer.Core.Tests.Battle"
```

## 相關文件

- [225 擴充手冊 §6](../../../../docs/2-dev/22-server/225-how-to-extend.md)
