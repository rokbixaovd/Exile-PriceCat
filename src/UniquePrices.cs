using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace LootTW {
static class UniquePrices {
    internal const string Url="https://52bd.com/poe2/economy?realm=tw&window=1h&type=";
    static readonly Dictionary<string,string> Categories=new Dictionary<string,string>{
        {"UniqueWeapons","武器"},{"UniqueArmours","護甲"},{"UniqueAccessories","飾品"},
        {"UniqueJewels","珠寶"},{"UniqueFlasks","藥劑"},{"UniqueCharms","藥劑"},
        {"UniqueSanctumRelics","聖域"}
    };
    internal static int PageCount {get{return Categories.Count;}}

    [DataContract] sealed class Page {
        [DataMember] public string realm {get;set;}
        [DataMember] public string leagueNameTw {get;set;}
        [DataMember] public string leagueGroup {get;set;}
        [DataMember] public string window {get;set;}
        [DataMember] public string type {get;set;}
        [DataMember] public string updatedAt {get;set;}
        [DataMember] public bool available {get;set;}
        [DataMember] public bool realmIsolated {get;set;}
        [DataMember] public bool stale {get;set;}
        [DataMember] public Rate rates {get;set;}
        [DataMember] public Line[] lines {get;set;}
    }
    [DataContract] sealed class Rate {
        [DataMember] public string exalted {get;set;}
    }
    [DataContract] sealed class Line {
        [DataMember] public string nameTw {get;set;}
        [DataMember] public string economyType {get;set;}
        [DataMember] public string primary {get;set;}
        [DataMember] public string unit {get;set;}
        [DataMember] public string exaltedValue {get;set;}
        [DataMember] public string volume {get;set;}
        [DataMember] public string updatedAt {get;set;}
    }

    // Read only the public economy object in the rendered page, without running scripts.
    static Page ReadPage(string html){
        var match=Regex.Match(html,@"(?<key>""economy""\s*:\s*)\{\s*""available""\s*:");
        if(!match.Success)throw new InvalidDataException("缺少行情資料。");
        int start=match.Index+match.Groups["key"].Length,depth=0;
        bool quoted=false;
        for(int i=start;i<html.Length;i++){
            char ch=html[i];
            if(quoted&&ch=='\\'){i++;continue;}
            if(ch=='"'){quoted=!quoted;continue;}
            if(quoted)continue;
            if(ch=='{')depth++;
            if(ch=='}'&&--depth==0){
                using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(html.Substring(start,i-start+1))))
                    return (Page)new DataContractJsonSerializer(typeof(Page)).ReadObject(stream);
            }
        }
        throw new InvalidDataException("行情資料不完整。");
    }
    static bool Recent(string text,DateTimeOffset now,out DateTimeOffset stamp){
        return DateTimeOffset.TryParse(text,Book.Inv,DateTimeStyles.AssumeUniversal,out stamp)
            &&stamp>now.AddHours(-24)&&stamp<=now.AddMinutes(10);
    }
    static bool Amount(string text,out double value){
        return double.TryParse(text,NumberStyles.AllowDecimalPoint,Book.Inv,out value)&&MarketData.ValidPrice(value);
    }
    static void FillPage(Book book,MarketData market,string type,string html){
        Page page=ReadPage(html);
        DateTimeOffset updated;
        double rate;
        if(page==null||!page.available||page.stale||!page.realmIsolated||page.realm!="tw"||
           page.window!="1h"||page.leagueGroup!="current"||page.leagueNameTw!=market.League||
           page.type!=type||!Recent(page.updatedAt,market.Time,out updated)||
           page.rates==null||!Amount(page.rates.exalted,out rate)||page.lines==null)
            throw new InvalidDataException("台服聯盟、時間或報價欄位不符。");

        // A name shared by several variants cannot be priced safely from a ground label.
        var groups=page.lines.Where(row=>row!=null&&!String.IsNullOrWhiteSpace(row.nameTw))
            .GroupBy(row=>Book.Key(row.nameTw));
        foreach(var group in groups){
            if(group.Count()!=1)continue;
            var row=group.First();
            Item item;
            if(row.economyType!=type||!book.ByZh.TryGetValue(group.Key,out item)||
               item.Category!=Categories[type]||item.FullNames.Length==0||Book.Key(item.Name)!=group.Key||
               market.Values.ContainsKey(item.Id))continue;
            DateTimeOffset stamp;
            double price,exalted;
            long volume;
            if(!Recent(row.updatedAt,market.Time,out stamp)||!Amount(row.primary,out price)||
               !Amount(row.exaltedValue,out exalted)||!long.TryParse(row.volume,NumberStyles.None,Book.Inv,out volume)||volume<=0)
                continue;
            if(row.unit!="divine"&&row.unit!="exalted")continue;
            double expected=row.unit=="divine"?price*rate:price;
            if(Math.Abs(expected-exalted)>Math.Max(.01,rate*.00005))continue;
            double divine=row.unit=="divine"?price:price/rate;
            if(!MarketData.ValidPrice(divine))continue;
            market.Values.Add(item.Id,exalted);
            market.Volume.Add(item.Id,volume);
            market.Unique.Add(item.Id,new PricerEntry{Divine=divine,Updated=stamp});
        }
    }
    internal static void FillMissing(Book book,MarketData market,Func<string,string> load){
        if(market.Pricer.Count==0||market.DatabaseRate<=0)return;
        int failed=0;
        foreach(var type in Categories.Keys){
            try{FillPage(book,market,type,load(type));}
            catch(InvalidDataException){failed++;}
            catch(IOException){failed++;}
            catch(SerializationException){failed++;}
            catch(System.Xml.XmlException){failed++;}
            catch(System.Net.Http.HttpRequestException){failed++;}
            catch(OperationCanceledException){failed++;}
            catch(FormatException){failed++;}
        }
        if(failed>0)market.Warning="52BD 有 "+failed+" 類傳奇暫時無法更新，15 分鐘後重試。";
        market.Validate();
    }
}
}
