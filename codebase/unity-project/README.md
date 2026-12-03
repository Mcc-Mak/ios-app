# Stage B/C:Tuanjie 分塊串流器與 iOS 建置

此目錄為 Tuanjie 2022.3.61t15 專案根目錄。C# 腳本與套件清單已就位,並已於本機 Tuanjie
匯出 Xcode 專案 + CI macOS `xcodebuild` 未簽署封存驗證通過。目前版本 `v2.7.8`。

```mermaid
flowchart TD
  A["Stage A 輸出<br/>chunks/*.glb + manifest.json"] -->|複製到| B["Assets/StreamingAssets/Chunks/"]
  B --> C["ChunkStreamBootstrapper<br/>載入 manifest + 建立 ChunkStreamer<br/>+ 自動掛載 FpsWeapon"]
  C --> D["ChunkStreamer<br/>依攝影機半徑逐塊載入/卸載 .glb"]
  D -->|"GltfImport.Load +<br/>InstantiateMainSceneAsync"| E["com.unity.cloud.gltfast<br/>TimeBudgetPerFrameDeferAgent"]
  E --> F["HKGridWorld(Transform)<br/>Z-up→Y-up 旋轉"]
  F --> G["iOS Player Settings<br/>Bundle ID / ARM64 / iOS 16+"]
  G --> H["Xcode 匯出 → 封存 → .ipa"]
```

## 前置需求

1. **Tuanjie Hub** + **Tuanjie 2022.3.61t15** + **iOS Build Support** 模組
2. **Stage A 已完成**:已產出 `<output>/manifest.json` + `<output>/chunk_*.glb`(見 `../converter/README.md`)
3. **Xcode**(macOS,供 Stage C 封存 `.ipa`;Windows 僅能開發/測試,無法建置 iOS)

## 首次開啟專案(安裝 Tuanjie 後)

1. Tuanjie Hub → Add → Add project from disk → 選此目錄(`codebase/unity-project/`)。
2. 開啟專案 → Package Manager 確認 `Unity glTFast`(`com.unity.cloud.gltfast` 6.0+)已安裝。
3. 等待編譯 → 修正任何 API 差異(見下方「已知待驗證」)。
4. 場景入口 `Main.unity` 已預掛 `ChunkStreamBootstrapper`(會自動掛載 `FpsWeapon` 與確保 `AudioListener`)。

## 放入分塊資料

```bash
# 假設 Stage A 輸出在 ~/chunks_out
mkdir -p codebase/unity-project/Assets/StreamingAssets/Chunks
cp ~/chunks_out/manifest.json codebase/unity-project/Assets/StreamingAssets/Chunks/
cp ~/chunks_out/chunk_*.glb   codebase/unity-project/Assets/StreamingAssets/Chunks/
```

iOS 上 `Application.streamingAssetsPath` 指向封裝內唯讀目錄,`file://` 前綴由 `ChunkStreamer.GetChunkPath` 自動加上。

## 場景設定

1. 新增空 GameObject,命名 `GridStreamer`,掛上 `ChunkStreamBootstrapper`。
2. Inspector 指派:
   - **Config**:Assets > Create > HKGrid > ChunkStreamConfig(產生後調整半徑/預算)
   - **Camera**:主攝影機
3. 主攝影機掛上 `TouchPlayerController`(觸控:隱藏搖桿 pan/tilt + 右拖視角 + 捏合縮放 +
   雙擊右鍵跳躍;桌面 WASD/滑鼠)。`FpsWeapon` 由 Bootstrapper 自動掛載(無需手動)。
4. 攝影機起始位置:在 Bootstrapper 勾選 `Override Start Pos`,設 `Start Local Pos`(本地網格座標,公尺)。預設 `(0, 80, 0)` = 圖幅中心上空 80 m。
5. Play → Console 應印出 manifest 摘要 + `[FpsWeapon] 初始化完成` + 授權標註,分塊依攝影機位置逐塊載入。

## 座標系轉換

| 空間 | 軸向 | 說明 |
|---|---|---|
| HK 1980 Grid(EPSG:2326) | X=東, Y=北, Z=上(Z-up) | Stage A 的 manifest `origin` 與 chunk 座標 |
| 本地網格座標(已置中) | X=東, Y=北, Z=上(Z-up) | manifest 的 bbox/centroid(已減 origin) |
| Unity 世界座標 | X=東, Y=上, Z=南(Y-up) | `HKGridWorld` 套用 −90° X 旋轉轉換 |

`ChunkStreamer` 內部將攝影機世界座標逆旋轉回本地網格座標,以 manifest centroid 計算距離,決定載入/卸載。旋轉不改變距離,故串流邏輯正確。

## iOS Player Settings(Stage C)

