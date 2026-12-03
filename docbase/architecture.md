# 架構概觀

ios-app 是一套**零成本 iOS CI/CD pipeline**,以未簽署建置 + GitHub Release 部署 IPA,支援免費 Apple ID 側載。全程僅用內建 `GITHUB_TOKEN`,無任何 Apple 機密。(原 Pages 饋流設計見下文——`deploy:docs` 已停用,儲存庫為 private。)

## Pipeline 觸發與流程

```mermaid
flowchart TD
  A["push / PR / 排程 / 手動"] -.停用.-&gt; D["cicd.yml<br/>deploy:docs（if: false）"]
  M["workflow_dispatch<br/>+ release_tag"] --&gt; C["build:ipa<br/>（含發行）"]
  C --&gt; F[("Release: .ipa / .dSYM.zip / manifest.json")]
  C -.停用.-&gt;|"needs + if: always()（已 if:false）"| D
  D -.停用.-&gt; G["deploy:docs<br/>產生 apps.json + deploy-pages"]
  G -.停用.-&gt; H["https://mcc-mak.github.io/ios-app/apps.json<br/>（已停用,儲存庫 private）"]
  I["每日 ~06:17 UTC"] -.停用.-&gt; D
  J["每週一"] --&gt; K["dependabot<br/>github-actions"]
```

> `test:sast` job 已移除（原始 Swift 測試 + CodeQL Swift 隨 Swift 專案刪除）。`build:ipa` 僅 `workflow_dispatch` 觸發，下載預先匯出的 Xcode 專案（`xcode-export-*` Release）後執行 `xcodebuild` 未簽署封存，並直接上傳資產至目標 Release（`release:ipa` 已併入）。**`deploy:docs` 已停用（`if: false`，儲存庫為 private，GitHub Pages 需付費方案）**——IPA 直接由 GitHub Releases 下載，入口網站與 `apps.json` 饋流不再自動部署。

## 資料流

```mermaid
sequenceDiagram
  participant Disp as workflow_dispatch
  participant Build as build:ipa
  participant XExp as xcode-export-* Release
  participant GH as GitHub Release
  Note over Build,GH: deploy:docs 已停用（if:false,儲存庫 private）
  Disp->>Build: 觸發(release_tag)
  Build->>XExp: 下載預先匯出 Xcode 專案
  Build->>Build: xcodebuild archive(未簽署)
  Build->>GH: gh release create + upload(.ipa + .dSYM.zip + manifest.json)
```

建置物從 Xcode 流到使用者裝置（IPA 直接由 GitHub Release 下載；`deploy:docs` 已停用,故無 Pages 饋流階段）。中繼資料全程 **asset-sourced**（取自實際建置物，非猜測）。

## 元件清單

| 元件 | 檔案 | 職責 |
| --- | --- | --- |
| 建置腳本 | `../codebase/scripts/build_unity_ipa.sh` | 三模式：預設全管線（Unity export + `xcodebuild` + 打包）、`UNITY_EXPORT_ONLY=1`（Windows 本機 Unity 匯出）、`XCODEBUILD_ONLY=1`（CI macOS，需 `XCODE_PROJECT_DIR`）。未簽署封存、打包 IPA（`Payload/` 在根目錄）、產出 dSYM.zip 與 manifest.json、驗證版面。 |
| Xcode 匯出腳本 | `../codebase/scripts/export_xcode_project.ps1` | 本機 Windows 以 Tuanjie 匯出 Xcode 專案；`-ChunksSource <dir>` 注入分塊資料至 StreamingAssets，打包為 `xcode-export-*` Release 供 CI 使用。 |
| 饋流產生器 | `../codebase/scripts/generate_apps_json.sh` | 從最新 Release 資產 + `app.config.json` 重建 AltStore/SideStore `apps.json`。 |
| 饋流設定 | `../codebase/app.config.json` | 饋流層級中繼資料（名稱、描述、網站、圖示、開發者）。 |
| Pages 入口網站 | `../codebase/site/index.html`, `style.css` | 靜態站台，client-side fetch `apps.json` 渲染最新版本與下載連結，並列出所有側載方式步驟。 |
| `build:ipa` | `../.github/workflows/cicd.yml` | **僅 `workflow_dispatch`**：下載 `xcode-export-*` Release 的 Xcode 專案 → `build_unity_ipa.sh`（`XCODEBUILD_ONLY=1`）未簽署封存 → 上傳 `unsigned-ipa` / `dsym` 成品 → 直接上傳資產至目標 `release_tag` Release（已併入 `release:ipa`）。權限 `contents: write`。 |
| ~~`deploy:docs`~~ | `../.github/workflows/cicd.yml` | **已停用**（`if: false`，儲存庫 private，Pages 需付費方案）。原設計:`needs: build` + `if: always()`；暫存站台、產生 `apps.json`、`upload-pages-artifact` + `deploy-pages`。 |
| 健康檢查 | `cicd.yml` 每日排程 | 原每日 cron 執行 `deploy:docs`；**`deploy:docs` 已停用,故排程目前不執行部署。** |
| Dependabot | `../.github/dependabot.yml` | 僅 `github-actions` 生態系（`swift` 條目已移除），每週一更新。 |

**設計原則：** 未簽署四旗標每次必帶(ADR-001);版本/bundleID/大小/日期 asset-sourced(ADR-003);單一 workflow、多 job、固定 `階段:產物` 命名(ADR-005);僅 `GITHUB_TOKEN`、零 Apple 機密(ADR-006);以 Tuanjie 2022.3.61t15 + C# + glTFast 實作(ADR-009 / ADR-011);分塊 GLB 串流取代單一 GLB 打包(ADR-008 已取代)。

## App 場景架構

