# ro_client/src/weather

天氣、天空和光線氣氛：雨、雪、櫻花、楓葉、煙火、雲、閃電與水窪、夜晚色調、環境光塵，以及 3D 城市的日夜。

| 薑餅城下雪 | 3D 重製的普隆德拉下雨 |
| --- | --- |
| ![下雪](../../../docs/images/snow.jpg) | ![下雨](../../../docs/images/play_rain.jpg) |

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `weather.*` | 雨、雪、櫻花、楓葉、煙火、雲；由特效表或地圖觸發，可以整個關掉 |
| `rain_lightning.*` | 雨天的分岔閃電，疊在整個畫面上 |
| `rain_puddles.*` | 雨天地上的水窪、漣漪與反光 |
| `weather_sound.*` | 程式合成的雨聲和雷聲 |
| `weather_command.*` | `/weather` 指令：`snow`、`rain`、`sakura`、`leaves`、`fireworks`、`cloud`、`off` 等，只影響自己的畫面 |
| `weather_extra_hooks.*` | 主程式呼叫天空、夜晚、天氣聲音和 `/weather` 的入口 |
| `sky.*` | 天空地圖的底色和 150 朵飄動的雲 |
| `night.*` | 主角有特定狀態（EFST 149、160）時，地圖逐漸偏藍 |
| `ambient.*`、`ambient_draw.cpp` | 空氣中的光塵和斜射陽光，預設關；前者計算位置，後者繪製 |
| `city_sky.*` | 3D 重製城市的日夜與天氣：`/sky` 可選一天 30 分鐘、1 分鐘、照電腦時間或固定時刻，並指定晴、多雲、雨、雪、霧 |

## 怎麼修改

- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- 關掉天氣後要立刻停止，換地圖不能殘留。
- 相關 CTest：`ro_weather_extra_test`（`/weather` 解析、閃電）、`ro_ambient_test`。

```powershell
ctest --test-dir build -C Release -R "^ro_(weather_extra|ambient)_test$"
```

## 相關文件

- [253 ro_client 設計 §4.11](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [317 天氣開關](../../../docs/3-features/31-render/317-weather-switch.md)
- [311 HD-2D 畫面](../../../docs/3-features/31-render/311-hd2d.md)
- [243 3D 城市的日夜、天氣、水面和反鋸齒](../../../docs/2-dev/24-city/243-sky-and-weather.md)
