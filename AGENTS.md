# AGENTS.md

OpenCode agent 在此儲存庫工作的指引。觸碰 CI/CD、建置腳本或文件前請先閱讀。

## 儲存庫狀態

App 已完整建置並運作——**零成本 iOS CI/CD pipeline（免費 Apple ID 側載）** 完整可用,且 Unity 攝影測量 FPS 飛覽 App 已在 iPhone 上驗證。無付費 Apple Developer Program、無憑證、無 provisioning profile、無 TestFlight。以下限制定義了「正確」的標準。目前版本:`v2.7.8`(見 `CHANGELOG.md`)。

## 硬性限制

- **任何地方不得有 Apple 機密。** 僅使用內建 `GITHUB_TOKEN`。不得引入 `fastlane match`、簽署憑證、provisioning profile 或 App Store Connect 金鑰。CI 必須在未設定任何額外 secret 的 fork 上運作。
- **每次 `xcodebuild` 調用皆為未簽署** ——測試、建置、*以及*封存。每次都傳遞全部四個旗標(容易在其中一個階段漏掉):
  `CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO CODE_SIGN_IDENTITY="" CODE_SIGN_ENTITLEMENTS=""`
- **僅使用 macOS runner**(`macos-latest`)。明確選取 Xcode(`maxim-lobanov/setup-xcode`);不要信任 runner 預設值。
- **免費 Apple ID 側載憑證每 7 天過期。** 這就是 pipeline 存在的原因:Releases + AltStore/SideStore 饋流讓使用者重新安裝/刷新,無需手動重新側載。不要植入任何長期簽署假設。
- **所有使用者面向內容皆以繁體中文撰寫。** README、Pages 入口網站 HTML、AltStore/SideStore 饋流中繼資料(`codebase/app.config.json` + 產生的 `apps.json`)、Actions UI 中顯示的工作流程與步驟 `name:` 欄位、腳本註解/日誌,以及所有 `docbase/*.md` 皆須以繁體中文撰寫。使用繁體字(繁體),不要用簡體。指令、YAML 鍵、檔案路徑、識別碼與產品名稱(AltStore、SideStore、Sideloadly、TestFlight、Xcode、`xcodebuild`、IPA、dSYM、Payload、CodeQL、SwiftLint、Dependabot、`GITHUB_TOKEN`、semver)保持原樣。`AGENTS.md` 本身亦以繁體中文撰寫。新增使用者面向字串 → 預設用繁體中文。
- **每次變更皆須更新 CHANGELOG。** 每次依提示進行的變更都必須新增 `CHANGELOG.md` 條目並升版 semver 版本(`vX.X.X`),遵循 Keep a Changelog:破壞性變更升主版本、向後相容新功能升次版本、修正升修訂版。更新 `[Unreleased]` → 已發行段,或新增版本段。
- **禁止 console art / ASCII 圖表。** 文件中不得使用 ASCII 框線繪製或等寬藝術。所有圖表(管線、ERD、流程、線框、時間線、時序)必須是 `mermaid` 圍欄區塊。不要在 mermaid 版本旁保留「ASCII」版本——mermaid 是唯一呈現方式。(純 `bash`/`json`/`text` 圍欄用於指令與資料是 OK 的——那些不是圖表。)
- **提交訊息以繁體中文撰寫。** 每個 git commit 的主旨行與內文皆須為繁體中文。保留 Conventional Commits 前綴(`feat:`、`fix:`、`docs:`、`chore:` 等)與程式碼/路徑/識別碼原樣;環繞的散文為 zh-Hant。範例:`fix: 修正 scheme 名稱解析的前導空白`。

## 目錄結構

```mermaid
flowchart TD
  root["儲存庫根目錄"] --> gh[".github/<br/>workflows/ + dependabot.yml"]
  root --> codebase["codebase/<br/>實作成品"]
  codebase --> scripts["scripts/<br/>build_unity_ipa.sh<br/>generate_apps_json.sh"]
  codebase --> site["site/<br/>入口網站 + apps.json"]
  codebase --> app["unity-project/<br/>Unity 專案"]
  codebase --> cfg["app.config.json"]
  root --> docbase["docbase/<br/>18 份文件(繁中)"]
  root --> rootdocs["AGENTS.md(繁中)<br/>README.md(繁中)<br/>CHANGELOG.md<br/>.gitignore / LICENSE"]
  gh -.參照.-> codebase
```

