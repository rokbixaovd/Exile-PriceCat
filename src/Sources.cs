using System.Diagnostics;
using System.Reflection;

[assembly: AssemblyTitle("Exile PriceCat")]
[assembly: AssemblyProduct("Exile PriceCat")]
[assembly: AssemblyDescription("POE 2 台服物品參考價格")]
[assembly: AssemblyVersion("4.11.0.0")]
[assembly: AssemblyFileVersion("4.11.0.0")]

namespace LootTW {
sealed class SourceWindow:Window {
    static void Open(string url){
        Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
    }
    public SourceWindow(float testScale=0):base("Exile PriceCat   /   資料與聲明",660,642,testScale){
        L("完全免費",24,14,612,34,Palette.Green,20,true);
        L("Exile PriceCat 是玩家自製的第三方工具。下載、使用及更新均完全免費。",24,50,612,32,Palette.White,15);
        L("帳號停權風險",24,92,612,34,Palette.Gold,18,true);
        L("使用本程式可能導致遊戲帳號遭限制、暫時停權或永久封鎖。\n請先查閱遊戲官方規範，自行決定是否使用並承擔相關風險。\n在適用法律允許的範圍內，作者不對因使用本程式而遭停權、封鎖\n或因此產生的任何損失負責。",24,130,612,100,Palette.White,15);
        L("行情來源",24,242,612,34,Palette.Green,18,true);
        L("每小時查詢 PoE Pricer TW 台服行情，缺價時查流亡 2 編年史的 24 小時資料。\n兩站都缺價的傳奇裝備，採用 52BD 台服近 24 小時內更新的報價。",24,280,612,52,Palette.White,14);
        B("PoE Pricer TW  ↗",24,342,184,37,()=>Open("https://www.poepricer.com/?view=currency&game=poe2"));
        B("流亡 2 編年史  ↗",222,342,184,37,()=>Open("https://poe2db.tw/tw/Economy"));
        B("52BD 台服  ↗",420,342,184,37,()=>Open("https://52bd.com/poe2/economy?realm=tw&type=ALL"));
        L("交易與權利歸屬",24,393,612,34,Palette.Green,18,true);
        L("「—」表示暫無報價。行情、換算與辨識結果僅供參考，可能延遲或有誤。\n交易前請核對品項與市集掛單。法律允許的範圍內，作者不負交易損失責任。\n本程式與 Grinding Gear Games、熱酷科技、Garena 及上述網站無隸屬或背書關係。\n遊戲、商標、圖像及資料權利歸各權利人。編年史資料經整理及換算，依原站標示\n採 CC BY-NC-SA 3.0。其他來源依各自條款使用。",24,433,612,120,Palette.White,14);
        B("編年史授權  ↗",24,577,148,40,()=>Open("https://creativecommons.org/licenses/by-nc-sa/3.0/"));
        B("台服使用條款  ↗",182,577,148,40,()=>Open("https://pathofexile.tw/legal/terms-of-use-and-privacy-policy"));
        B("GGG 工具規範  ↗",340,577,158,40,()=>Open("https://www.pathofexile.com/developer/docs"));
        B("關閉",508,577,128,40,Close,true);
    }
}
}
