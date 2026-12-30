using System;
using System.Drawing;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace LootTW {
static class Filter {
    public const string Marker="# Exile PriceCat | TW-4 | ";
    const string Previous="# LootTW | TW-3 | ";
    const string Legacy="# LootTW | TW-2 | ";
    const string Divider="# ---- LootTW original filter below ----\r\n";
    public const string Filename="LootTW-Conquerors-of-Wraeclast.filter";
    public static string GameDir {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"My Games","Path of Exile 2");}}
    public static string Target {get{return Path.Combine(GameDir,Filename);}}
    public static string DefaultSource(){
        if(!Directory.Exists(GameDir))return "";
        string config=Path.Combine(GameDir,"garena_tw_poe2_production_Config.ini");
        if(File.Exists(config)){
            foreach(string ln in File.ReadLines(config))if(ln.StartsWith("item_filter=")){
                string name=ln.Substring(12).Trim();
                if(!Regex.IsMatch(name,@"^[\w .-]+$")||name.StartsWith("LootTW-"))continue;
                foreach(string file in new[]{Path.Combine(GameDir,"OnlineFilters",name),Path.Combine(GameDir,name)})
                    if(File.Exists(file))return file;
            }
        }
        string online=Path.Combine(GameDir,"OnlineFilters");
        if(Directory.Exists(online))return Directory.GetFiles(online).OrderByDescending(f=>File.GetLastWriteTimeUtc(f)).FirstOrDefault()??"";
        return "";
    }
    static string RGB(Color c){return c.R+" "+c.G+" "+c.B+" 255";}
    static string Digest(string s){
        using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(s)));
    }
    internal static string Original(string existing){
        int end=existing.IndexOf("\r\n",StringComparison.Ordinal);
        int idx=existing.IndexOf(Divider,StringComparison.Ordinal);
        string marker=Marker;
        if(existing.StartsWith(Legacy,StringComparison.Ordinal))marker=Legacy;
        if(existing.StartsWith(Previous,StringComparison.Ordinal))marker=Previous;
        if(end<0||idx<=end||existing.Substring(0,end)!=marker+Digest(existing.Substring(end+2)))
            throw new InvalidDataException("副本已手動修改或屬於其他版本，沒有覆蓋它。");
        return existing.Substring(idx+Divider.Length);
    }
    static void Rule(StringBuilder output,Item it,Quote q,string[] body){
        string name=it.English;
        int level=0;
        if(it.Id.StartsWith("uncut-")){
            var gem=Regex.Match(name,@"^(Uncut (?:Spirit|Skill|Support) Gem) \(Level (\d+)\)$");
            if(!gem.Success)throw new InvalidDataException("寶石等級無法確認。");
            name=gem.Groups[1].Value;level=int.Parse(gem.Groups[2].Value);
        }
        output.AppendLine("Show").AppendLine("    BaseType == \""+name+"\"");
        if(level>0)output.AppendLine("    GemLevel "+level);
        foreach(string line in body)output.AppendLine("    "+line);
        output.AppendLine("    SetTextColor 255 255 255 255");
        output.AppendLine("    SetBorderColor "+RGB(q==null?Palette.Gray:q.Border));
        output.AppendLine("    SetBackgroundColor "+RGB(it.Background)).AppendLine();
    }
    // Keep sounds and visual effects from precise Show rules. Add a terminal match for
    // every priced base type, even when it was previously hidden or matched only by class.
    public static string Make(Book book,string text,out int unique){
        if(text.Contains("# LootTW |")||text.Contains(Marker)||text.IndexOf('\0')>=0||text.Length>8000000||
            !Regex.IsMatch(text,@"(?m)^[ \t]*Show\b"))throw new Exception("請選擇原本的 POE2 過濾器。");
        if(book.Stale)throw new InvalidDataException("行情已過期，請先更新。");
        string[] lines=Regex.Split(text,@"\r*\n|\r+");
        var rules=new StringBuilder();
        var final=new HashSet<string>();
        // Include neutral tags for unpriced items only if the base is in an existing filter rule.
        var supported=new HashSet<string>();
        foreach(var ln in lines){
            string clean=ln.Split('#')[0].Trim();
            if(clean.StartsWith("BaseType "))foreach(Match m in Regex.Matches(clean,@"""([^""]+)"""))supported.Add(m.Groups[1].Value);
        }
        var split=new Regex(@"^[ \t]*(Show|Hide|Minimal|Import)\b");
        var exact=new Regex(@"^BaseType\s+==\s*((?:""[^""]+""\s*)+)$");
        var actions=new Regex(@"^(SetTextColor|SetBackgroundColor|SetBorderColor|BaseType)\b");
        int i=0;
        while(i<lines.Length){
            int end=i+1;
            if(Regex.IsMatch(lines[i],@"^\s*Show(?:\s*#.*)?\s*$")){
                while(end<lines.Length&&!split.IsMatch(lines[end]))end++;
                var body=lines.Skip(i+1).Take(end-i-1).Select(a=>a.Split('#')[0].Trim()).Where(a=>a!="").ToArray();
                var bases=body.Where(a=>Regex.IsMatch(a,@"^BaseType\b")).ToArray();
                if(bases.Length==1&&!body.Contains("Continue")){
                    foreach(Match match in Regex.Matches(bases[0],@"""([^""]+)""")){
                        string name=match.Groups[1].Value;
                        bool gem=Regex.IsMatch(name,@"^Uncut (Skill|Spirit|Support) Gem$");
                        if(!gem&&!exact.IsMatch(bases[0]))continue;
                        IEnumerable<Item> items;
                        if(gem)items=book.All.Where(t=>t.English.StartsWith(name+" (Level "));
                        else{
                            Item one;
                            if(!book.ByName.TryGetValue(name,out one)||(name!=one.English&&name!=one.Name))continue;
                            items=new[]{one};
                        }
                        foreach(var it in items){
                            if(it.Code<0||final.Contains(it.Id))continue;
                            Quote q=book.MarketQuote(it);
                            if(q==null&&!supported.Contains(it.English)&&!gem)continue;
                            if(gem){
                                int level=int.Parse(it.Id.Split('-').Last());
                                if(!body.Where(l=>l.StartsWith("GemLevel ")).All(l=>Allows(l,level)))continue;
                            }
                            var keep=body.Where(l=>!actions.IsMatch(l)&&(!gem||!l.StartsWith("GemLevel "))).ToArray();
                            Rule(rules,it,q,keep);
                            if(keep.All(l=>Regex.IsMatch(l,@"^(SetFontSize|PlayAlertSound|PlayAlertSoundPositional|MinimapIcon|PlayEffect|CustomAlertSound|DisableDropSound)\b")))final.Add(it.Id);
                        }
                    }
                }
            }
            i=end;
        }
        unique=0;
        foreach(var item in book.All){
            var q=book.MarketQuote(item);
            if(q==null&&!supported.Contains(item.English)&&!item.Id.StartsWith("uncut-"))continue;
            ++unique;
            if(!final.Contains(item.Id))Rule(rules,item,q,new[]{q!=null&&q.E>=100?"SetFontSize 45":"SetFontSize 38"});
        }
        if(unique==0)throw new Exception("沒有新鮮的台服行情。");
        string bodyText=rules.AppendLine().Append(Divider).Append(text).ToString();
        return Marker+Digest(bodyText)+"\r\n"+bodyText;
    }
    static bool Allows(string line,int level){
        Match m=Regex.Match(line,@"^GemLevel\s*(==|=|>=|<=|>|<)?\s*(\d+)$");
        if(!m.Success)return false;
        int n=int.Parse(m.Groups[2].Value);
        switch(m.Groups[1].Value){
            case ">":return level>n;case "<":return level<n;case ">=":return level>=n;case "<=":return level<=n;
            default:return level==n;
        }
    }
    public static int Export(Book book,string file,string output){
        if(String.Equals(Path.GetFullPath(file),Path.GetFullPath(output),StringComparison.OrdinalIgnoreCase))throw new Exception("不能覆蓋來源檔。");
        if(File.Exists(output))Original(File.ReadAllText(output));
        int n;
        var result=Make(book,File.ReadAllText(file,new UTF8Encoding(false,true)),out n);
        Book.Write(output,result);return n;
    }
    public static bool Refresh(Book book,string output){
        if(!File.Exists(output))return false;
        string prev=File.ReadAllText(output,new UTF8Encoding(false,true));
        string original=Original(prev);int n;
        string result=Make(book,original,out n);
        if(result==prev)return false;
        if(File.ReadAllText(output)!=prev)throw new IOException("副本在更新期間被修改，已保留檔案。");
        Book.Write(output,result);return true;
    }
}
}
