> **目前分支：portal-birds（鳥類整合版）**
>
> 已整合紅卡八色鳥、黃卡黑面琵鷺＋蒼鷺，以及 Portal 進出、地形與漲潮。
> 電腦請開 `Assets/vision/Portal/Integrated/PortalBirdsTest.unity`；手機場景為 `AR_Integrated.unity`。
> 操作、重建與整合版 APK 選單請看 [整合說明](Assets/vision/Portal/Integrated/INTEGRATION.md)。以下保留原 Portal 模組說明。

# NCKU AR PROGRAM TEAM2 — `portal` 分支說明

這個分支在原本的 AR 鳥群專案上，加了一張 **橘卡（傳送門舞台）**，以及兩種**不用手機也能測試**的模式。

> **原本的東西都沒有改。** `A01.unity`、`FlockController`、`ImageCubeSpawner`、`BlueCardRepulsor`、`ImageTargets` 都保持原樣。
> 新功能都是另外加的檔案或另外複製出來的場景，放在 `Assets/vision/Portal/` 和 `Assets/vision/Webcam/`。

---

## 一、橘卡在做什麼

橘卡上是一座一層一層撕紙疊成的**沙漠小島**，中間有一個圓形的**傳送窗**。

每一群鳥都會走一遍這個故事：

1. **俯衝**：紅卡或黃卡靠近橘卡（約 17cm 內），鳥群一隻一隻俯衝進中央的窗口。
2. **窗內**：鳥群在窗內停一下，窗口周圍那一圈紙先翻成家鄉的顏色，提示「要出來了」。
3. **噴發**：鳥群從窗口噴出，螺旋往外飛。鳥飛過的地方會變成家鄉的地形，鳥群像畫筆一樣把地形畫到沙漠上：
   - 紅卡 → **高山**
   - 黃卡 → **峽谷**
4. **群飛**：地形擴散完，鳥群在新地形上方群飛。
5. **回家**：卡片拿遠（超過約 21cm）或拿走，鳥群先收回窗口，地形跟著縮回去，然後鳥飛回自己的卡片。

其他效果：

- 紅、黃兩群都在時，兩種地形各佔一邊，朝向各自卡片的方向。
- **藍卡**靠近橘卡時，小島低處會**漲潮**，海的風格參考藍卡的浮世繪巨浪。藍卡原本的驅鳥功能照常運作。
- 鳥群會在地形上投下影子。
- 沙丘每次出現都是隨機生成的。
- 窗內有兩層撕紙隧道，洞底是版畫風格的地形圖，留給靠近看的人當彩蛋。

---

## 二、Unity 選單

所有工具都在 **Tools → TEAM2** 底下：

```
Tools → TEAM2
├─ 傳送門
│   ├─ 虛擬卡測試        ← 電腦上用滑鼠拖虛擬卡
│   ├─ 打包手機 APK      ← 做出手機 AR 版
│   └─ Webcam 測試       ← 電腦鏡頭 + 實體卡
└─ Android 打包
    └─ 套用低記憶體限制  ← 原本就有的工具，只是搬了位置
```

> ⚠️ 這三個傳送門選單都會**重新產生**場景。**不要在產生出來的場景裡手動改東西**，再按一次選單就會被蓋掉。
> 要調整請改 `PortalStage` 的參數或改程式（見第四節）。

### 1. 虛擬卡測試

產生 `Assets/vision/Portal/PortalTest.unity`：一張虛擬桌面，加上紅、黃、藍、橘四張可以用滑鼠拖的卡。不需要手機或鏡頭。

按 ▶ Play 之後：

| 操作 | 作用 |
|---|---|
| 左鍵拖曳 | 移動卡片（拖的時候滾滾輪可以旋轉） |
| 右鍵拖曳 | 環繞視角 |
| 中鍵拖曳（或 Shift＋右鍵） | 平移視角 |
| 滾輪 | 縮放 |
| **F** | 拉近看傳送門 |
| **T** | 從正上方看進窗內 |
| **R** | 回到初始視角 |
| **G** | 重新隨機生成沙丘 |

**日常調效果用這個最快。**

### 2. 打包手機 APK

一鍵產生裝在手機上的 AR 版。它會依序做這些事：

1. 建立傳送門 Prefab：`Portal/PortalStage_AR.prefab`。
2. 建立新的圖卡庫 `Portal/ImageTargets_Portal.asset`。內容是原本的紅、黃、藍卡，再加上橘卡 `Orange_Stage_Target`（10cm）。
3. 把 `A01.unity` **複製**成 `Portal/A01_Portal.unity`，在複本裡：
   - 把 `ImageCubeSpawner` 換成 `PortalARSpawner`。紅、黃卡一樣會生出鳥群，認到橘卡時會生出傳送門。
   - 改用新的圖卡庫，並把同時追蹤的卡片數調成 4。
4. 檢查圖卡庫和傳送門 Prefab 有沒有接好，沒接好就直接報錯，不會繼續打包。
5. 切換到 Android 平台，**只用 `A01_Portal` 這一個場景**打包，輸出到 `Builds/NCKU_AR_Portal.apk`。`Builds/` 在 `.gitignore` 裡，不會被上傳。

> 第一次打包大概要 10～30 分鐘，這段時間 Unity 會卡住，這是正常的。
> `A01_Portal.unity` 每次都會被刪掉重建，**不要在裡面手動改東西**。

### 3. Webcam 測試

產生 `Assets/vision/Webcam/WebcamTest.unity`：用電腦鏡頭當背景，靠**顏色**找出畫面裡的紅、黃、藍、橘卡。

