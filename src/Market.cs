using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Globalization;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Drawing;

namespace LootTW {
sealed class Item {
    public string Id, Name, English, Category;
    public int Code;
    public string[] FullNames;
    public Color Background { get {
        if(Code<0||Code>=1458)throw new InvalidOperationException("無辨識色碼");
        if(Code>=729){int extra=Code-729;return Color.FromArgb(88+extra%9*8,10+extra/9%9*8,12+extra/81*8);}
        int n=(Code*263+37)%729;
        return Color.FromArgb(8+n%9*8,10+n/9%9*8,12+n/81*8);
    }}
}
sealed class Quote {
    public Item Item;
    public double E;
    public long Volume;
    public string Source;
    public double Divine;
    public int SampleCount;
    public DateTimeOffset? Published;
    public bool Older {get{return Published.HasValue && Published.Value<DateTimeOffset.UtcNow.AddHours(-24);}}
    public string Mark {get{return Source??(Published.HasValue?(Older?"†":""):(Volume<5?"*":""));}}
    public string Format(double amount,string unit){
        string mark=Mark;
        return (mark.Length==0?"":mark+" ")+Book.Fmt(amount)+" "+unit;
    }
    public string Badge {get{return Format(E,"E");}}
    public string Provider {
        get{
            if(Source=="估")return "同階中位數";
            if(Source=="掛")return "手填掛價";
            if(Source=="折")return "碎片折算";
            return Published.HasValue?"PoE Pricer TW":"編年史";
        }
    }
    public Color Border {get {return E>=1000 ? Palette.Pink : E>=100 ? Palette.Gold :
        E>=10 ? Palette.Sky : E>=1 ? Palette.Green : Palette.Gray;}}
}
static class Palette {
    public static readonly Color Pink=Color.FromArgb(255,127,198), Gold=Color.FromArgb(255,196,90),
        Sky=Color.FromArgb(108,196,255), Green=Color.FromArgb(83,230,183), Gray=Color.FromArgb(178,190,207),
        Ink=Color.FromArgb(15,21,30), Panel=Color.FromArgb(25,34,47), Dim=Color.FromArgb(151,172,193),
        White=Color.FromArgb(237,244,250), Line=Color.FromArgb(46,60,77);
}
sealed class PricerEntry {
    public DateTimeOffset Updated;
    public double Divine;
}
class MarketData {
    const string Header="TW-POE2-PRICER-v4";
    public DateTimeOffset Time;
    public string League="";
    public string Warning="";
    public double DatabaseRate;
    public readonly Dictionary<string, double> Values=new Dictionary<string,double>();
    public readonly Dictionary<string, long> Volume=new Dictionary<string,long>();
    public readonly HashSet<string> Supplement=new HashSet<string>();
    public readonly Dictionary<string,PricerEntry> Pricer=new Dictionary<string,PricerEntry>();
    public bool Partial {get{return Pricer.Count==0||DatabaseRate<=0;}}
    public static bool ValidPrice(double value){return value>0&&value<1e12;}
    public void Validate(){
        if(Values.Count<30||!Values.ContainsKey("exalted")||Values["exalted"]!=1||
           !Values.ContainsKey("divine")||!Values.ContainsKey("chaos")||
           Time>DateTimeOffset.UtcNow.AddMinutes(10)||Time.Year<2020)
            throw new InvalidDataException("台服基準、時間或完整性驗證失敗。");
        if((Pricer.Count>0&&String.IsNullOrWhiteSpace(League))||League.Length>128||
           League.Any(Char.IsControl)||Volume.Count!=Values.Count||
           (DatabaseRate!=0&&!ValidPrice(DatabaseRate))||
           (Values.Count>Pricer.Count&&DatabaseRate==0))
            throw new InvalidDataException("台服行情來源欄位錯誤。");
        foreach(var entry in Values){
            long volume;
            if(!ValidPrice(entry.Value)||!Volume.TryGetValue(entry.Key,out volume))
                throw new InvalidDataException("行情價格或數量無效。");
            PricerEntry source;
            if(Pricer.TryGetValue(entry.Key,out source)){
                if(!ValidPrice(source.Divine)||source.Updated>Time.AddMinutes(15)||source.Updated.Year<2020||volume!=0)
                    throw new InvalidDataException("PoE Pricer TW 計價欄位無效。");
            }else if(volume<=0)throw new InvalidDataException("編年史成交量無效。");
        }
    }
    public string Save(){
        Validate();
        var s=new StringBuilder();
        s.AppendLine(String.Join("\t",Header,Time.ToString("o",Book.Inv),Values.Count.ToString(Book.Inv),
            League,DatabaseRate.ToString("R",Book.Inv),Pricer.Count.ToString(Book.Inv)));
        foreach(var pair in Values.OrderBy(k=>k.Key,StringComparer.Ordinal)){
            string id=pair.Key;
            PricerEntry quote;
            string extra=Pricer.TryGetValue(id,out quote)
                ?"pricer\t"+quote.Divine.ToString("R",Book.Inv)+"\t"+quote.Updated.ToString("o",Book.Inv)
                :(Supplement.Contains(id)?"pair":"category");
            s.AppendLine(id+"\t"+pair.Value.ToString("R",Book.Inv)+"\t"+Volume[id].ToString(Book.Inv)+"\t"+extra);
        }
        return s.ToString();
    }
    public static MarketData Load(TextReader reader,Book book){
        var header=(reader.ReadLine()??"").Split('\t');
        if(header.Length!=6||header[0]!=Header)throw new InvalidDataException("行情快取版本不符。");
        var m=new MarketData{
            Time=DateTimeOffset.ParseExact(header[1],"o",Book.Inv),
            League=header[3],DatabaseRate=double.Parse(header[4],Book.Inv)
        };
        string line;
        while((line=reader.ReadLine())!=null){
            if(line.Length==0)continue;
            var row=line.Split('\t');
            if(row.Length<4||!book.ById.ContainsKey(row[0]))throw new InvalidDataException();
            string id=row[0];
            m.Values.Add(id,double.Parse(row[1],Book.Inv));
            m.Volume.Add(id,long.Parse(row[2],Book.Inv));
            if(row.Length==6&&row[3]=="pricer"){
                m.Pricer.Add(id,new PricerEntry{
                    Divine=double.Parse(row[4],Book.Inv),Updated=DateTimeOffset.ParseExact(row[5],"o",Book.Inv)
                });
            }else if(row.Length==4&&row[3]=="pair")m.Supplement.Add(id);
            else if(row.Length!=4||row[3]!="category")throw new InvalidDataException("未知行情來源。");
        }
        if(m.Values.Count!=int.Parse(header[2])||m.Pricer.Count!=int.Parse(header[5]))
            throw new InvalidDataException("行情快取不完整。");
        m.Validate();
        return m;
    }
}
class Book {
    public static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    public static readonly string Dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"LootTW-TW-Data");
    public static readonly string Cache=Path.Combine(Dir,"prices-tw-v4.tsv");
    public readonly List<Item> All=new List<Item>();
    public readonly List<Item> Catalog=new List<Item>();
    public readonly GroundShapes Shapes=new GroundShapes();
    public readonly Listings Listings=new Listings();
    public static readonly Dictionary<string,string> Parts=new Dictionary<string,string>{
        {"regal-shard","regal"},{"transmutation-shard","transmute"},{"artificers-shard","artificers"}};
    public readonly Dictionary<string,Item> ByName=new Dictionary<string,Item>(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string,Item> ByZh=new Dictionary<string,Item>();
    public readonly HashSet<Item> WithPrefix=new HashSet<Item>();
    public readonly Dictionary<string,Item> ById=new Dictionary<string,Item>();
    public MarketData Market=new MarketData();
    public bool Stale {get{return DateTimeOffset.UtcNow-Market.Time>TimeSpan.FromHours(24);}}
    public static string Fmt(double x) {
        if(x>0 && x<.001)return "<0.001";
        return x.ToString(x>=100?"0.#":x>=1?"0.##":"0.###",Inv);
    }
    public static string Key(string s){
        return Regex.Replace(s.Normalize(NormalizationForm.FormKC),@"\s+","").Replace("臺","台").Replace("：",":")
            .Replace("握娜拉的圍攻","沃拉娜的圍攻").Replace("沃娜拉的圍攻","沃拉娜的圍攻")
            .Replace("握拉娜的圍攻","沃拉娜的圍攻");
    }
    static StreamReader Resource(string name){return new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name),Encoding.UTF8);}
    public Book(bool skipCache=false,bool bare=false){
        foreach(string file in new[]{"market.tsv","catalog.tsv"})
        using(var rd=Resource(file)){
            string line;
            while((line=rd.ReadLine())!=null){
                var a=line.Split('\t');
                var it=new Item{FullNames=a.Skip(4).ToArray(),Id=a[0],Name=a[1],English=a[2],Category=a[3],Code=a[2].Length==0?-1:All.Count};
                if(it.Code>=0){All.Add(it);ByName[it.English]=it;}
                Catalog.Add(it);ById.Add(it.Id,it);
                ByName[it.Id]=ByName[it.Name]=it;
                ByZh.Add(Key(it.Name),it);
            }
        }
        foreach(var it in Catalog)foreach(var text in it.FullNames){
            var key=Key(text);if(!ByZh.ContainsKey(key))ByZh.Add(key,it);
        }
        foreach(var it in Catalog){
            for(int n=1;n<=it.Name.Length-2;n++){
                Item shorter;
                if(ByZh.TryGetValue(it.Name.Substring(n),out shorter))WithPrefix.Add(shorter);
            }
        }
        if(bare)return;
        if(!skipCache)Listings.Load(this);
        using(var rd=Resource("tw.tsv"))Market=MarketData.Load(rd,this);
        if(!skipCache&&File.Exists(Cache))try{
            using(var rd=File.OpenText(Cache)){
                var copy=MarketData.Load(rd,this);if(copy.Time>Market.Time)Market=copy;
            }
        }catch(Exception){/* Never use an invalid or partial cache. */}
    }
    public Quote Get(Item it){
        if(Stale)return null;
        var q=MarketQuote(it);
        return q??Listings.Get(it,Market.Values["divine"])??RuneEstimate(it);
    }
    // Keep estimates out of the price feed, filter, and direct quote totals.
    // Each priced rune can contribute at most once. Compare in divine units
    // using the original provider's rate, independent of the display currency.
    internal Quote RuneEstimate(Item item){
        if(Stale||Market.Partial||item.Category!="符文"||!item.Name.EndsWith("符文")
            ||item.Name.Length<5||Market.Values.ContainsKey(item.Id))return null;
        string tier=item.Name.Substring(0,2);
        if(tier!="完美"&&tier!="高階"&&tier!="低階")return null;
        var samples=new List<double>();
        var cutoff=DateTimeOffset.UtcNow.AddHours(-24);
        foreach(var other in All){
            if(other.Category!="符文"||!other.Name.StartsWith(tier)||!other.Name.EndsWith("符文"))continue;
            double value;
            if(!Market.Values.TryGetValue(other.Id,out value))continue;
            PricerEntry entry;
            if(Market.Pricer.TryGetValue(other.Id,out entry)){
                if(entry.Updated<cutoff)continue;
                value=entry.Divine;
            }else value/=Market.DatabaseRate;
            if(MarketData.ValidPrice(value))samples.Add(value);
        }
        if(samples.Count<3)return null;
        samples.Sort();
        int n=samples.Count;
        double d=(samples[(n-1)/2]+samples[n/2])/2;
        return new Quote{Item=item,Source="估",Divine=d,E=d*Market.Values["divine"],SampleCount=n};
    }
    public Quote MarketQuote(Item it){
        double v;
        if(!Stale&&Market.Values.TryGetValue(it.Id,out v)){
            var q=new Quote{Item=it,E=v,Volume=Market.Volume[it.Id]};
            PricerEntry primary;
            if(Market.Pricer.TryGetValue(it.Id,out primary)){
                q.Divine=primary.Divine;
                q.Published=primary.Updated;
            }else q.Divine=v/Market.DatabaseRate;
            return q;
        }
        string parent;
        if(!Stale&&Parts.TryGetValue(it.Id,out parent)&&Market.Values.TryGetValue(parent,out v))
            return new Quote{Item=it,E=v/10.0,Source="折",Volume=0};
        return null;
    }
    public static void Write(string file,string body){
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(tmp,body,new UTF8Encoding(true));
        if(File.Exists(file))File.Replace(tmp,file,null);
        else File.Move(tmp,file);
    }
    public void Apply(MarketData m){
        m.Validate();
        if(m.Time<Market.Time)throw new InvalidDataException("台服快照早於本機版本。");
        Write(Cache,m.Save());Market=m;
    }
}
}
