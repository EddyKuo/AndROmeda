# 天氣開關（設定視窗）

2026-12-10 加入。設定視窗（Alt+O）「畫面」底下多一列「天氣（雨、雪、櫻花等）」，可以關掉之前做的天氣系統（[screen-weather.md](../../archive/ro-client-features/screen-weather.md)、[weather-extra.md](../../archive/ro-client-features/weather-extra.md)）。預設是開。

## 1. 關掉時會停掉什麼

`Weather` 類別畫的天氣全部停掉：雪、雨（含閃電、水窪和雨聲）、櫻花、楓葉、煙火、天氣雲。來源不分：

- 伺服器送的天氣效果，例如 rathena 地圖旗標的雪或雨，會以效果 ID 送來（`ro_client/src/render/render_effects.cpp` 的 `Weather::handles` 分支）。
- 地圖本身的天氣：`xmas` 下雪、`comodo` 放煙火、`einbroch` 起雲（`ro_client/src/weather/weather.cpp` `Weather::enter_map`，照 roBrowserLegacy `src/DB/Effects/WeatherEffect.js` 的 `Weather.effects`）。
- 自己打的 `/weather snow`、`/weather rain` 等。開關關著時，回覆後面會加一句「（天氣在設定視窗 Alt+O 裡關著，打開後才會出現）」。

不受影響的：

- HD-2D 的光塵和陽光束（`/weather dust`、`/weather sunbeam`）。它們在圖形選項裡有自己的開關。
- 天空顏色與天空雲（`Sky`）、夜晚色調（`Night`）。這兩個屬於地圖本身的樣子，不算天氣。

## 2. 做法

- `ClientSettings::weather`（`ro_client/src/windows/settings_window.hpp`），偏好設定存成 `Client.weather`（`ro_client/src/app/preferences.cpp`）。命令列 `--no-weather` 會讓這次啟動先關著，也不會寫回偏好設定，跟 `--no-fog` 一樣。
- 每一格在處理這張地圖的天氣事件之前，呼叫 `Weather::set_enabled(settings.weather, now)`（`render_effects.cpp`）。設定沒變時什麼都不做。
- 關掉：正在下的天氣立刻清掉，跟換地圖一樣（雨會送出停止雨聲的事件）。不用 `/weather off` 的淡出，因為雪的淡出要 25 秒（`fadeout_tail_ms` = 1000 個 25 ms tick），當作開關太慢。
- 關著時 `Weather::start` 一律回 `false`，但會記下這張地圖要求過的天氣（每種只記最後一個，`held_`）。關掉那一刻正在下的也記下來。
- 打開：記下來的天氣重新開始，所以不用重進地圖就會看到。換地圖時清空這份記錄。

## 3. 驗證（2026-12-10）

`tools/mcp/scenarios/weather_switch_case.py`，地圖用有自己雪景的 `xmas`：

- `--mode offline`：一般啟動是開 → 關 → 開 → 關 → 開，每一步都讀 `state.weather`。關掉時 `active` 是空字串，打開約 2 秒後雪花有 160 片左右。另外用 `--no-weather` 啟動，一開始沒有雪，打開後才下。用控制指令 `{"cmd":"settings","weather":...}` 切換，因為離線時沒有設定視窗。全部檢查通過。
- `--mode online`：skilltest2 `@warp xmas`，按 Alt+O 點「天氣」那一列，結果跟離線一樣。關著時打 `/weather rain`，沒有下雨，回覆帶著上面那句提示。打開後雪和雨一起出現（`snow 160 rain 571/8/20`）。最後打 `/weather off`。角色資料表在測試前存了快照，測完寫回並比對，`restored_equal: true`。
- 截圖是 Gravity 的美術素材，不進 Git。

## 4. 控制介面

- `state` 多一個欄位 `weather`：`enabled`（設定值）、`active`（`Weather::describe()`，例如 `" snow 160"`，沒有天氣時是空字串）。
- 控制指令 `settings` 多收一個 `weather`：true 或 false，可以和 `hd_textures` 一起送（[mcp-control.md](mcp-control.md) §3.2）。