於 Project Settings > Player > iOS 設定:

| 設定 | 值 | 原因 |
|---|---|---|
| Bundle Identifier | `com.mccmak.hkgridvoxel` | App bundle ID |
| Scripting Backend | IL2CPP | iOS 必備(ARM64) |
| Target Device | iPhone | |
| Target iOS Version | 16.0 | 與既有 App 一致 |
| Architecture | ARM64 | iOS 必備 |
| Camera Usage Description | (若用 ARKit) | 純飛覽不需 |
| Color Space | Linear | glTF/PBR 正確呈現 |
| Strip Engine Code | Yes | 縮小 .ipa |
| Product Name | `HK_FPS`(ASCII) | xcodebuild 產生乾淨檔名;顯示名稱「港版 FPS」由 `export_xcode_project.ps1` 寫入 `Info.plist` 的 `CFBundleDisplayName` |

**未簽署建置**(對應 ADR-001,供側載):在 Build Settings 取消簽署,或建置後以 `CODE_SIGNING_ALLOWED=NO` 封存。Xcode 端 `Product > Archive` 後,以 AltStore/SideStore/Sideloadly 用免費 Apple ID 簽署。

## 已驗證項目

以下 C# API 已於 v2.7.8 本機 Tuanjie 匯出 + CI `xcodebuild` 封存驗證通過:

1. **`GltfImport`** — `GltfImport` + `InstantiateMainSceneAsync` + `Dispose()` 流程正常。
2. **`TimeBudgetPerFrameDeferAgent`** — 影格預算載入運作中。
3. **`ImportSettings`** — 欄位名稱對照 6.0 API 無誤。
4. **`JsonUtility` 與 manifest.json** — `long` 型別(totalBytes)反序列化正常。
5. **`FpsWeapon.cs`** — 程序化視模 + 命中掃描(150m)+ 命中碰撞效果(spark+glow+light+碎屑)+ 動態準星(描邊)+ 命中標記動畫(描邊)+ 彈藥 HUD(高對比 + 行動 2.5× 縮放)+ 自動裝填 + 搖晃 sway + 後座力 kick + 槍聲 + 命中音 + `AudioListener` 確保皆於 v2.7.8 編譯通過。
6. **`DebugOverlay.cs`** — 日誌面板(20% 不透明背景 + 標題「日誌面板」;v2.7.8 可捲動日誌區 + 自動追蹤底部)+ 「日誌面板」文字切換按鈕(高對比深色面板 + 邊框 + 陰影;行動 2.5× 縮放)於 v2.7.8 編譯通過。
7. **`ChunkStreamBootstrapper.cs`** — 啟動 splash「港版 FPS」(粗體 + 描邊)3 秒後進入載入頁於 v2.7.8 編譯通過。
6. **IL2CPP + shader stripping** — `BuildIOS.cs` 的 `EnsureGltfFastShadersIncluded()` 已驗證防藍屏。

如遇 API 升級(如 glTFast 7.0),對照 [glTFast API 文件](https://docs.unity3d.com/Packages/com.unity.cloud.gltfast@6.0/api/index.html)調整簽名。

## 檔案清單

```
codebase/unity-project/
├── Packages/
│   └── manifest.json              # glTFast + UGUI + WebRequest 模組
├── Assets/
│   ├── Scripts/
│   │   ├── ChunkManifest.cs            # manifest.json 資料模型
│   │   ├── ChunkStreamConfig.cs        # ScriptableObject 設定
│   │   ├── ChunkStreamer.cs            # 核心串流器(gltfImport + 空間載入/卸載)
│   │   ├── ChunkStreamBootstrapper.cs  # 場景入口(載 manifest + 驅動 + 自動掛載 FpsWeapon)
│   │   ├── TouchPlayerController.cs    # 觸控/桌面操控(攝影機=玩家)
│   │   ├── FpsWeapon.cs                # FPS 武器系統(視模/射擊/準星/槍聲)
│   │   └── DebugOverlay.cs             # 螢幕診斷
│   ├── Editor/
│   │   ├── BuildIOS.cs                 # 著色器 stripping 防護 + iOS 匯出
│   │   └── SetupScene.cs               # 場景建置工具(掛載元件 + 圖層 8 Viewmodel)
│   └── StreamingAssets/
│       └── Chunks/                     # Stage A 產物放此(manifest.json + *.glb,gitignored)
└── README.md                           # 本檔
```

`ProjectSettings/`、`Library/`、`Temp/` 等由 Tuanjie 首次開啟時自動產生,已加入 `.gitignore`。
分塊資料由 `export_xcode_project.ps1 -ChunksSource` 於 Xcode 匯出時注入 `StreamingAssets/Chunks/`。
