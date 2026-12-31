# Exile PriceCat

《流亡黯道 2》台服查價工具。按一次 **Alt** 或自訂查價鍵，即可在地面掉落物、交易所清單和探險「符形組合」旁查看單件參考價。

**下載、使用及更新完全免費。** 使用第三方工具可能導致帳號遭限制、暫時停權或永久封鎖。請先閱讀[台服使用條款](https://pathofexile.tw/legal/terms-of-use-and-privacy-policy)和 [GGG 工具規範](https://www.pathofexile.com/developer/docs)，自行決定是否使用並承擔風險。在適用法律允許的範圍內，作者不對因使用本程式而遭停權、封鎖或因此產生的任何損失負責。

## 下載與使用

1. 從 [Releases](../../releases/latest) 下載完整 ZIP 並解壓縮。Windows x64 需有 .NET Framework 4.8 和 Windows 繁體中文 OCR。
2. 執行 `Exile PriceCat.exe`，以無邊框或視窗模式開啟遊戲。可沿用原有過濾器。
3. 等物品名稱出現後按查價鍵。再按一次會重新查價。按其他鍵、點擊滑鼠或捲動滾輪可收起價籤。

勾選「常駐價目表」可查看釘選物品。拖曳標題列可移動視窗，雙擊標題列可回到預設位置。

## 行情與辨識

每小時更新台服行情，優先使用 [PoE Pricer TW](https://www.poepricer.com/?view=currency&game=poe2)，缺項由[流亡 2 編年史](https://poe2db.tw/tw/Economy)補價。兩站都缺價的傳奇裝備，才採用 [52BD 台服](https://52bd.com/poe2/economy?realm=tw&type=ALL)當季近 24 小時內的報價。將游標移到「行情來源」可查看 52BD 的更新時間和每小時成交量。

E 代表崇高石，D 代表神聖石。灰色「—」表示已辨識品名但暫無報價。† 表示來源報價已超過 24 小時。交易前請自行核對品項、數量與市集掛單。

空間不足時優先顯示數字價格。查價後可在「上次掉落」確認每個已辨識品名的報價狀態。

每次按查價鍵最多擷取一張遊戲畫面，在本機辨識。程式不會儲存或上傳畫面。

- [完整使用說明與權利聲明](使用說明.txt)
- [品名辨識測試結果](辨識檢查.csv)
- [原始碼、編譯及測試方式](src/BUILD.md)

本程式為玩家自製工具。遊戲、商標、圖像及第三方資料的權利歸各權利人。編年史資料經整理和換算，依原站標示採 [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/)。其他來源依各自條款使用。