- `codebase/` — 所有實作成品:`converter/`、`scripts/`、`site/`、`unity-project/`、`app.config.json`。
- `.github/workflows/` + `.github/dependabot.yml` — 必須留在儲存庫根目錄(GitHub 硬性要求)。它們參照 `codebase/` 路徑。不要移入 `codebase/`。
- `docbase/` — 所有專案文件(繁體中文):`toctree, charter, srs, pdr, prd, user-stories, adr, architecture, api, uiux, schema, erd, setup, configurations, cicd, rtm, crm, quick-start`(`.md`)。`crm` = 交叉參考矩陣;`rtm` = 需求追溯矩陣。
- 根目錄:`AGENTS.md`(繁體中文,本檔)、`README.md`(繁體中文)、`CHANGELOG.md`(semver)、`.gitignore`、`LICENSE`、`DISTRICT-TO-TILENAME.md`(行政區→圖幅對照表,語言中性資料)。
- 建置輸出(`build/`,gitignored)在腳本從根目錄執行時寫於儲存庫根目錄——不在 `codebase/` 下。

## 工作流程(`.github/workflows/cicd.yml`,單一檔案)

單一工作流程,多個 job,一個穩定的階段順序。不要拆回按關注點分檔。

**v2.7.7 現況:** `test:sast`(Swift/SceneKit job)已**移除**——原始 Swift App 已不存在,待 Stage C 以 GameCI + Unity pipeline 重建(ADR-010)。`build:ipa` 僅 `workflow_dispatch` 觸發(下載預先匯出的 Xcode 專案 `xcode-export-*` Release,執行 `xcodebuild` 封存——CI 內不需 Unity 授權)。`deploy:docs` 已**停用**(`if: false`——儲存庫已改為私有,GitHub Pages 需付費方案);入口網站與 `apps.json` 饋流不再部署,IPA 直接由 GitHub Releases 下載。以下條列為重建的目標結構,非現況。

- `test:sast` — [已移除] 待 Stage C GameCI 重建。原始 Swift 模擬器測試 + CodeQL Swift 分析已刪除(無 Swift 建置目標)。
- `build:ipa` — [僅 workflow_dispatch] 調用 `codebase/scripts/build_unity_ipa.sh`(`XCODEBUILD_ONLY=1` 模式);上傳 `unsigned-ipa`(`.ipa` + `manifest.json`)與 `dsym`,再將資產上傳至目標 `release_tag` Release。
- `release:ipa` — [已併入 `build:ipa`] build job 直接上傳資產至 Release。
- `deploy:docs` — [已停用 `if: false`] 儲存庫已改為私有,GitHub Pages 需付費方案。原設計為 `needs: build` + `if: always()` 守護(build 為 `skipped` 時仍可部署);部署 `codebase/site/`、重新產生 `apps.json`、經 `actions/deploy-pages` 部署。Job-level `concurrency: pages`。
- 觸發:`push` 至 `main` 與 `v*` 標籤、`pull_request`、每日排程、`workflow_dispatch`。`.github/dependabot.yml` 涵蓋 `github-actions`,每週。

**命名慣例:** 工作流程 `name:` 不得含冒號;每個 job 的 `name:` 為 `stage:artifact`(如 `test:sast`、`build:ipa`、`release:ipa`、`deploy:docs`)。冒號僅供顯示——GitHub job **鍵**不能含 `:`,故保持鍵為純文字(`test`、`build`、`release`、`deploy`)。新階段必須同時保留後綴形式與 `test → build → release → deploy` 順序。

Job 層級權限最小化:`contents: write` 僅在 `build`(上傳至 Release),`contents: read` + `actions: read` + `pages: write` + `id-token: write` 僅在 `deploy`。工作流程層級預設為 `contents: read`。

## 建置與封裝(`codebase/scripts/build_unity_ipa.sh`)

