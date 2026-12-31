# Exile PriceCat 4.11

使用 Windows x64、.NET Framework 4.8、WinForms 及 Windows 繁中 OCR。以 PowerShell 在此資料夾執行。

```powershell
& .\build.ps1
& '.\bin\Exile PriceCat.exe' --test .\test-out | Out-Null
Get-Content .\test-out\result.txt -Encoding UTF8
& '.\bin\Exile PriceCat.exe' --audit .\test-out\audit.tsv 2160 mixed all | Out-Null
Get-Content .\test-out\audit.tsv -Encoding UTF8 -Tail 1
& '.\bin\Exile PriceCat.exe' --online-test .\online-result.txt | Out-Null
Get-Content .\online-result.txt -Encoding UTF8
```

- --test 可在測試資料夾之後依序追加原始過濾器、城鎮截圖、舊版副本、原偏好檔路徑。資料夾會寫入測試輸出。請指定空目錄。
- Glass.cs 在記憶體中以預乘 Alpha 繪製透明背景及價籤，再以 UpdateLayeredWindow 一次更新整個浮窗。第一次顯示前先提交完整畫面。測試會檢查窗體顯示順序、透明背景、舊價籤清除、焦點和不同尺寸。
- Expedition.cs 從淺色橫列定位探險「符形組合」，分出圖案、數量、品名和價籤區域。Reader.cs 逐列辨識品名，必要時用本機字型核對每個字。測試涵蓋重複品項、位置與順序變動、不同堆疊數量、未知品名及價籤避讓。
- Window.cs 在每次查價時更換批次編號，等候擷取、文字辨識與顯示都會檢查編號。InputEdges.cs 只在查價期間接收 Windows Raw Input 的按下與放開事件，不攔截遊戲操作，不儲存輸入內容。若無法註冊，則改用按鍵狀態輪詢，此時捲動滾輪或極短的點擊可能無法收起價籤。
- Draw.cs 的常駐價目表由可拖曳的標題列與滑鼠可穿透的清單組成。偏好檔前七行沿用舊格式，第八行為 default 或以百萬分率記錄的 X,Y 位置，依遊戲範圍扣除價目表尺寸後的空間換算。--test 會用遊戲外的測試視窗檢查顯示與收起、連續兩批價籤、位置還原及視窗樣式。
- `--measure <圖片路徑> <報告路徑>` 在本機讀取指定圖片，將數量、物品、位置、測試單價與價籤排版結果寫入指定文字檔。使用內建行情測試排版，時間視為有效。可在最後加上測試用的寬度像素值，模擬不同畫面尺寸。這項測試不會讀取遊戲視窗，也不會更新行情。
- Exchange.cs 依淡金色文字和對齊的欄位辨識交易所。Reader.cs 逐格辨識，Wrapped.cs 將同格的兩行合併，必要時比對可見筆畫。Draw.cs 會依格內剩餘空間調整價籤，不將交易所項目送往地面價籤排版。測試涵蓋欄位移動、跨行、重疊檢查及窄欄的舊價標記。
- `--audit <報告路徑> <畫面高度> <mixed 或 yellow> <all、market、idols 或 short>` 會用系統字型產生模擬標籤，逐批檢查外框、品名、價格及價籤數量。all 為完整目錄，market 包含有色碼或有價格的物品，idols 為魔偶，short 為一至二字品名。報告只使用內建行情，不讀取遊戲及個人快取。測試資料為本機產生，無法涵蓋所有實際遊戲畫面。
- Frames.cs 偵測漸層、淺色、縮放及部分遮擋的物品框。Reader.cs 優先使用過濾器色碼，接著分批辨識文字，核對首末字的位置及品名前綴。GroundShapes.cs 使用系統字型比對整行筆畫。Draw.cs 會保留待辨識物品的空間，必要時將品名與價格一起移到空位。
- --online-test 在程式旁的 LootTW-TW-Data 內寫入新版行情並重讀核對。--snapshot 後指定輸出檔案可更新內建 tw.tsv，再重新編譯。若再傳入離線目錄，則讀取 league.json、currency.json 和編年史的 18 個 HTML 檔。
- Pricer.cs 解析台服 POE 2 當期聯盟與通貨頁的全分類資料。Feed.cs 解析編年史 TW Realm 24 小時報價。Pricer.FillMissing 僅將主站缺少的物品加入，並保留不同來源的匯率。Market.cs 保存來源和原始報價時間，舊版設定保存在原資料夾。
- UniquePrices.cs 讀取 52BD 台服當季的七類傳奇行情，核對品名、分類、更新時間、成交量及該站匯率。只有 PoE Pricer TW 與編年史都缺價時才補入。各分類以公開頁面提供的資料為限。離線測試可在 --snapshot 目錄放入七個同名分類 HTML，例如 UniqueWeapons.html。Market.cs 讀取既有 v4 行情，將新行情存至 prices-tw-v5.tsv。
- market.tsv 及 catalog.tsv 的順序決定物品色碼。新增有英文基底的項目請放在既有色碼之後。Filter.cs 會辨識舊版副本和內容摘要，保留原始過濾器的尾段。InputEdges.cs 處理查價鍵及設定。每次按鍵最多讀一張畫面，Reader.cs 後續在同一畫面補讀文字。
- Market.cs 只回傳該品項的報價、碎片折算或有效的手填掛價。缺價時回傳 null，由 Draw.cs 在排完數字價格後繪製灰色「—」。標記只放在物品旁或自己的欄位內，單獨計數。`--measure` 和 `--audit` 會分別記錄價格及缺價標記數量。
- pricecat.png 為使用者提供的原圖。程式內嵌原圖與 app.ico。可透過 icon.ps1 重建多尺寸圖示。資料來源與使用說明請見上層的使用說明.txt。
