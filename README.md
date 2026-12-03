[![Quality gate](https://sonarcloud.io/api/project_badges/quality_gate?project=Mcc-Mak_ios-app)](https://sonarcloud.io/summary/new_code?id=Mcc-Mak_ios-app)

# ios-app

**港版 FPS** —— 以 Tuanjie(Unity)引擎 + glTFast 在 iPhone 上呈現
香港地政總署 CSDI 開放資料的真實攝影測量 3D 網格(非程序化、非猜測),攝影機以貼地巡航
方式瀏覽九龍城區,並含第一人稱射擊(FPS)武器系統。地形資料來源可插拔。

以**免費 Apple ID 側載**方式散布 —— 無需付費 Apple 開發者計畫、無需憑證、無需描述檔、無需 TestFlight。
版本由零成本 GitHub Actions 管線建置,並以 GitHub Release 發布。

> 狀態:管線與 App 皆已建置完成。Unity 專案位於 `codebase/unity-project/`,以 Tuanjie
> `2022.3.61t15` 引擎於本地 Windows 匯出 Xcode 專案,再由 CI 上的 macOS `xcodebuild`
> 進行未簽署封存。目前版本 `v2.7.8`。詳見 [儲存庫結構](#儲存庫結構)。

> **資料來源標註:** 本應用使用香港特別行政區地政總署(Lands Department)
> 「3D 視覺化地圖(圖幅式模型)」開放資料,五圖幅無縫資料集(6-SE-16D + 17C + 21A + 21B + 22A,
> LOD l19hybrid)。資料以開放授權提供,使用時須標註
> 「© 香港特別行政區地政總署 / Government of the Hong Kong SAR」。

---

`香港 3D 模型`
> **網站：** https://mcc-mak.github.io/3d-model/

---

> ### l18 vs l19hybrid 分塊大小對照
>
> 五圖幅(6-SE-16D + 17C + 21A + 21B + 22A)自 v2.6.7 起 LOD 由 l18 升級為
> l19hybrid(l19 為主,l18 回填缺塊)。下表為兩種 LOD 之分塊大小與三角面數對照:
>
> | 圖幅 | l18 MB | l18 三角面 | l19hybrid MB | l19hybrid 三角面 | size 倍率 | tris 倍率 |
> | --- | ---: | ---: | ---: | ---: | ---: | ---: |
> | 6-SE-16D | 69.8 | 727,290 | 140.1 | 1,264,170 | 2.01x | 1.74x |
> | 6-SE-17C | 149.3 | 1,676,835 | 234.7 | 2,513,311 | 1.57x | 1.50x |
> | 6-SE-21A | 112.2 | 1,279,072 | 178.3 | 1,907,054 | 1.59x | 1.49x |
> | 6-SE-21B | 85.0 | 856,047 | 142.1 | 1,358,055 | 1.67x | 1.59x |
> | 6-SE-22A | 62.2 | 716,549 | 65.3 | 787,828 | 1.05x | 1.10x |
> | **總計** | **478.5** | **5,255,793** | **760.5** | **7,830,418** | **1.59x** | **1.49x** |
>
> 採「l18 為底 + l19 增強解析」策略:`--lod l19 --lod-base l18`,若子圖幅 l19 覆蓋率
> < 80% 則改用 l18(確保完整覆蓋)。100 分塊中 76 塊為 l19、24 塊為 l18。
> 22A 因 l19 源資料覆蓋率普遍不足(15/20 子圖幅回退 l18),大小接近純 l18;
> 16D 全數 l19,細節提升最顯著。總計 760.5 MB 低於 800 MB 預算。

---

## 架構概觀

```mermaid
flowchart LR
  osgb["CSDI OSGB 攝影測量<br/>1.8 GB"] --> A["Stage A:轉換器<br/>codebase/converter/<br/>Python + osgconv + trimesh"]
  A --> glb["分塊 GLB<br/>100 個,~725 MB<br/>保留紋理 + UV"]
  glb --> B["Stage B:Unity 執行期<br/>codebase/unity-project/Assets/Scripts/<br/>glTFast 串流載入 + FPS 武器系統"]
  B --> scene["Unity 場景<br/>ChunkStreamBootstrapper<br/>TouchPlayerController + FpsWeapon"]
  scene --> C["Stage C:iOS 建置<br/>Tuanjie 匯出 Xcode →<br/>CI macOS xcodebuild 未簽署封存"]
  C --> ipa["未簽署 IPA<br/>港版FPS-X.X.X.ipa"]
  ipa --> user["iPhone<br/>AltStore / SideStore / Sideloadly"]
```

**三階段管線:**

- **Stage A**(`codebase/converter/`,Python,引擎無關):將 CSDI `.osgb` 攝影測量轉換為分塊
  `.glb`。`convert_osgb_to_chunks.py` 執行 `osgconv` → `trimesh`(置中 + 紋理降解析度 + GLB 匯出);
  `decimate_glb.py` 將大分塊重新簡化至 IPA 可用大小(支援 `--textured` 保留紋理模式);
  `validate_chunks.py` 為硬性大小閘道(≤ 10 MB/分塊,≤ 200 MB 總計)。每個 CSDI 子分塊
  (`Tile_+X_+Y`)= 一個 `.glb` 分塊。輸出 `manifest.json` 列出分塊 id/bbox/中心點/檔案/位元組/三角面/鄰居。
- **Stage B**(`codebase/unity-project/Assets/Scripts/`):執行期分塊串流器,使用
  `com.unity.cloud.gltfast`(`GltfImport` + `InstantiateMainSceneAsync` + `Dispose()`)、
  `TimeBudgetPerFrameDeferAgent` 進行影格預算載入,依攝影機半徑空間載入/卸載。
  HK 座標(EPSG:2326 Z-up)正規化至本地原點,並以 −90° X 旋轉至 Y-up。
  含 **FPS 武器系統**(`FpsWeapon.cs`,v2.7.0+;v2.7.6 現代化 UI/UX;v2.7.7 高對比 + 命中碰撞效果;v2.7.8 日誌面板捲動 + 文字切換按鈕):程序化槍+手視模、
  命中掃描射擊(150m)、命中碰撞效果(spark + glow + 閃光燈 + 碎屑)、動態準星(描邊高對比)、
  命中標記動畫 + 命中音、彈藥 HUD(高對比 + 行動 2.5× 縮放)+ 自動裝填、
  視模搖晃(sway)+ 後座力 kick、槍口閃光、彈道線、程序化槍聲。第一人稱視角(攝影機 = 玩家眼睛)。
  啟動時顯示「港版 FPS」(粗體 + 描邊)splash 3 秒後進入載入頁。
- **Stage C**:iOS Player Settings → Tuanjie 匯出 Xcode 專案 → 未簽署封存 → `.ipa`。
  CI 重建僅需 `GITHUB_TOKEN`(無 Unity 授權、無 Apple 機密)。

### 觸控操作(v2.7.8)

| 操作 | 手勢 | 說明 |
| --- | --- | --- |
| 視角 pan/tilt | 左側搖桿拖曳 | 搖桿視覺**隱藏**(`showJoystickUI=false`),輸入仍正常運作 |
| 視角 pan/tilt | 右側單指拖曳 | 與左側搖桿可同時使用 |
| 縮放 | 雙指捏合 | 優先於視角 |
| 跳躍 | 右側雙擊(間隔 ≤ 0.3 秒) | 僅地面狀態 + 冷卻結束可跳(單跳,無二段跳) |
| 射擊 | 左側射擊按鈕長按 | 現代化按鈕(徑向漸層 + 槍圖示 + 按下縮放動畫),位於左側移動搖桿上方;長按連發;彈藥耗盡自動裝填;行動平台按鈕 2.5× 放大 |

桌面(Editor/Standalone):WASD 移動 + 滑鼠右鍵拖曳視角 + 滾輪縮放(Shift 衝刺)+ SPACE 跳躍 + 左鍵射擊 + R 鍵裝填。

---

## 管線運作方式

單一工作流程 [`cicd.yml`](.github/workflows/cicd.yml);job 顯示名稱固定為「階段:產物」,
工作流程名稱不含冒號。**v2.7.8 現況:** `test:sast` 已移除(待 GameCI 重建)、
`release:ipa` 已併入 `build:ipa`、`deploy:docs` 已停用(`if: false`,儲存庫私有)——
僅 `build:ipa` 活躍,直接上傳 `.ipa` 至目標 Release。

```mermaid
flowchart TD
  ev["push / PR / 標籤 v* / 每日排程 / 手動"] -.觸發.-> build["build:ipa<br/>未簽署 IPA + dSYM + manifest<br/>(僅 workflow_dispatch 實際建置)"]
  build --> art[("Actions 成品<br/>unsigned-ipa / dsym")]
  build -->|"上傳至 release_tag Release"| ghrel[("Release 資產<br/>.ipa / .dSYM.zip / manifest.json")]
  ghrel --> user["iPhone<br/>AltStore / SideStore / Sideloadly / Xcode"]
  deploy["deploy:docs<br/>(已停用 if:false)"] -.待 Pages 付費方案重新啟用.-> site[("GitHub Pages<br/>入口網站 + apps.json")]
```

| 階段 | Job | 觸發條件 | 產出 |
| --- | --- | --- | --- |
| 1. 測試 + SAST | `test:sast` | (已移除,待 GameCI 重建) | — |
| 2. 建置(未簽署 IPA) | [`build:ipa`](.github/workflows/cicd.yml) | 僅 `workflow_dispatch` 手動觸發 | `<App>-<Ver>.ipa`、`manifest.json`、`.dSYM.zip` |
| 3. 上傳成品 | `build:ipa` | 同上 | Actions 成品:`unsigned-ipa`、`dsym` |
| 4. 發行版本 | `build:ipa`(含 release 上傳) | `workflow_dispatch` 指定 `release_tag` | GitHub Release(附 `.ipa` + `.dSYM.zip` + `manifest.json`) |
| 5. Pages 入口與饋流 | [`deploy:docs`](.github/workflows/cicd.yml) | (已停用 `if: false`)——儲存庫私有,Pages 需付費方案 | — |
| 6. 監控 | 每日排程 + [`dependabot.yml`](.github/dependabot.yml) | 排程 / 每週 | 相依性 PR |

> **`build:ipa` 不會自動執行** —— 僅在 Actions 頁面以 *Run workflow* 手動觸發
> (`if: github.event_name == 'workflow_dispatch'`)。這是因為 Unity 專案的 Xcode 匯出在本地
> Windows 完成,CI 僅負責後續的 `xcodebuild` 未簽署封存。需先將 Xcode 匯出成品上傳至
> `xcode-export-vX.X.X` Release,再以 `workflow_dispatch` 指定 `xcode_export_tag` 與 `release_tag`。

所有 job 僅使用內建 `GITHUB_TOKEN` —— **零 Apple 機密、零 Unity 授權**需設定。每次 `xcodebuild`
皆以 `CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO CODE_SIGN_IDENTITY="" CODE_SIGN_ENTITLEMENTS=""` 執行。
權限下放到各 job:`contents: write` 僅 `build:ipa`(上傳至 Release)、
`pages: write` + `id-token: write` + `actions: read` 僅 `deploy:docs`(目前已停用)。

### 建置與打包邏輯

[`codebase/scripts/build_unity_ipa.sh`](codebase/scripts/build_unity_ipa.sh) 會
自動探索 `.xcodeproj`/`.xcworkspace` 與 scheme(找到多個則立即失敗),以 Release 模式
未簽署封存,並打包成正確的 IPA(`Payload/<App>.app` 位於 zip 根目錄)。App 名稱與版本
讀取自已建置的 `Info.plist`(`CFBundleName` / `CFBundleShortVersionString`)—— 絕不寫死。
同時產出 `manifest.json`(饋流用的資產來源中繼資料)與 `.dSYM.zip`。

[`codebase/scripts/generate_apps_json.sh`](codebase/scripts/generate_apps_json.sh) 從
最新 GitHub Release 重建 AltStore/SideStore `apps.json`。`version`、`versionDate`、
`size`、`downloadURL` 來自實際發行資產 + `manifest.json`;饋流中繼資料(來源名稱、描述、
網站)來自 [`codebase/app.config.json`](codebase/app.config.json)。

### iOS 著色器 stripping 防護(v2.2.16–v2.2.17)

iOS IL2CPP engine code stripping 會移除經 `Shader.Find()` 動態查詢的著色器,導致藍畫面。
`codebase/unity-project/Assets/Editor/BuildIOS.cs` 的 `EnsureGltfFastShadersIncluded()` 於建置前
將 glTFast 著色器(`glTF/PbrMetallicRoughness` 等)與 `Standard` 著色器加入 GraphicsSettings
的 Always Included Shaders 清單(以 SerializedObject 直接操作 `m_AlwaysIncludedShaders`
屬性)。`ChunkStreamBootstrapper.cs` 另含防禦性著色器回退(`Standard` → `UI/Default` →
`Hidden/InternalErrorShader`)。

---

## 如何觸發建置

- **push 至 `main` 或開 PR:** 工作流程觸發但 `build:ipa` 不自動執行,`deploy:docs` 已停用——
  push 主要用於原始碼版本控制。
- **發行版本:** 以 `workflow_dispatch` 手動觸發 `build:ipa`,指定 `release_tag=vX.X.X`。
  `build:ipa` 建置後直接上傳 `.ipa` + `.dSYM.zip` + `manifest.json` 至該 Release。
- **建置 IPA(完整流程):**
  1. 本地 Windows 以 Tuanjie 匯出 Xcode 專案(執行 `codebase/scripts/export_xcode_project.ps1`,
     指定 `-ChunksSource` 為分塊目錄)。
  2. 將匯出的 Xcode 專案 tarball 上傳至 `xcode-export-vX.X.X` Release。
  3. Actions → iOS 管線 → *Run workflow*,指定 `xcode_export_tag=xcode-export-vX.X.X`、
     `release_tag=vX.X.X`(僅在欲發行時)。
- **入口網站:** `deploy:docs` 已停用(儲存庫私有,Pages 需付費方案)。IPA 直接由 GitHub Releases 下載。
- **每日健康檢查:** 排程執行,及早發現 runner / Xcode 漂移。
- **手動:** Actions → iOS 管線 → *Run workflow*。

### 一次性儲存庫設定

1. **工作流程權限:** Settings → Actions → General → *Workflow permissions* →
   **Read and write**(讓 `build:ipa` 能上傳資產至 Release、未來重新啟用 `deploy:docs` 時能部署 Pages)。
   權杖仍為儲存庫範圍且免費。
2. **第一個發行版本:** 以 `workflow_dispatch` 觸發 `build:ipa` 並指定 `release_tag=vX.X.X`;
   在那之前 `apps.json` 的 `apps` 會是空陣列(入口網站會顯示說明並連到 `releases/latest`)。
3. **Pages(目前停用):** 儲存庫已改為私有,GitHub Pages 需付費方案,`deploy:docs` 以 `if: false` 停用。
   未來若改回公開或啟用付費 Pages,設定 Source: GitHub Actions(非分支)即可重新啟用。

---

## 在 iPhone 上安裝

擇一方式。所有方式皆使用**免費 Apple ID** 並安裝你掌控的未簽署 IPA。IPA 直接由
GitHub Releases 下載(`deploy:docs` 已停用,入口網站目前未部署)。

### 哪裡下載 IPA

| 位置 | 連結 | 特性 |
| --- | --- | --- |
| **GitHub Releases(建議)** | <https://github.com/Mcc-Mak/ios-app/releases/latest> | 永久連結、免登入;`apps.json` 饋流指向這裡 |
| Actions 成品 | Actions → `build:ipa` → `unsigned-ipa` | 暫時性、需登入 GitHub、保留 30 天 |

> 若 Releases 列表為空,代表儲存庫**還沒有任何 `v*` Release**。CI 的 Actions 成品不會
> 出現在 Releases;需以 `workflow_dispatch` 觸發 `build:ipa` 並指定 `release_tag` 來建立
> 發行版本後,`.ipa` 才會出現供下載。

參見[7 天更新週期](#7-天免費-apple-id-憑證更新週期)。

### 透過 Sideloadly 側載

1. 從[發行版本頁面](https://github.com/Mcc-Mak/ios-app/releases)下載最新 `.ipa`。
2. 在 Mac/PC 安裝 [Sideloadly](https://sideloadly.io/)。
3. 以 USB 連接 iPhone,開啟 Sideloadly,輸入你的**免費 Apple ID**。
4. 拖入 `.ipa` 並點擊 **Start**。在裝置上核准開發者描述檔:設定 → 一般 →
   VPN 與裝置管理 → 信任你的 Apple ID。
5. App 已安裝。7 天內需重新側載以維持可用。

### 加入 AltStore/SideStore

1. 安裝 [AltStore](https://altstore.io/)(需 Mac/PC 配套應用)或
   [SideStore](https://sidestore.io/)(無線,設定後不需配套 PC)。
2. 加入來源饋流:**設定 → 來源 → 點擊「+」→ 貼上:**

   ```
   https://mcc-mak.github.io/ios-app/apps.json
   ```

   > 註:`apps.json` 饋流由 `deploy:docs` 產生,該 job 目前已停用(儲存庫私有,Pages 需付費)。
   > 饋流重新啟用前,請直接從 GitHub Releases 下載 `.ipa` 並以 Sideloadly 側載。

3. App 會出現在來源下。點擊 **Install**,再點 **Refresh**(於裝置上使用免費 Apple ID)。
4. AltStore/SideStore 在背景執行時會自動更新 7 天憑證(AltStore 需與配套應用同一 Wi-Fi;
   SideStore 透過裝置端 ani-sidegrade)。

### 7 天免費 Apple ID 憑證更新週期

免費 Apple ID 簽署憑證有效期為 **7 天**。到期後 App 會無法開啟,直到重新簽署。無付費
帳號則無法繞過此限制。

- **AltStore/SideStore:** 在 7 天到期前更新 App(手動或背景自動)—— 即以新憑證重新簽署。
- **Sideloadly:** 7 天內重新執行側載步驟。
- 管線的 Release 存在,是為了讓你隨時能取得最新 `.ipa` 重新側載/更新 ——
  無需手動處理檔案,CI 中也無任何長期簽署假設。

每台裝置最多 **3 個 App**,每個免費 Apple ID 每 7 天最多 **10 個 App ID**。

---

## 儲存庫結構

```
.github/
  workflows/        cicd.yml(單一工作流程:test:sast[已移除] → build:ipa → deploy:docs[已停用])
  dependabot.yml    github-actions 相依性更新
codebase/           所有實作成品
  converter/        Stage A:OSGB → 分塊 GLB 轉換器(Python)
    convert_osgb_to_chunks.py   osgconv → trimesh → GLB
    decimate_glb.py             重新簡化分塊(預設平面色 / --textured 保留紋理模式)
    validate_chunks.py          硬性大小閘道
  scripts/
    build_unity_ipa.sh           確定性未簽署建置 + IPA 打包(三模式)
    generate_apps_json.sh        從最新發行版本產生 AltStore/SideStore 饋流
    export_xcode_project.ps1     本地 Windows Tuanjie 匯出 Xcode 專案
  site/             靜態 Pages 入口網站(index.html、style.css、apps.json;目前未部署)
  unity-project/    Stage B/C:Unity 專案(Tuanjie 2022.3.61t15)
    Assets/
      Scripts/      ChunkManifest / ChunkStreamer / ChunkStreamBootstrapper /
                   TouchPlayerController / FpsWeapon / DebugOverlay
      Editor/      BuildIOS.cs(著色器 stripping 防護)、SetupScene.cs
      StreamingAssets/Chunks/   分塊資料(manifest.json + *.glb,建置產物,gitignored)
      link.xml     IL2CPP managed 組件保留
  app.config.json   饋流層級中繼資料(名稱、bundle ID、描述…)
docbase/            專案文件(繁體中文)
AGENTS.md           OpenCode 代理人指引(繁體中文)
CHANGELOG.md        語意化版本變更記錄
README.md
```

`.github/workflows/` 與 `.github/dependabot.yml` 必須留在儲存庫根目錄(GitHub 的硬性
要求),但會參照 `codebase/` 下的腳本與網站。Unity 專案位於 `codebase/unity-project/`,
分塊資料位於 `Assets/StreamingAssets/Chunks/`(建置產物,由 Stage A 產生,gitignored)。

---

## 授權

[MIT](LICENSE) © 2026 Mcc-Mak