App 為 Tuanjie 2022.3.61t15 + C# + glTFast 的攝影測量飛覽 + FPS 武器系統，分塊串流載入 CSDI 真實網格：

```mermaid
flowchart LR
  boot["ChunkStreamBootstrapper<br/>場景入口 + 防禦性 shader fallback<br/>自動掛載 FpsWeapon"] --> streamer["ChunkStreamer<br/>依攝影機半徑載入/卸載<br/>+ MeshCollider 為真實地面"]
  streamer --> manifest["ChunkManifest<br/>讀 manifest.json"]
  streamer --> gltf["com.unity.cloud.gltfast<br/>GltfImport + InstantiateMainSceneAsync"]
  gltf --> chunks["StreamingAssets/Chunks/*.glb<br/>100 塊(l19hybrid 5 圖幅)"]
  ctrl["TouchPlayerController<br/>隱藏搖桿 pan/tilt + 右拖 look<br/>+ pinch zoom + 雙擊右鍵跳躍<br/>桌面 WASD/滑鼠/SPACE<br/>左側射擊按鈕觸控排除"] --> streamer
  fps["FpsWeapon<br/>程序化槍+手視模 + 命中掃描<br/>+ 動態準星 + 彈藥 HUD<br/>+ 搖晃 sway + 後座力 kick<br/>+ 槍口閃光 + 彈道線 + 命中火花<br/>+ 程序化槍聲 + 命中音(第一人稱)"] --> boot
  dbg["DebugOverlay<br/>螢幕診斷"] --> streamer
```

| 元件 | 檔案 | 職責 |
| --- | --- | --- |
| 場景入口 | `../codebase/unity-project/Assets/Scripts/ChunkStreamBootstrapper.cs` | 場景啟動、防禦性 shader fallback、自動掛載 `FpsWeapon`（GroundFill 已停用,真實網格 MeshCollider 為地面）、v2.7.7 啟動 splash「港版 FPS」(粗體 + 描邊)3 秒後進入載入頁。 |
| 分塊串流核心 | `../codebase/unity-project/Assets/Scripts/ChunkStreamer.cs` | 依攝影機半徑載入/卸載鄰近分塊；`TimeBudgetPerFrameDeferAgent` 限制每幀載入預算；`AddCollidersRecursive` 為每分塊加 `MeshCollider`（真實地面）；HK 座標（EPSG:2326 Z-up）正規化至本地原點並以 −90° X 旋轉轉 Y-up。 |
| 資料模型 | `../codebase/unity-project/Assets/Scripts/ChunkManifest.cs` | `manifest.json` 資料模型（chunk id、bbox、centroid、檔名、位元組數、三角面數、鄰居）。 |
| 設定 | `../codebase/unity-project/Assets/Scripts/ChunkStreamConfig.cs` | ScriptableObject 串流設定（載入半徑、預算、`addChunkColliders`、`groundFillEnabled=false` 等）。 |
| 觸控玩家控制 | `../codebase/unity-project/Assets/Scripts/TouchPlayerController.cs` | 觸控：隱藏搖桿 pan/tilt + 右拖 look + pinch zoom + 雙擊右鍵跳躍；桌面 WASD/滑鼠/SPACE；左側射擊按鈕觸控排除。`CharacterController` 在攝影機上（攝影機 = 玩家）。 |
| FPS 武器系統 | `../codebase/unity-project/Assets/Scripts/FpsWeapon.cs` | 第一人稱 FPS：程序化槍+手視模（Viewmodel 圖層 8）、命中掃描（150m raycast）、命中碰撞效果（物件池:spark 亮白核心 + glow 橙光暈 + PointLight + 4 片碎屑拋飛）、動態準星（描邊高對比,射擊/移動張開）+ 命中標記動畫（描邊）、彈藥 HUD（高對比深色面板 + 文字陰影 + 行動 2.5× 縮放）+ 自動裝填、視模搖晃 sway + 後座力 kick（視模視覺,不污染瞄準射線）、槍口閃光（PointLight+Quad）、彈道線（LineRenderer）、程序化槍聲 + 命中音 + `customGunshotClip` 欄位。現代化射擊按鈕位於左側移動搖桿上方（行動 2.5× 縮放）。v2.7.2 曾加第三人稱,v2.7.3 已還原第一人稱。 |
| 螢幕診斷 | `../codebase/unity-project/Assets/Scripts/DebugOverlay.cs` | 螢幕日誌覆蓋層（v2.7.7:20% 不透明背景 + 標題「日誌面板」;v2.7.8:可捲動日誌區 + 自動追蹤底部）+ 「日誌面板」文字切換按鈕（高對比深色面板 + 邊框 + 陰影;v2.7.7 行動 2.5× 縮放）+ L 鍵羅盤方位 + M 鍵北朝上小地圖。 |
| 分塊資料 | `../codebase/unity-project/Assets/StreamingAssets/Chunks/` | `manifest.json` + `.glb` 分塊（建置產物，由 Stage A 產生，gitignored；Xcode 匯出時經 `export_xcode_project.ps1 -ChunksSource` 注入）。現況:l19hybrid 100 塊。 |

> **iOS shader stripping：** `BuildIOS.cs` 的 `EnsureGltfFastShadersIncluded()` 將 glTFast + `Standard` + `Unlit/Color` shaders 加入 GraphicsSettings Always Included Shaders（經 `GraphicsSettings.asset` 的 SerializedObject）。`link.xml` 保留 C# 組件但**不**保留 shader 資產，故需顯式納入,否則會出現藍屏錯誤或 `FpsWeapon` 材質失效(`Unlit/Color` 供視模/槍口閃光/彈道線/命中火花使用)。

## 關聯文件

- 決策理由:`./adr.md`
- 介面契約:`./api.md`　·　欄位綱要:`./schema.md`　·　實體關係:`./erd.md`
