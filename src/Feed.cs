using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Net;
using System.Net.Http;
using System.Globalization;
using System.Threading;

namespace LootTW {
// Pricer is authoritative. The PoE2DB parser supplies only missing items.
static class Feed {
    public const string Url="https://poe2db.tw/tw/Economy";
    static readonly string[] Categories={"Currency","Fragments","Ritual","Essences","Breach","Delirium","Expedition","Runes","Soul_Cores","Idols","Uncut_Gems","Abyss","Gems","Atziris_Temple","Conquerors"};
    static readonly string[] Units={"divine","exalted","chaos"};
    static readonly Regex Body=new Regex(@"<tbody\b[^>]*>(.*?)</tbody>",RegexOptions.Singleline);
    static readonly Regex Row=new Regex(@"<tr\b[^>]*>(.*?)</tr>",RegexOptions.Singleline);
    static readonly Regex Cell=new Regex(@"<td\b[^>]*>(.*?)</td>",RegexOptions.Singleline);
    static readonly Regex Trade=new Regex(@"([\d,.]+)\s*<a\s+href=""Economy_([a-z0-9'-]+)""[^>]*>(.*?)</a>",RegexOptions.Singleline);
    static readonly Regex Head=new Regex(@"<h5[^>]*>(.*?)\s*/\s*(\d+)\s*</h5>",RegexOptions.Singleline);
    static string Plain(string html){return WebUtility.HtmlDecode(Regex.Replace(html,"<[^>]+>","")).Trim();}
    static double Num(string s){
        double d;
        if(!double.TryParse(s.Replace(",",""),NumberStyles.AllowDecimalPoint,Book.Inv,out d)||!(d>0&&d<1e12))
            throw new InvalidDataException("無效的兌換量。");
        return d;
    }
    internal class Pair {
        public string Id,Unit,Name;
        public double Ratio,Volume;
    }
    internal static List<Pair> Read(string page,string html){
        bool detail=Units.Contains(page);
        string expect=detail?"TW Realm Economy":"TW Realm Economy "+page.Replace('_',' ').Replace("Atziris","Atziri's");
        if(!html.Contains(expect)||html.Contains("US Realm Economy")||!html.Contains("24h Value")||!html.Contains("24h volume traded"))
            throw new InvalidDataException(page+" 並非已確認的台服 24h 行情。");
        var heads=Head.Matches(html);var bodies=Body.Matches(html);
        if(bodies.Count==0||heads.Count!=bodies.Count)throw new InvalidDataException(page+" 表格格式已改變。");
        int idx=detail?bodies.Count-1:0;
        var rows=Row.Matches(bodies[idx].Groups[1].Value);
        string heading=Plain(heads[idx].Groups[1].Value);
        if((!detail&&heading!=expect)||int.Parse(heads[idx].Groups[2].Value)!=rows.Count)
            throw new InvalidDataException(page+" 表格未完整下載。");
        var result=new List<Pair>();
        foreach(Match row in rows){
            var cells=Cell.Matches(row.Groups[1].Value);
            if(cells.Count!=(detail?2:4))throw new InvalidDataException(page+" 表格欄位不符。");
            var pairs=Trade.Matches(cells[detail?0:1].Groups[1].Value);
            if(pairs.Count!=2)throw new InvalidDataException(page+" 兌換式格式不符。");
            string a=pairs[0].Groups[2].Value,b=pairs[1].Groups[2].Value;
            double n=Num(pairs[0].Groups[1].Value),m=Num(pairs[1].Groups[1].Value);
            double vol=Num(Plain(cells[cells.Count-1].Groups[1].Value));
            if(detail){
                if(b!=page)throw new InvalidDataException("補充兌換表單位不一致。");
                result.Add(new Pair{Id=a,Name=Plain(pairs[0].Groups[3].Value),Unit=b,Ratio=m/n,Volume=vol*n/m});
            }else{
                var name=Regex.Match(cells[0].Groups[1].Value,@"<a\s+href=""Economy_([^""]+)""[^>]*>(.*?)</a>",RegexOptions.Singleline);
                if(name.Groups[1].Value!=b||!Units.Contains(a))throw new InvalidDataException(page+" 物品或計價單位不一致。");
                result.Add(new Pair{Id=b,Name=Plain(name.Groups[2].Value),Unit=a,Ratio=n/m,Volume=vol});
            }
        }
        return result;
    }
    static MarketData Build(Book book,Func<string,string> load){
        var regular=new Dictionary<string,Pair>();
        var additional=new Dictionary<string,Pair>();
        foreach(string page in Categories.Concat(Units)){
            var records=Read(page,load(page));
            foreach(var rec in records){
                Item known;
                if(!book.ById.TryGetValue(rec.Id,out known)){
                    // Site slugs can change. Only extend coverage for exact, known TW names.
                    if(!book.ByZh.TryGetValue(Book.Key(rec.Name),out known)||(!known.Id.StartsWith("tw-")&&known.Category!="族裔輔助"))continue;
                    rec.Id=known.Id;
                }
                if(Book.Key(known.Name)!=Book.Key(rec.Name))continue;
                if(!Units.Contains(page)){regular[rec.Id]=rec;continue;}
                if(!regular.ContainsKey(rec.Id)&&(!additional.ContainsKey(rec.Id)||additional[rec.Id].Volume<rec.Volume))
                    additional[rec.Id]=rec;
            }
        }
        if(!Units.All(k=>regular.ContainsKey(k)))throw new InvalidDataException("缺少台服基準通貨。");
        // Example: 1 D for 799 E means 1 D = 799 E. Do not invert the item twice.
        var rates=new Dictionary<string,double>{{"exalted",1.0}};
        for(int i=0;i<3;i++)foreach(string unit in Units){
            Pair p=regular[unit];
            if(rates.ContainsKey(unit)&&!rates.ContainsKey(p.Unit))rates[p.Unit]=rates[unit]/p.Ratio;
            else if(!rates.ContainsKey(unit)&&rates.ContainsKey(p.Unit))rates[unit]=rates[p.Unit]*p.Ratio;
        }
        if(rates.Count!=3)throw new InvalidDataException("台服通貨沒有連通的兌換比率。");
        var snapshot=new MarketData{Time=DateTimeOffset.UtcNow,DatabaseRate=rates["divine"]};
        foreach(var p in regular.Values.Concat(additional.Values)){
            double value=rates.ContainsKey(p.Id)?rates[p.Id]:rates[p.Unit]*p.Ratio;
            if(value<=0||value>1e12||double.IsNaN(value))throw new InvalidDataException("異常的台服價格。");
            snapshot.Values.Add(p.Id,value);
            snapshot.Volume.Add(p.Id,(long)Math.Max(1,Math.Round(p.Volume)));
            if(additional.ContainsKey(p.Id))snapshot.Supplement.Add(p.Id);
        }
        snapshot.Validate();
        return snapshot;
    }
    static MarketData Combine(Book book,Func<string,string> load){
        var league=Pricer.League(load("league"));
        var primary=Pricer.Read(book,league,load("currency?league="+Uri.EscapeDataString(league)));
        MarketData database;
        try{
            database=Build(book,load);
        }catch(Exception e){
            primary.Validate();
            primary.Warning="編年史補價失敗，15 分鐘後重試。"+e.GetBaseException().Message;
            return primary;
        }
        return Pricer.FillMissing(primary,database);
    }
    public static MarketData FromFiles(Book book,string folder){
        Func<string,string> load=page=>{
            if(page=="league")return File.ReadAllText(Path.Combine(folder,"league.json"));
            if(page.StartsWith("currency?"))return File.ReadAllText(Path.Combine(folder,"currency.json"));
            return File.ReadAllText(Path.Combine(folder,page+".html"));
        };
        var data=Combine(book,load);
        if(File.Exists(Path.Combine(folder,"UniqueWeapons.html")))UniquePrices.FillMissing(book,data,load);
        return data;
    }
    public static MarketData Download(Book book,Action<int> progress){
        using(var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate})
        using(var client=new HttpClient(handler)){
            client.Timeout=TimeSpan.FromSeconds(20);
            client.MaxResponseContentBufferSize=6000000;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ExilePriceCat/4.11 (POE2 TW reference prices; hourly)");
            int index=0;
            Func<string,string> load=page=>{
                string url;
                if(page=="league")url=Pricer.Root+"league/latest";
                else if(page.StartsWith("currency?"))url=Pricer.Root+"currency/latest"+page.Substring("currency".Length);
                else if(page.StartsWith("Unique",StringComparison.Ordinal))url=UniquePrices.Url+page;
                else url=Url+(page=="Currency"?"":"_"+page);
                if(index>=3)Thread.Sleep(400);
                using(var response=client.GetAsync(url).GetAwaiter().GetResult()){
                    if(response.StatusCode!=HttpStatusCode.OK){
                        string source=page.StartsWith("Unique",StringComparison.Ordinal)?"52BD":index<2?"PoE Pricer TW":"編年史";
                        throw new IOException(source+" HTTP "+(int)response.StatusCode);
                    }
                    var content=response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    index++;
                    if(progress!=null)progress(index);
                    return content;
                }
            };
            var data=Combine(book,load);
            UniquePrices.FillMissing(book,data,load);
            return data;
        }
    }
}
}
