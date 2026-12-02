# 鳥類與 Portal 整合版

整合分支：`portal-birds`。來源包含 `鳥類路徑與動作` 的已保存進度與 `portal` 分支。

## 開啟與測試

使用 Unity **6000.3.18f1** 開啟此專案。

- 電腦預覽：`Assets/vision/Portal/Integrated/PortalBirdsTest.unity`。
- 手機 AR：`Assets/vision/Portal/Integrated/AR_Integrated.unity`，已設為預設建置場景。
- 紅卡：八色鳥（沿用 test01 的原生路徑與參數）。
- 黃卡：黑面琵鷺與蒼鷺（蒼鷺採用 test01 中 GameObject (2) 的設定）。
- 藍卡：Portal 漲潮；橘卡：Portal 舞台。

預覽按 Play，左鍵拖曳圖卡；紅、黃卡靠近橘卡約 17cm 時進入 Portal，拉遠超過約 21cm 時返回。右鍵環繞、滾輪縮放，F 聚焦、R 重設鏡頭。使用原本的 VirtualCardDragger 操作。

## 編輯與打包

整合場景及 Prefab 位於 `Integrated/`，可以直接編輯與存檔。

- `Tools > TEAM2 > 鳥類整合 > 打包整合版 APK`：使用目前保存的 AR_Integrated，不重建場景，輸出 `Builds/NCKU_AR_PortalBirds.apk`。需安裝同版 Unity 的 Android Build Support。
- `Tools > TEAM2 > 鳥類整合 > 重建整合場景`：從已保存的 test01 與同學的 Portal 模組重新產生整合 Prefab/場景，會提示覆寫；手動改過的整合場景請先 Commit。
- 同學原本的 `傳送門 > 打包手機 APK` 仍輸出同學原本的 A01_Portal，請使用上面的「鳥類整合」選單建置這個版本。

鳥種對應由 AR 場景的 PortalARSpawner 與預覽各張 VirtualCard 的 flockPrefab 決定。Yellow_Wetland 包含兩個鳥類行為根物件，可以各自調整。

## 串接方式

PortalFlockAdapter 在原生路徑腳本執行前恢復模擬姿態，PortalStage 在 LateUpdate 套用傳送飛行顯示，避免前一幀的 Portal 朝向影響下一幀的路徑轉向。Animator 持續運作；停棲中的鳥在傳送期間恢復振翅，抵達後恢復原生動畫速度。活動節點不參與鳥隻移動。

PortalStage 支援 MeshRenderer/SkinnedMeshRenderer 的多材質，窗內改用 Portal/MeshInside，保留底色、貼圖與頂點色；返回時恢復原材質。舊 Sprite 鳥群經同一轉接層繼續支援。

整合 Prefab 縮放活動範圍，並同步調整蒼鷺/黑面琵鷺的世界翼展目標，以配合 10cm 圖卡。原本 test01、A01 與鳥類路徑程式保持原狀。

## 驗證與限制

Editor 批次驗證入口：`PortalBirdsBuilder.Validate`（重建整合場景後測試），`PortalBirdsBuilder.ValidateLegacy`（同學原始 Sprite 場景回歸測試）。兩者進入實際 Play Mode，成功或失敗會退出 Editor 並傳回對應代碼，請勿對正在編輯的 Editor 執行批次命令。

檢查原生移動、動畫控制器、紅黃雙卡進出、窗內遮罩、藍卡漲潮、返回後大小與材質恢復，以及來源卡消失後的返回。批次測試透過虛擬卡驗證互動，不代表已完成手機相機追蹤測試。

手機辨識、多張移動圖卡的裝置支援與 Android 效能仍需實機驗收。三種新鳥維持各自原生行為，目前藍卡作用為漲潮，未在新路徑演算法中新增藍卡驅離力。