- 三種模式(互斥):預設全管線(Unity 匯出 + `xcodebuild` + 封裝)、`UNITY_EXPORT_ONLY=1`(僅 Unity 匯出,Windows 本機)、`XCODEBUILD_ONLY=1`(僅 `xcodebuild` + 封裝,CI macOS;需 `XCODE_PROJECT_DIR`)。
- 以未簽署旗標執行 Release 封存:`xcodebuild archive -configuration Release -archivePath build/App.xcarchive ...`。
- 從 `App.xcarchive/Products/Applications/` 取出 `<App>.app`(用 `ditto` 保留符號連結/中繼資料)。
- **IPA 版面必須是 `Payload/<App>.app` 在 zip 根目錄。** `cd` 至包含 `Payload/` 的目錄,然後 `zip -r "<App>-<Ver>.ipa" Payload`——壓縮裸 `.app` 或從 `Payload/` *內部*壓縮會產生 AltStore/Sideloadly 拒絕的檔案。
- `<App>` 與 `<Ver>` 從建置後的 `Info.plist` 推導(`CFBundleShortVersionString` / `CFBundleIdentifier`);不要寫死。
- 從 `App.xcarchive/dSYMs/` 封裝 dSYM 為 `<App>-<Ver>.dSYM.zip`。
- Scheme 偵測:直接從 `xcshareddata/xcschemes/` 讀取 `.xcscheme` 檔名(Tuanjie 匯出 `Tuanjie-iPhone`,Unity 匯出 `Unity-iPhone`);回退至 `xcodebuild -list`;最終回退至 `.xcodeproj` 基底名稱。
- 產出 `manifest.json`(資產來源 `{appName, bundleIdentifier, version, ipaFileName, dsymFileName, ipaSizeBytes, minIOSVersion}`)並寫入 `GITHUB_OUTPUT` 鍵。
- 本機驗證:`unzip -l "<App>-<Ver>.ipa"` 必須在根目錄列出 `Payload/<App>.app/...`。
- iOS shader stripping 是藍屏錯誤的反覆根因。`BuildIOS.cs` 的 `EnsureGltfFastShadersIncluded()` 將 glTFast + `Standard` shader 加入 GraphicsSettings Always Included Shaders(經由 `GraphicsSettings.asset` 的 SerializedObject)。`link.xml` 保留 C# 組件但不保留 shader 資產。

## 應用程式(`codebase/unity-project/`)

- 原生 **Tuanjie 2022.3.61t15 + C# + glTFast** 攝影測量飛覽 + FPS 武器系統(見 `docbase/adr.md` ADR-009,取代 Swift/SceneKit ADR-007)。渲染真實 CSDI `.osgb` 攝影測量,由 Stage A(`codebase/converter/`)轉換為分塊 `.glb`,由 Stage B 執行時串流載入。
- **三階段管線:**
  - **Stage A**(`codebase/converter/`):Python,與 Unity 無關。`convert_osgb_to_chunks.py` 執行 `osgconv` → `trimesh`(置中 + 紋理降解析 + GLB 匯出)。`decimate_glb.py` 重新簡化既有分塊:預設平面色模式(`fast_simplification`)或 `--textured` 模式(`fast_simplification` + scipy KDTree UV 重投影 + 紋理降解析——保留紋理,不需 pymeshlab)。`validate_chunks.py` 為硬性大小閘道(≤ 10 MB/塊、≤ 200 MB 總和)。每個 CSDI 子圖幅(`Tile_+X_+Y`)= 一個 `.glb` 分塊。輸出 `manifest.json` 列出分塊 id/bbox/centroid/file/bytes/triangles/neighbors。
  - **Stage B**(`codebase/unity-project/Assets/Scripts/`):執行時分塊串流器,使用 `com.unity.cloud.gltfast`(`GltfImport` + `InstantiateMainSceneAsync` + `Dispose()`)、`TimeBudgetPerFrameDeferAgent` 進行影格預算載入、依攝影機半徑空間載入/卸載、HK 座標(EPSG:2326 Z-up)正規化至本地原點並套用 −90° X 旋轉轉為 Y-up。
  - **Stage C**:iOS Player Settings → Xcode 匯出(本機 Windows 經 `export_xcode_project.ps1`)→ CI macOS `xcodebuild` 未簽署封存 → `.ipa`。CI 內無 Unity 授權。
