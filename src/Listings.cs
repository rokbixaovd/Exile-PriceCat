using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Diagnostics;

namespace LootTW {
sealed class Listings {
    readonly string path;
    internal sealed class Listing {
        public double Value;
        public string Unit;
        public DateTimeOffset Time;
        public bool Fresh {get{return Time<=DateTimeOffset.UtcNow&&Time>DateTimeOffset.UtcNow.AddHours(-24);}}
    }
    readonly Dictionary<string,Listing> values=new Dictionary<string,Listing>();
    public Listings(string filename=null){path=filename??Path.Combine(Book.Dir,"tw-asks.tsv");}
    public Listing Peek(Item it){
        Listing v;
        return values.TryGetValue(it.Id,out v)&&v.Fresh?v:null;
    }
    public Quote Get(Item it,double divine){
        var v=Peek(it);
        return v==null?null:new Quote{Item=it,E=v.Value*(v.Unit=="D"?divine:1),Source="掛"};
    }
    static bool Valid(double v,string u){return v>=.000001&&v<1e9&&(u=="D"||u=="E");}
    public void Load(Book book){
        if(!File.Exists(path))return;
        try{
            foreach(var row in File.ReadLines(path,Encoding.UTF8)){
                var a=row.Split('\t'); double v;DateTimeOffset t;
                if(a.Length!=4||!book.ById.ContainsKey(a[0])||!double.TryParse(a[1],NumberStyles.AllowDecimalPoint,Book.Inv,out v)
                    ||!Valid(v,a[2])||!DateTimeOffset.TryParseExact(a[3],"o",Book.Inv,DateTimeStyles.None,out t))continue;
                var ask=new Listing{Value=v,Unit=a[2],Time=t};
                if(ask.Fresh)values[a[0]]=ask;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public void Save(Item it,double amount,string unit,DateTimeOffset time){
        var copy=new Dictionary<string,Listing>(values);
        if(amount==0)copy.Remove(it.Id);
        else{
            if(!Valid(amount,unit))throw new Exception("單價或幣別無效。");
            copy[it.Id]=new Listing{Value=amount,Unit=unit,Time=time};
        }
        var txt=new StringBuilder();
        foreach(var p in copy.Where(p=>p.Value.Fresh))
            txt.AppendLine(p.Key+"\t"+p.Value.Value.ToString("0.############",Book.Inv)+"\t"+p.Value.Unit+"\t"+p.Value.Time.ToString("o",Book.Inv));
        Book.Write(path,txt.ToString());
        values.Clear();foreach(var p in copy)if(p.Value.Fresh)values[p.Key]=p.Value;
    }
    public int FreshCount {get{return values.Count(x=>x.Value.Fresh);}}
}
sealed class TradeWindow:Window {
    public TradeWindow(Book book,Item it):base("Exile PriceCat   /   台服市集",490,306){
        var current=book.Listings.Peek(it);
        L(it.Name,20,10,447,36,Palette.White,19,true);
        L("開啟台服官網時會複製品名。登入後貼上品名查詢掛單。",20,49,452,29,Palette.Dim);
        B("複製品名並開啟台服市集",20,85,267,38,()=>{
            Clipboard.SetText(it.Name);
            Process.Start(new ProcessStartInfo("https://pathofexile.tw/trade2"){UseShellExecute=true});
        });
        if(book.MarketQuote(it)!=null){
            L("已有台服行情或碎片折算，優先顯示自動更新的單價。",20,148,452,46,Palette.Green);
            B("完成",330,247,136,38,()=>Close(),true);
            return;
        }
        L("選填台服每件掛價，僅存本機，24 小時後失效。",20,136,452,26,Palette.White);
        var txt=Input(20,177,160);
        var unit=new ComboBox{Bounds=R(190,177,136,32),DropDownStyle=ComboBoxStyle.DropDownList,Font=Face(15)};
        unit.Items.AddRange(new object[]{"E  崇高石","D  神聖石"});Controls.Add(unit);
        unit.SelectedIndex=current!=null&&current.Unit=="D"?1:0;
        if(current!=null)txt.Text=current.Value.ToString("0.############",Book.Inv);
        L(current==null?"「掛」僅供參考。裝備詞綴或等級不同，價格可能差很多。":
          "這筆掛價將於 "+current.Time.AddHours(24).LocalDateTime.ToString("MM/dd HH:mm")+" 到期。",20,208,455,30,Palette.Dim,13);
        if(current!=null)B("清除掛價",20,248,121,37,()=>{book.Listings.Save(it,0,"E",DateTimeOffset.UtcNow);DialogResult=DialogResult.OK;});
        B("取消",185,248,116,37,()=>Close());
        B("儲存掛價",315,248,151,37,()=>{
            double n;
            if(!double.TryParse(txt.Text.Trim(),NumberStyles.AllowDecimalPoint,Book.Inv,out n)||!(n>0))throw new Exception("請輸入大於零的數字。");
            book.Listings.Save(it,n,unit.SelectedIndex==1?"D":"E",DateTimeOffset.UtcNow);DialogResult=DialogResult.OK;
        },true);
    }
}
}
