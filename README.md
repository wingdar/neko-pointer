# NekoPointer 🐾

[![組譯與發佈](https://github.com/wingdar/neko-pointer/actions/workflows/build.yml/badge.svg)](https://github.com/wingdar/neko-pointer/actions/workflows/build.yml)
[![最新版本](https://img.shields.io/github/v/release/wingdar/neko-pointer?label=%E4%B8%8B%E8%BC%89)](https://github.com/wingdar/neko-pointer/releases/latest)
[![授權：BSD 3-Clause](https://img.shields.io/badge/%E6%8E%88%E6%AC%8A-BSD%203--Clause-blue)](LICENSE)

一隻住在 Windows 桌面上的小貓，會跟著滑鼠游標走路、奔跑、揮掌、打瞌睡。

*A little cat that follows your mouse cursor on the Windows desktop. Single ~100 KB executable, no installation.*

![21 種動作](docs/actions.gif)

## 特色

- **21 種動作**：走路、奔跑、坐下、趴下、睡覺、揮掌、翻滾、轉暈、舔毛、打哈欠等。
- **6 種花色**：黑貓、橘虎斑、灰虎斑、白貓、三花、金瞳黑貓。
- **動作連續**：以 3D 骨架和彈簧計算姿勢，任何動作之間都能平順銜接，並配合螢幕更新率繪製。
- **不擋操作**：貓的視窗會讓滑鼠點擊直接穿透，不影響底下的程式。
- **單一執行檔**：約 100 KB，免安裝，不需要額外的執行環境。

## 下載與使用

1. 到 [Releases](https://github.com/wingdar/neko-pointer/releases/latest) 下載 `NekoPointer-版本.zip`。
2. 解壓縮到任一資料夾，執行 `NekoPointer.exe`。
3. 在右下角系統匣的貓圖示上按右鍵，可以更換花色、大小和其他設定。

**系統需求**：64 位元 Windows 10（1703 以上）或 Windows 11。

### 安全警告與防毒軟體

執行檔沒有數位簽章，又會更換系統游標和讀取滑鼠狀態，所以可能遇到：

- **Windows SmartScreen** 在第一次執行時跳出警告。
- **防毒軟體誤判**。已知 Surfshark 防毒會以啟發式規則 `HEUR/APC.Misc` 隔離 `NekoPointer.exe` 和 `build.bat`。

程式不會連上網路，只讀取滑鼠和音量鍵的狀態，並只寫入自己的設定檔，以及你勾選「開機時啟動」時的登錄項目。每個發佈檔都由 GitHub Actions 直接從本專案的原始碼組譯，過程公開可查，並附有 `SHA256SUMS.txt` 供核對。如果仍有疑慮，可以檢視原始碼後[自行組譯](#自行組譯)。

## 和貓互動

| 你的操作 | 貓的反應 |
|---|---|
| 慢慢移動滑鼠／快速移動滑鼠 | 走路／奔跑 |
| 左鍵／右鍵／中鍵 | 左掌／右掌／雙掌撲 |
| 按住拖曳 | 抓住游標 |
| 滾輪 | 翻滾 |
| 左右輕搖滑鼠 | 呼嚕轉圈 |
| 左右猛搖滑鼠 | 轉暈跌倒 |
| 按音量鍵 | 喵叫 |
| 系統顯示忙碌游標 | 坐著等待載入 |
| 停止操作 | 坐下，偶爾舔毛、搔癢、伸懶腰、打哈欠或東張西望，約 24 秒後趴下睡覺 |

按 <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>C</kbd> 或雙擊系統匣圖示，可以隨時停用或啟用。

## 系統匣選單

| 項目 | 說明 |
|---|---|
| 花色 | 6 種花色 |
| 播放動作 | 直接播放 21 種動作中的任何一種 |
| 大小 | 60%、80%、100%、130%、170% |
| 點擊標記 | 把系統游標換成圓點、腳印或[毛線球](#毛線球標記)，或保留原本的游標 |
| 點擊音效 | 揮掌時的拍擊聲，預設開啟 |
| 按音量鍵時發出喵聲 | 預設關閉 |
| 不出現在截圖中 | 截圖和螢幕錄影時隱藏貓，需要 Windows 10 2004 以上 |
| 開機時啟動 | 寫入目前使用者的開機啟動項目，取消勾選即移除 |

設定存在執行檔旁邊的 `settings.ini`。要移除程式時，先取消「開機時啟動」並結束程式，再刪除資料夾即可。

### 毛線球標記

![毛線球標記](docs/yarn.png)

毛線的尾端就是實際的點擊位置，貓掌也會拍在這裡。平常是莓紅色，移到連結上會變成橘黃色。

### 游標沒有還原？

程式執行時會有兩個 `NekoPointer.exe`，其中一個專門負責在主程式意外結束時還原系統游標。萬一游標仍然沒有恢復，執行：

```powershell
.\NekoPointer.exe --restore
```

## 自行組譯

不需要安裝 Visual Studio 或 .NET SDK，用 Windows 內建的 .NET Framework 編譯器就能組譯：

```powershell
git clone https://github.com/wingdar/neko-pointer.git
cd neko-pointer
.\build.bat
```

執行測試（使用模擬輸入，不會動到真正的滑鼠）：

```powershell
.\NekoPointer.exe --test test-output
```

測試結果寫在 `test-output\result.txt`，同一個資料夾也會輸出動作分格圖。

### 原始碼

| 檔案 | 內容 |
|---|---|
| `Program.cs` | 視窗、系統游標、滑鼠輸入、音效、系統匣選單 |
| `Cat.cs` | 跟隨、動作選擇、步態與姿勢 |
| `CatDraw.cs` | 花色，以及把 3D 骨架投影成向量圖 |
| `Tests.cs` | 行為與滑順度測試 |

程式以 C# 5 撰寫，請避免使用更新的語法，否則 Windows 內建的編譯器無法組譯。

## 發佈新版本

推送到 `main` 或開啟 pull request 時，GitHub Actions 會自動組譯並執行測試。推送 `v` 開頭的標籤時，測試通過後會自動建立 Release 並附上執行檔：

```powershell
git tag v1.0.2
git push origin v1.0.2
```

## 致謝

互動概念受 [Cat Cursor](https://www.catcursor.space/) 啟發，兩者沒有隸屬或合作關係。貓掌音效由 AI 音效工具生成後剪輯，喵聲由程式即時合成。

## 授權

本專案採用 [BSD 3-Clause](LICENSE) 授權。