- 腳本:`ChunkManifest.cs`(manifest.json 資料模型)、`ChunkStreamConfig.cs`(ScriptableObject 設定)、`ChunkStreamer.cs`(核心串流器)、`ChunkStreamBootstrapper.cs`(場景入口 + 防禦性 shader 回退 + 自動掛載 `FpsWeapon` + v2.7.7 啟動 splash)、`TouchPlayerController.cs`(觸控:隱藏搖桿平移/傾斜 + 右拖視角 + 捏合縮放 + 雙擊右鍵跳躍;桌面 WASD/滑鼠;左側射擊按鈕觸控排除)、`FpsWeapon.cs`(FPS 武器系統:程序化槍+手視模、命中掃描射擊(150m)、命中碰撞效果(spark+glow+light+碎屑)、動態準星(描邊高對比)+ 命中標記動畫、彈藥 HUD(高對比 + 行動 2.5× 縮放)+ 自動裝填、視模搖晃 sway + 後座力 kick、槍口閃光、彈道線、程序化槍聲 + 命中音 + 自訂音效支援;第一人稱,由 Bootstrapper 自動掛載)、`DebugOverlay.cs`(螢幕診斷 + v2.7.7 齒輪按鈕行動 2.5× 縮放;v2.7.8 改為「日誌面板」文字切換按鈕 + 可捲動日誌區)。
- 分塊資料位於 `Assets/StreamingAssets/Chunks/`(manifest.json + `.glb` 檔案);為 Stage A 產生的建置成品,gitignored,不提交。經 `export_xcode_project.ps1 -ChunksSource` 於 Xcode 匯出時注入。
- **現況(v2.7.8):** Stage A 完成並驗證——真實 11-NW-15B(九龍城區)資料 1.8 GB OSGB → 22.5 MB 紋理 GLB(20 分塊,全部保留);五圖幅無縫 l19hybrid 資料集(6-SE-16D + 17C + 21A + 21B + 22A)725.2 MB / 100 GLB。Stage B 運作中——IPA 在 iPhone 上渲染分塊含紋理。Stage C 運作中——本機 Windows Tuanjie 匯出 + CI macOS `xcodebuild`(僅 workflow_dispatch)。FPS 武器系統運作中(v2.7.0–v2.7.8)——第一人稱視模(槍+手)+ 射擊(150m)+ 命中碰撞效果 + 動態準星(描邊)+ 彈藥 HUD(高對比 + 行動 2.5×)+ 搖晃/後座力 + 槍聲;射擊按鈕位於左側移動搖桿上方;啟動 splash「港版 FPS」(粗體 + 黑色描邊)3 秒;日誌面板可捲動 + 「日誌面板」文字切換按鈕(高對比)。`test:sast` 已移除待 GameCI 重建。
- **FPS 武器系統(v2.7.0–v2.7.7):** 第一人稱視角(攝影機 = 玩家眼睛)。`FpsWeapon.cs` 建立程序化槍+手視模(槍身/槍管/握把/彈匣/準星/雙手,Viewmodel 圖層 8,專用視模攝影機),命中掃描(150m raycast),彈道線(LineRenderer),槍口閃光(PointLight + Quad),命中碰撞效果(物件池:spark 亮白核心 + glow 橙光暈 + PointLight + 4 片碎屑拋飛),準星(OnGUI,命中變色),程序化槍聲(瞬態爆裂 + 低通噪音主體 + 55Hz 低頻撞擊,峰值正規化)+ `customGunshotClip` 欄位(免版權 `.wav`/`.ogg`)+ `gunshotVolume`。`CharacterController` 在攝影機上(非身體),`eyeHeight` ~1.7m。`AudioListener` 由 `SetupAudio` 確保存在(場景缺則補上)。v2.7.2 曾新增第三人稱視角,已於 v2.7.3 還原——所有第三人稱欄位/方法已移除,恢復第一人稱。**v2.7.6 現代化 UI/UX:** 動態準星(射擊/移動張開、靜止收縮)、命中標記動畫(pop 縮放 + 淡出)+ 命中提示音(雙音「叮」)、彈藥 HUD(右下角 `30 / 30` + 低彈量警示 + 自動裝填進度條;桌面 R 鍵手動裝填)、視模搖晃 sway(視角轉動時視模 lag)+ 後座力 kick(視模視覺後座——視模攝影機上傾 + 視模根後退/上抬/水平散布;**不**改動主攝影機旋轉,瞄準射線不受污染)、現代化射擊按鈕(徑向漸層圓 + 程序化槍圖示 + 按下縮放動畫 + 發光環),位於左側移動搖桿上方。**v2.7.7 修正:** 命中碰撞效果(spark+glow+light+碎屑,取代舊版隱形小 quad)、HUD 高對比(深色面板 0.82 不透明 + 文字陰影 + 準星/命中標記黑色描邊)、行動平台 HUD/射擊按鈕/齒輪按鈕 2.5× 縮放(`mobileHudScale`/`mobileGearScale`,Unity Editor 維持 1×)、射程 300m→150m(真實香港街區交戰距離)、啟動 splash「港版 FPS」(粗體 + 黑色描邊)3 秒後進入載入頁(`ChunkStreamBootstrapper.DrawSplash`)。**v2.7.8 修正:** 日誌面板可捲動(`GUI.BeginScrollView` + 逐行 `CalcHeight`,取代舊版單一 `GUI.Label` 溢出)+ 自動追蹤底部(使用者向上捲動時暫停);切換按鈕由齒輪圖示(⚙)改為「日誌面板」文字按鈕(深色不透明背景 0.82 + 邊框 + 陰影,與彈藥 HUD 面板一致的高對比)。
- **地面品質參考(良好範例):** l18 集 `11-NW-15B_chunks_unity_800mb`(204.64 MB,20 分塊,1,686,450 三角面,全解析度紋理,`--no-floating-removal`)為九龍城(11-NW-15B)「平滑地面、無洞」的標準參考。其地面在整個 5×4 網格中無縫——無網格內破洞、無雙重平面。未來此區的高解析度轉換必須符合其地面品質。以 `--lod l18 --max-texture-px 99999 --max-chunk-mb 99999 --max-total-mb 99999 --decimate-threshold 999999999 --no-floating-removal` 從 OSGB 解壓重新匯出。
- **⚠ 浮空地面移除 vs 高 LOD(地面破洞根因):** `convert_osgb_to_chunks.py` 的浮空地面移除(預設啟用)移除本地 KDTree 最小 Z 上方 3–20 m 的水平面。在 l16/l17 密度下,這能乾淨地去層「4 島」偽影。在 l18+/l19+ 密度下,它**過度移除合法表面(平台、低屋頂、高架廣場)→ 地面破洞**。腳本本身警告(v2.2.2 備註):「可能過度移除合法表面…造成地面大洞」。**規則:l18 及更深(l18/l19/l20…),一律傳 `--no-floating-removal`。** 在高密度下保留浮空層視覺上無害(層與層靠得很近,讀起來是一個平滑表面),而替代方案(破洞)更糟。不要在未重新驗證地面連續性的情況下為高 LOD 轉換重新啟用浮空移除。
- **地面系統(v2.6.3):真實網格碰撞器為優先地面——優先使用。** `ChunkStreamConfig.addChunkColliders=true` + `groundFillEnabled=false` 為正確預設值。真實攝影測量網格(每分塊 `MeshCollider`,經 `ChunkStreamer.AddCollidersRecursive`)即為地面——道路、地形、建築物底部。玩家站在實際幾何上,`CharacterController` 也阻擋水平移動穿入建築物。`TouchPlayerController` 的地面跟隨射線(玩家上方 2 m,向下 250 m)直接命中真實網格。**GroundFill(`ChunkStreamBootstrapper.CreateChunkFill`)已停用且為舊版**——它是有缺陷的近似,造成三個已確認的 bug:(1) 8×8 網格頂點內縮 → 相鄰分塊間約 18 m 空洞 → 分塊邊界與出生點穿落;(2) 建築物頂點污染(每格 min-Y 取屋頂高度;GROUND_BAND=40 m 過濾對 ≤40 m 建築物不足)→ 錯誤高度的「偽地面」;(3) 可見的橄欖綠平面(「偽地面材質」)。不要在未重新驗證全部三個症狀的情況下重新啟用 GroundFill(`groundFillEnabled`)。若出現地面破洞,修正 Stage A(l18+ 用 `--no-floating-removal`)而非以 GroundFill 補洞。舊版 GroundFill 程式碼保留(停用時為死碼)以供可逆性。

