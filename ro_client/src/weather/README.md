# ro_client/src/weather

天氣、天空和光線氣氛：雨、雪、櫻花、楓葉、煙火、雲、閃電與水窪、夜晚色調、環境光塵，以及 3D 城市的日夜。

## 內容

- `weather.*`：由特效表或地圖觸發的天氣，可以整個關掉。
- `rain_lightning.*`、`rain_puddles.*`、`weather_sound.*`：雨天的閃電、水窪和雨聲雷聲。
- `weather_command.*`：client 端的 `/weather` 聊天指令。
- `weather_extra_hooks.*`：主程式呼叫上面這些部分的少數入口。
- `sky.*`：天空地圖的底色和飄動的雲。
- `night.*`：角色有特定狀態時地圖逐漸偏藍。
- `ambient.*`、`ambient_draw.cpp`：環境光塵和斜射陽光，預設關。
- `city_sky.*`：3D 城市的時刻與天氣（`/sky`），把城市天氣接到 client 原有的雨雪。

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
