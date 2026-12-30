using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace LootTW {
static class Pricer {
    public const string Root="https://www.poepricer.com/api/v1/poe2/";
    [DataContract]
    sealed class Season {
        [DataMember] public string league {get;set;}
        [DataMember] public string gameVersion {get;set;}
        [DataMember] public bool ready {get;set;}
    }
    [DataContract]
    sealed class Price {
        [DataMember] public double? divinePer1 {get;set;}
        [DataMember] public double? exaltPer1 {get;set;}
    }
    [DataContract]
    sealed class Row {
        [DataMember] public string code {get;set;}
        [DataMember] public string name {get;set;}
        [DataMember] public string last_updated {get;set;}
        [DataMember] public Price price {get;set;}
    }
    // These rows are labelled by their POE2 metadata basename instead of a localized name.
    // The suffixes were matched to the individual item's Metadata/Items/SoulCores entry.
    static readonly Dictionary<string,string> SoulCores=new Dictionary<string,string>{
        {"SoulCoreSpecial16","jiquanis-soul-core-of-automation"},
        {"SoulCoreSpecial17","jiquanis-soul-core-of-malediction"},
        {"SoulCoreSpecial20","jiquanis-soul-core-of-radiance"},
        {"SoulCoreSpecial21","jiquanis-soul-core-of-severing"},
        {"SoulCoreSpecial22","jiquanis-soul-core-of-rippling"},
        {"SoulCoreSpecial23","jiquanis-soul-core-of-quaking"},
        {"SoulCoreSpecial27","jiquanis-soul-core-of-squalls"},
        {"SoulCoreSpecial28","jiquanis-soul-core-of-thundering"},
        {"SoulCoreSpecial29","atziris-soul-core-of-devotion"},
        {"SoulCoreSpecial31","atziris-soul-core-of-alacrity"},
        {"SoulCoreSpecial32","atziris-soul-core-of-inoculation"}
    };
    static T Parse<T>(string json) where T:class {
        var serializer=new DataContractJsonSerializer(typeof(T));
        using(var data=new MemoryStream(Encoding.UTF8.GetBytes(json))){
            var result=serializer.ReadObject(data) as T;
            if(result==null)throw new InvalidDataException("PoE Pricer TW 回傳空資料。");
            return result;
        }
    }
    internal static string League(string json){
        var season=Parse<Season>(json);
        if(season.gameVersion!="poe2"||!season.ready||String.IsNullOrWhiteSpace(season.league))
            throw new InvalidDataException("PoE Pricer TW 的 POE 2 聯盟尚未就緒。");
        return season.league;
    }
    static Item Resolve(Book book,Row row){
        if(String.IsNullOrWhiteSpace(row.code)||String.IsNullOrWhiteSpace(row.name))return null;
        string name=Book.Key(row.name);
        Item item;
        if(book.ById.TryGetValue(row.code,out item))return Book.Key(item.Name)==name?item:null;
        string id;
        if(row.code.StartsWith("metadata-",StringComparison.Ordinal)&&SoulCores.TryGetValue(name,out id))
            return book.ById[id];
        // Several slugs differ in their treatment of accents and apostrophes.
        if(book.ByZh.TryGetValue(name,out item)&&Book.Key(item.Name)==name)return item;
        return null;
    }
    static bool Timestamp(Row row,DateTimeOffset time,out DateTimeOffset stamp){
        return DateTimeOffset.TryParse(row.last_updated,Book.Inv,DateTimeStyles.AssumeUniversal,out stamp)
            &&stamp.Year>=2020&&stamp<=time.AddMinutes(15);
    }
    internal static MarketData Read(Book book,string league,string json){
        var market=new MarketData{League=league,Time=DateTimeOffset.UtcNow};
        var rows=Parse<Row[]>(json);
        // Apply the same timestamp rule to the conversion rate as to a
        // regular quote. A stale duplicate must not price other items.
        DateTimeOffset newest=DateTimeOffset.MinValue;
        double currentRate=0;
        foreach(var row in rows){
            if(row==null||row.code!="divine"||row.price==null||Resolve(book,row)!=book.ById["divine"])continue;
            DateTimeOffset stamp;
            double rate=row.price.exaltPer1.GetValueOrDefault();
            if(!Timestamp(row,market.Time,out stamp)||stamp<=newest||!MarketData.ValidPrice(rate))continue;
            newest=stamp;
            currentRate=rate;
        }
        foreach(var row in rows){
            if(row==null||row.price==null)continue;
            var item=Resolve(book,row);
            if(item==null)continue;
            DateTimeOffset updated;
            if(!Timestamp(row,market.Time,out updated))continue;
            double exalt=row.price.exaltPer1.GetValueOrDefault();
            double divine=row.price.divinePer1.GetValueOrDefault();
            // Keep the site's own per-row denomination. Only compute a missing field.
            if(MarketData.ValidPrice(currentRate)){
                if(!MarketData.ValidPrice(exalt))exalt=divine*currentRate;
                if(!MarketData.ValidPrice(divine))divine=exalt/currentRate;
            }
            if(!MarketData.ValidPrice(exalt)||!MarketData.ValidPrice(divine))continue;
            PricerEntry existing;
            if(market.Pricer.TryGetValue(item.Id,out existing)&&existing.Updated>=updated)continue;
            market.Values[item.Id]=exalt;
            market.Volume[item.Id]=0;
            market.Pricer[item.Id]=new PricerEntry{Divine=divine,Updated=updated};
        }
        if(market.Pricer.Count<30)throw new InvalidDataException("PoE Pricer TW 可用的報價不足，保留上次行情。");
        return market;
    }
    internal static MarketData FillMissing(MarketData primary,MarketData database){
        database.Validate();
        primary.DatabaseRate=database.Values["divine"];
        foreach(var pair in database.Values){
            if(primary.Values.ContainsKey(pair.Key))continue;
            primary.Values.Add(pair.Key,pair.Value);
            primary.Volume.Add(pair.Key,database.Volume[pair.Key]);
            if(database.Supplement.Contains(pair.Key))primary.Supplement.Add(pair.Key);
        }
        primary.Validate();
        return primary;
    }
}
}