## 測試

- **無活躍測試 job。** 原始 Swift 模擬器測試 + CodeQL Swift 分析已移除(`test:sast` job 已刪——無 Swift 建置目標)。Unity 測試待 Stage C GameCI 重建(ADR-010)。
- 重建時:僅模擬器 destination(無簽署),如 `-destination 'platform=iOS Simulator,name=iPhone 15,OS=latest'`。UI 測試需已開機的模擬器。
- 覆蓋率:`-enableCodeCoverage YES`;從 `.xcresult` 經 `xcrun xccov view --report --json <path.xcresult>` 匯出報告。

## Pages + AltStore/SideStore 饋流

- **`deploy:docs` 已停用**(`if: false`)——儲存庫已改為私有,GitHub Pages 需付費方案。以下為原設計(供未來重新啟用參考):以現代流程部署:`permissions: { pages: write, id-token: write }`、`environment: github-pages`、`actions/upload-pages-artifact` → `actions/deploy-pages`。儲存庫 Pages 設定必須為 **Source: GitHub Actions**(非分支)。
- 於網站根目錄提供 `apps.json` → 來源 URL `https://mcc-mak.github.io/ios-app/apps.json`。
- 每次部署時經 `codebase/scripts/generate_apps_json.sh` 重新產生 `apps.json`(由 `deploy:docs` job 調用)。每個 app 條目至少包含:`name`、`bundleIdentifier`、`version`、`versionDate`(ISO 8601)、`downloadURL`、`size`(bytes)。`version` / `versionDate` / `size` / `downloadURL` 必須來自**實際 Release 資產**(+ `manifest.json`),不得猜測。`downloadURL` = `https://github.com/<owner>/<repo>/releases/download/<tag>/<App>-<Ver>.ipa`。饋流層級中繼資料來自 `codebase/app.config.json`。若無 `v*` Release 存在,饋流合理地為 `apps: []`。
- **Releases(非 artifacts)驅動饋流。** CI artifact 不會出現在 `apps.json` 中;若無 `v*` Release 存在,饋流合理地為 `apps: []`。不要以猜測版本來「修正」——發行標籤。
- 入口網站(`codebase/site/index.html`)為**所有**部署方式及其逐步程序的單一使用者面向首頁(IPA 下載、AltStore/SideStore 來源、Sideloadly、Xcode、Actions artifacts)加上 7 天過期 FAQ。當方式變更時,更新網站;`README.md` 為長文鏡像。
- 網站不得在停用按鈕上死路:當 `apps.json` 為空或不可達時,下載按鈕回退至 `https://github.com/<owner>/<repo>/releases/latest` 並說明 Releases(非 artifacts)填入饋流。

## 慣例

- Semver Release 標籤:`v1.2.3`;Releases 由 `build:ipa` job(workflow_dispatch 附 `release_tag` 輸入)或手動建立。
- 從工作流程重用 `codebase/scripts/build_unity_ipa.sh`,而非行內重新執行 `xcodebuild`。CI 以 `XCODEBUILD_ONLY=1` 模式調用,針對預先匯出的 Xcode 專案。
- `build:ipa` 不會在 push 時自動時自動執行——僅 `if: github.event_name == 'workflow_dispatch'`。它需要預先上傳的 `xcode-export-*` Release(含 Xcode 專案 tarball)。
- 提交訊息以繁體中文撰寫;保留 Conventional Commits 前綴(`feat:`、`fix:`、`docs:`、`chore:`)與程式碼/路徑/識別碼原樣。

## 參考

- `README.md` — 側載教學 + 如何新增 `apps.json` 段落(繁體中文)。
- `CHANGELOG.md` — semver 變更記錄;每次變更升版。
- `docbase/` — 完整專案文件(繁體中文)。從 `docbase/toctree.md` 開始。
