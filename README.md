# 候鳥共創領域｜NCKU AR PROGRAM TEAM2

成大「實虛共構互動設計」第二組的手機 AR 作品。玩家認領一種鳥，再用手機鏡頭辨識桌上的實體圖卡。把鳥卡移向橘色舞台卡，鳥群會進出傳送窗，帶動撕紙地景或潮水變化。三種鳥都完成後，就能用多張卡組合自己的地景。

## 遊玩流程

**首頁 → 選鳥 → 實體卡牌任務 → 完成並返回選鳥 → 解鎖自由創作**

| 順序 | 場景 | 互動 |
| --- | --- | --- |
| 1 | [首頁](Assets/vision/UI_Home.unity) | 按「開始」進入選鳥頁 |
| 2 | [選鳥頁](Assets/vision/UI_BirdSelection.unity) | 任意選擇三種鳥，查看已完成的任務 |
| 3 | [B01・黑面琵鷺](Assets/vision/B01.unity) | 藍卡＋橘卡，觀察鳥群與漲潮 |
| 4 | [B02・八色鳥](Assets/vision/B02.unity) | 紅卡＋橘卡，觀察鳥群與地景擴散 |
| 5 | [B03・蒼鷺](Assets/vision/B03.unity) | 黃卡＋橘卡，觀察鳥群與地景擴散 |
| 6 | [B04・自由創作](Assets/vision/B04.unity) | 搭配紅、黃、藍鳥卡與橘色舞台卡，自由組合鳥群、地景與潮水 |

手機允許相機權限後，讓橘卡與該任務的鳥卡同時入鏡。把鳥卡移近橘卡並保持位置，等鳥群進窗、飛出，地景或漲潮達到完成條件。按「完成並返回選鳥」可以查看進度。完成紀錄儲存在目前裝置，已完成的任務可以重玩。

使用 [AR 圖卡庫](Assets/vision/Portal/ImageTargets_Portal.asset) 對應的原始圖樣，四張參考圖在 Unity 中皆設定為 10 × 10 公分。

## 在 Unity 開啟與測試

1. 使用 Unity Hub 安裝 **Unity 6.3 LTS（6000.3.18f1）**。若要輸出 APK，一併安裝 **Android Build Support**、**Android SDK & NDK Tools** 和 **OpenJDK**。
2. 下載或複製儲存庫，在 Unity Hub 加入包含 `Assets`、`Packages` 和 `ProjectSettings` 的專案根目錄。
3. 選 **Tools → TEAM2 → UI任務整合 → 開啟首頁**，將 Game 視窗設為直式 9:16，再按 Play 測試選單與場景切換。
4. 要用滑鼠測試地景，開啟 [PortalTest](Assets/vision/PortalTest.unity) 後按 Play。用左鍵拖曳虛擬卡、右鍵旋轉視角、滾輪縮放。B01～B04 的實體卡牌辨識與手機效能須在支援 ARCore 的 Android 手機上驗證。

若要從 0／3 重新測試解鎖流程，可在 Editor 選 **Tools → TEAM2 → UI任務整合 → 清除測試進度**。

## 打包 Android APK

在 Unity 選 **Tools → TEAM2 → UI任務整合 → 打包含UI的AndroidAPK**。工具會按上表順序將六個場景打進同一支 APK，讓 App 從首頁啟動。

- 輸出路徑為 `Builds/NCKU_PortalBirds_UI.apk`。
- 目前設定為 **ARM64**，最低 **Android 10（API 29）**。手機須支援 ARCore。
- GitHub 保存 Unity 原始專案。APK 由各次建置產生於本機。

## 專案結構

| 路徑 | 內容 |
| --- | --- |
| [`Assets/vision`](Assets/vision) | 場景、AR 圖卡庫、圖卡素材與 Portal 材質／Shader |
| [`Assets/Resources`](Assets/Resources) | 單鳥模型 Prefab、鳥群 Prefab、地形與傳送門 Prefab |
| [`Assets/script`](Assets/script) | UI 介面、鳥群行為、卡牌追蹤與互動、地形與傳送門，以及 Editor 打包工具 |
| [`Assets/PortalBirdsUI`](Assets/PortalBirdsUI) | 首頁與選鳥頁的圖像、按鈕與中文字型 |

`JourneyARSpawner` 接收 AR Foundation 的圖卡追蹤結果並生成內容，`PortalStage` 負責鳥群進出窗和地景變化，`BirdJourneySession` 與 `PortalBirdsMissionController` 管理場景切換、任務判定和進度。移動 Unity 資源時，請連同對應的 `.meta` 檔一起提交，以保留場景和 Prefab 的參照。

中文字型 Noto Sans CJK TC Regular 採 SIL Open Font License 1.1。 [字型授權全文](Assets/PortalBirdsUI/Resources/JourneyUI/OFL.txt)
