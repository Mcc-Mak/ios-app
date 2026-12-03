# 產品需求文件（PRD）

本專案的「產品」是**側載發行系統**本身——讓免費 Apple ID 使用者能持續取得並刷新 App，而非 App 原始碼。硬性限制見 `../AGENTS.md`。

```mermaid
flowchart LR
  user["免費 Apple ID 使用者"] -->|"F1 下載 IPA"| portal["Pages 入口"]
  user -->|"F2 加入來源"| altstore["AltStore/SideStore"]
  altstore -->|"F3 7 天刷新"| feed["apps.json"]
  maint["維護者"] -->|"F4 workflow_dispatch + release_tag"| release["cicd.yml<br/>build:ipa（含發行）"]
  release -->|"發行成功後"| pages["deploy:docs"]
  pages --> feed
  portal --> feed
```

## 角色（Personas）

| 角色 | 描述 | 主要目標 |
| --- | --- | --- |
| 免費 Apple ID 使用者 | 無付費開發者帳號，欲側載安裝 App。 | 一鍵下載/安裝、7 天後自動刷新。 |
| 維護者 | Mcc-Mak 及貢獻者。 | 以 tag 觸發發行、監控 pipeline 健康。 |

## 使用者面向功能與驗收標準

### F1：下載最新 IPA
- **說明**：使用者可從 Pages 入口或 GitHub Release 取得最新 `.ipa`；入口網站亦列出所有側載方式的完整步驟。
- **驗收條件**：`../codebase/site/index.html` 顯示最新版本與下載按鈕；下載連結指向 `https://github.com/Mcc-Mak/ios-app/releases/download/<tag>/<App>-<Ver>.ipa`；饋流為空時按鈕仍連到 `releases/latest` 並說明原因。

### F2：加入 AltStore/SideStore 來源
- **說明**：使用者將 `apps.json` URL 加入 AltStore/SideStore 即可安裝並接收更新。
- **驗收條件**：`https://mcc-mak.github.io/ios-app/apps.json` 回傳符合 schema 的有效饋流；欄位 `version`/`versionDate`/`size`/`downloadURL` 來自實際 Release asset。

### F3：7 天自動更新
- **說明**：免費憑證每 7 天到期；AltStore/SideStore 透過饋流重新整理/重新安裝。
- **驗收條件**：每次發行後 `apps.json` 的 `versionDate` 更新；使用者於 AltStore/SideStore 點刷新即可取得最新版。

### F4：發行版本自動產生
- **說明**：維護者以 `workflow_dispatch` 指定 `release_tag` 觸發，pipeline 自動建置並發行。
- **驗收條件**：`../.github/workflows/cicd.yml` 的 `build:ipa`（已併入 `release:ipa`）建立/更新 Release，附掛 `.ipa` + `.dSYM.zip` + `manifest.json`。（註：`deploy:docs` 目前 `if: false` 停用，repo 為私有，GitHub Pages 需付費方案；饋流不自動重建，IPA 直接由 GitHub Releases 下載。）

## v2.7.7 發行標準（Release Criteria）

- [ ] FR-2 ~ FR-6 實作並通過（FR-1 測試待 Stage C GameCI 重建，見 `./srs.md`）。
- [ ] 全新 fork、零 Apple secret 設定下，`build:ipa`（`workflow_dispatch`）可運作（`deploy:docs` 目前 `if: false` 停用，repo 為私有，GitHub Pages 需付費方案）。
- [ ] `unzip -l` 驗證 IPA 佈局為 `Payload/<App>.app` 根目錄。
- [ ] Pages 站台上線，`apps.json` 有效且資產來源欄位正確（`deploy:docs` 停用期間，饋流不自動重建，IPA 直接由 GitHub Releases 下載）。
- [ ] `../CHANGELOG.md` 記錄 `v2.7.7`。
- [ ] v2.7.7 修正於 iPhone 驗證:HUD 文字高對比(深色面板 + 陰影 + 描邊)、命中碰撞效果(spark+glow+light+碎屑)、行動平台 HUD/射擊按鈕/齒輪按鈕 2.5× 縮放、射程 150m、啟動 splash「港版 FPS」(粗體 + 描邊)3 秒。
