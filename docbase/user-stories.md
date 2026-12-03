# 使用者故事

格式：作為<角色>，我想要<功能>，以便<價值>。每則故事附驗收條件。硬性限制見 `../AGENTS.md`。

```mermaid
flowchart LR
  subgraph 使用者["免費 Apple ID 使用者"]
    US1["US-1 Sideloadly 側載"]
    US2["US-2 加入 AltStore 來源"]
    US3["US-3 7 天刷新"]
  end
  subgraph 維護者["維護者"]
    US4["US-4 tag 觸發發行"]
    US5["US-5 監控健康"]
  end
  subgraph 貢獻者["貢獻者"]
    US6["US-6 PR 跑 CI"]
  end
  subgraph 玩家["玩家"]
    US7["US-7 FPS 射擊飛覽"]
  end
  US4 --> release["cicd.yml / build:ipa（含發行）"]
  US7 --> app["港版 FPS App"]
  US6 --> ci["cicd.yml / build:ipa"]
  US5 --> health["cicd.yml / 每日排程"]
  US1 --> ipa["Release .ipa"]
  US2 --> feed["apps.json"]
  US3 --> feed
```

## 角色：免費 Apple ID 使用者

### US-1：以 Sideloadly 側載安裝
作為免費 Apple ID 使用者，我想要從 GitHub Release 下載 `.ipa` 並以 Sideloadly 側載，以便在無付費帳號下安裝 App。
- **驗收條件**：Release 含 `.ipa`；`unzip -l` 顯示 `Payload/<App>.app` 於 zip 根目錄；Sideloadly 可成功安裝。

### US-2：加入 AltStore/SideStore 來源
作為免費 Apple ID 使用者，我想要將 `apps.json` 加入 AltStore/SideStore，以便自動接收後續更新。
- **驗收條件**：`https://mcc-mak.github.io/ios-app/apps.json` 有效且符合 schema；加入來源後可看見 App 並安裝。

### US-3：7 天憑證自動刷新
作為免費 Apple ID 使用者，我想要在 7 天憑證到期前透過 AltStore/SideStore 刷新，以便 App 持續可用。
- **驗收條件**：饋流 `versionDate` 隨每次發行更新；AltStore/SideStore 可重新整理安裝最新版。

## 角色：維護者

### US-4：以 workflow_dispatch 觸發發行
作為維護者，我想要以 `workflow_dispatch` 指定 `release_tag` 自動建置並發行，以便無手動步驟地交付新版。
- **驗收條件**：`../.github/workflows/cicd.yml` 的 `build:ipa`（已併入 `release:ipa`）建立/更新 Release，附掛 `.ipa` + `.dSYM.zip` + `manifest.json`。（註：`deploy:docs` 目前 `if: false` 停用，repo 為私有，饋流不自動重建。）

### US-5：監控 pipeline 健康
作為維護者，我想要每日自動檢查，以便及早發現 runner/Xcode 漂移。
- **驗收條件**：`../.github/workflows/cicd.yml` 的每日排程於 `main` 執行（註：`deploy:docs` 目前 `if: false` 停用，repo 為私有）；失敗時通知。（`test:sast` 已移除，待 Stage C GameCI 重建。）

## 角色：貢獻者

### US-6：在 PR 上跑 CI
作為貢獻者，我想要對 PR 自動執行未簽署建置與文件部署，以便在合併前驗證變更。
- **驗收條件**：`../.github/workflows/cicd.yml` 於 PR 到 `main` 觸發 `deploy:docs`（`build:ipa` 僅 `workflow_dispatch`）。（註：`deploy:docs` 目前 `if: false` 停用，repo 為私有。）回報 Pages 部署結果。（測試 job 待 Stage C 重建。）

## 角色：玩家

### US-7：FPS 射擊飛覽香港 3D 模型
作為玩家，我想要在飛覽香港真實攝影測量 3D 模型時持槍射擊，以增加互動趣味性與沉浸感。
- **驗收條件**：第一人稱視角下，畫面顯示程序化槍+手視模;左側射擊按鈕(移動搖桿上方,行動 2.5× 縮放)長按可連發命中掃描(150m raycast);命中點顯示碰撞效果(spark + glow + 閃光燈 + 碎屑拋飛);動態準星(描邊高對比)命中時變色、射擊/移動時張開;命中顯示標記動畫(描邊)+ 命中音;彈藥 HUD(高對比深色面板 + 文字陰影 + 行動 2.5× 縮放)顯示剩餘彈藥並於耗盡時自動裝填;視模搖晃 sway + 後座力 kick 隨射擊/視角轉動作用;射擊產生槍口閃光、彈道線與程序化槍聲;射擊按鈕與移動/視角觸控互不干擾;啟動時顯示「港版 FPS」(粗體 + 描邊)splash 3 秒後進入載入頁。
