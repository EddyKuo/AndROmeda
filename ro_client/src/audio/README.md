# ro_client/src/audio

聲音：音效、背景音樂和地圖上的環境音。

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `audio.hpp`、`audio.cpp` | 播 `data/wav/` 的音效。同一個聲音 100 ms 內只開始一次，最多同時 10 份；`play_result()` 回報聲音停在哪一步（找不到檔案、解碼失敗、被限制、沒有裝置） |
| `bgm.hpp`、`bgm.cpp` | 背景音樂，在工作執行緒用 dr_mp3 解 `BGM/*.mp3`，換地圖不卡畫面 |
| `ambient_sound.hpp`、`ambient_sound.cpp` | 地圖檔裡的定點環境音（例如教堂鐘聲）：範圍、音量、循環、換地圖時停止 |

## 怎麼修改

- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- 相關 CTest：`ro_audio_result_test`（不需要音效裝置）、`ro_ambient_sound_test`。`ro_bgm_probe` 是手動程式，需要音效裝置。

```powershell
ctest --test-dir build -C Release -R "^ro_(audio_result|ambient_sound)_test$"
```

## 相關文件

- [253 ro_client 設計 §4.12](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [316 地圖環境音與 RSM2 貼圖捲動](../../../docs/3-features/31-render/316-ambient-uv.md)