- 橘卡出現的位置會長出傳送門。之後就算鏡頭看不到橘卡，傳送門也會留在原地，避免正在裡面的鳥群跟著消失。
- 紅、黃、藍卡的效果跟虛擬卡測試一樣。
- 畫面左上角會顯示每張卡有沒有被看到。

限制：

- 只有 2D 位置，卡片傾斜不會反映出來。
- 光線或背景顏色太接近時會認錯。**橘色夾在紅、黃中間，最容易認錯**。可以到 `WebcamCardTracker` 的「顏色偵測」調色相範圍，橘色的預設值是 0.04～0.10。
- 目前上傳的 `WebcamTest.unity` 是舊版，裡面還沒有橘卡。**請先按一次選單重新產生。**

### 4. 套用低記憶體限制（原本就有）

打包 Android 時把編譯執行緒限制成 1 條，避免記憶體不夠而當掉。Unity 開啟時和每次打包前都會**自動套用**，平常不用按。

---

## 三、檔案說明

### `Assets/vision/Portal/`

| 檔案 | 作用 |
|---|---|
| `PortalStage.cs` | **核心。** 掛在橘卡上，負責上面整套故事流程：鳥的飛行路線、地形擴散、漲潮、影子。可以調的參數都在它的 Inspector 裡，每一欄都有中文 Tooltip。 |
| `PortalARSpawner.cs` | 手機 AR 版的生成器，取代 `A01_Portal` 裡的 `ImageCubeSpawner`。原本的 `ImageCubeSpawner` 沒有改。 |
| `FlockSoftBoundary.cs` | 把鳥群原本方形的飛行範圍改成圓的，鳥飛到邊緣時會縮小淡出，看不出瞬移。是另外加上的元件，沒有改 `FlockController`。 |
| `VirtualCard.cs` | 虛擬卡，在虛擬卡測試裡代替手機認到的實體卡。 |
| `VirtualCardDragger.cs` | 虛擬卡測試的滑鼠和鍵盤操作。 |
| `Editor/PortalSceneBuilder.cs` | 「虛擬卡測試」選單，**也是三個選單共用的傳送門本體**，見第四節。 |
| `Editor/PortalARBuilder.cs` | 「打包手機 APK」選單。 |
| `Shaders/` | 傳送門用的 10 個 Shader：傳送窗遮罩（Stencil）、撕紙地形、海、洞底地形圖、窗內的鳥等。 |
| `Materials/` | 由選單自動產生和更新的材質。 |
| `PortalTest.unity`、`A01_Portal.unity`、`PortalStage_AR.prefab`、`ImageTargets_Portal.asset` | 由選單**自動產生**的檔案。 |

### `Assets/vision/Webcam/`

| 檔案 | 作用 |
|---|---|
| `WebcamCardTracker.cs` | 開電腦鏡頭，用顏色找出四張卡，讓錨點跟著卡移動。 |
| `Editor/WebcamSceneBuilder.cs` | 「Webcam 測試」選單。 |
| `WebcamTest.unity` | 由選單自動產生的場景。 |

### 其他

| 檔案 | 改了什麼 |
|---|---|
| `Assets/Editor/LowMemoryAndroidBuild.cs` | 只改了選單位置（`Tools/Android Build/...` 改到 `Tools/TEAM2/Android 打包/...`），功能沒變。 |

---

## 四、要改傳送門的話，改哪裡？

三個選單都用 `Editor/PortalSceneBuilder.cs` 裡的**共用程式**來建立傳送門，所以只要改一個地方：

| 想改的東西 | 改哪裡 |
|---|---|
| 傳送門的行為：故事節奏、觸發距離、飛行、地形、漲潮 | `PortalStage.cs`，或它在 Inspector 的參數 |
| 傳送門的組成：地形層數、窗口大小、窗內隧道 | `PortalSceneBuilder.BuildPortal` |
| 傳送門的材質 | `PortalSceneBuilder.EnsurePortalMaterials` |
| 卡圖、鳥群 Prefab 路徑、卡片尺寸 | `PortalSceneBuilder` 上方「三個選單共用」那一段 |
| 藍卡驅離的設定 | `PortalSceneBuilder.AddBlueRepulsor` |
| 只有虛擬卡測試才有的東西：桌面、鏡頭、卡片擺放 | `PortalSceneBuilder.Build()` |

改完之後，**重新按一次對應的選單**，場景才會更新。產生好的舊場景不會自己變。

---

## 五、`PortalStage` 常用參數

選取橘卡（虛擬卡測試裡的 `Card_Orange_Stage`）就能在 Inspector 看到：

| 類別 | 常調的參數 |
|---|---|
| 觸發距離 | `Enter Radius`（靠多近開始飛進去，預設 0.17m）、`Exit Radius`（拿多遠才飛回家，預設 0.21m） |
| 故事節奏 | `Inside Dwell`（在窗內停幾秒） |
| 噴發與螺旋 | 每隻鳥飛多久、繞幾圈、噴多高 |
| 撕紙地形 | 小島半徑、`Random Seed`（每次隨機或固定沙丘） |
| 鳥的影子 | 影子濃度，設 0 就沒有影子 |
| 漲潮 | `Sea Radius`（藍卡靠多近會漲潮）、海平面最高到多高 |

---

## 六、注意事項

- 這個分支是從比較早的 `main`（`cf56064`）分出來的。之後 `main` 又有新的提交，例如 `Sync current Unity scenes, bird assets and flight scripts`。要合併回 `main` 時，請先確認 `FlockController` 和鳥群 Prefab 有沒有衝突。
- Unity 版本：**6000.3.18f1（Unity 6.3 LTS）**。
