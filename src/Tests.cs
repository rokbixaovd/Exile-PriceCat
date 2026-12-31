using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Net;
using System.Runtime.InteropServices;
namespace LootTW {
static class Program {
    static Bitmap TestFrame(string[] args){
        if(args.Length==3)return new Bitmap(args[1]);
        int width=Int32.Parse(args[3]);
        using(var source=new Bitmap(args[1])){
            int height=(int)Math.Round(source.Height*(double)width/source.Width);
            if(width<640||width>9000||height<360||height>5000)throw new ArgumentException("Test size");
            return new Bitmap(source,width,height);
        }
    }
    [STAThread] static void Main(string[] args){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==5&&args[0]=="--audit"){GroundAudit.Run(args);return;}
        if((args.Length==3||args.Length==4)&&args[0]=="--measure"){
            using(var img=TestFrame(args)){
                var book=new Book(true);
                book.Market.Time=DateTimeOffset.UtcNow;
                var hits=new List<Hit>();var boxes=new List<Rectangle>();
                var sw=System.Diagnostics.Stopwatch.StartNew();
                var log=new StringBuilder();
                Reader.Borders(img,book,hits,boxes);
                log.AppendLine("width "+img.Width+" height "+img.Height+" borders "+sw.ElapsedMilliseconds+"ms boxes "+boxes.Count);
                foreach(var box in boxes)log.AppendLine("frame "+box);
                foreach(var row in ExpeditionRow.Locate(img))
                    log.AppendLine("Expedition paper "+row.Paper+" name "+row.Name+" slot "+row.Slot);
                string note;
                Reader.More(img,book,hits,boxes,out note,rows=>log.AppendLine("quick "+rows.Count+" "+sw.ElapsedMilliseconds+" ms"),false,null);
                foreach(var h in hits.OrderBy(h=>h.Bounds.Y))
                    log.AppendLine((h.Expedition?"expedition ":h.ColorMatch?"id ":h.Slot.IsEmpty?"ocr ":"grid ")+h.Item.Name+" "+h.Bounds+" "+PaintLabels.Value(book,book.Get(h.Item)));
                log.AppendLine(note+" "+sw.ElapsedMilliseconds+" ms");
                log.AppendLine("Missing "+hits.Count(h=>book.Get(h.Item)==null)+
                    " / wrapped "+hits.Count(h=>!h.Second.IsEmpty));
                var ordered=hits.OrderByDescending(h=>{var q=book.Get(h.Item);return q==null?-1:q.E;}).ToList();
                using(var canvas=new Bitmap(img.Width,img.Height))
                using(var graphics=Graphics.FromImage(canvas)){
                    var inline=new List<Rectangle>();
                    var dashes=new List<Rectangle>();
                    var pending=hits.Where(h=>!h.Slot.IsEmpty).ToList();
                    int shown=PaintLabels.Render(graphics,canvas.Size,book,ordered,null,true,boxes,(hit,tag)=>{
                        if(!(hit.Slot.Contains(tag)||hit.Icon.Contains(tag))||hits.Any(b=>b.IntersectsText(tag))||inline.Any(b=>b.IntersectsWith(tag)))
                            throw new Exception("Price overlap "+hit.Item.Name);
                        pending.Remove(hit);
                        inline.Add(tag);
                        if(hit.Expedition)log.AppendLine("Expedition price "+hit.Item.Name+" "+tag);
                    },null,(hit,tag)=>{
                        if(book.Get(hit.Item)!=null||hits.Any(b=>b.IntersectsText(tag))||inline.Any(b=>b.IntersectsWith(tag))
                            ||dashes.Any(b=>b.IntersectsWith(tag))||(!hit.Slot.IsEmpty&&!hit.Slot.Contains(tag)&&!hit.Icon.Contains(tag)))
                            throw new Exception("Dash overlap "+hit.Item.Name);
                        pending.Remove(hit);
                        dashes.Add(tag);
                        log.AppendLine("Dash "+hit.Item.Name+" "+tag);
                    });
                    foreach(var h in pending)log.AppendLine("No space "+h.Item.Name+" "+h.Slot+" "+h.Icon);
                    log.AppendLine("Dashes "+dashes.Count);
                    log.AppendLine("In-cell prices "+inline.Count+" / "+hits.Count(h=>!h.Slot.IsEmpty));
                    log.AppendLine("Detected "+hits.Count+" stacks / "+hits.Select(h=>h.Item.Id).Distinct().Count()+" kinds / "+shown+" placed");
                }
                File.WriteAllText(args[2],log.ToString(),Encoding.UTF8);
            }
            return;
        }
        if(args.Length>=2&&args[0]=="--snapshot"){
            try{
                var b=new Book(true,true);
                var m=args.Length==3?Feed.FromFiles(b,args[2]):Feed.Download(b,null);
                Book.Write(Path.GetFullPath(args[1]),m.Save());
            }catch(Exception ex){File.WriteAllText(args[1]+".err",ex.ToString());Environment.ExitCode=1;}
            return;
        }
        if(args.Length>=2&&args[0]=="--test"){QA.Run(args);return;}
        if(args.Length==2&&args[0]=="--online-test"){
            var log=new StringBuilder();
            try{
                var b=new Book();
                var m=Feed.Download(b,n=>log.Append(n+" "));
                b.Apply(m);
                var saved=new Book();
                if(saved.Market.Save()!=m.Save())throw new Exception("cache reload");
                log.AppendLine("Pricer "+m.Pricer.Count+" database "+m.DatabaseCount+" 52BD "+m.Unique.Count+" "+m.Warning);
                log.AppendLine("Siege "+PaintLabels.Value(saved,saved.Get(saved.ById["voranas-siege"])));
                log.AppendLine("\nverified "+saved.Market.Values.Count+" TW quotes saved and reloaded "+saved.Market.Time.ToString("o"));
            }catch(Exception ex){log.AppendLine(ex.ToString());Environment.ExitCode=1;}
            File.WriteAllText(args[1],log.ToString());return;
        }
        bool first;
        using(var single=new System.Threading.Mutex(true,@"Local\LootTW-POE2-GroundPrices",out first)){
            if(!first){MessageBox.Show("請先關閉正在執行的舊版或其他 Exile PriceCat 視窗。","Exile PriceCat");return;}
            try{Application.Run(new MainWindow());}
            catch(Exception ex){MessageBox.Show(ex.GetBaseException().Message,"Exile PriceCat 啟動失敗");}
        }
    }
}
static class QA {
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
    static extern int WindowLong(IntPtr handle,int index);
    static void TestFloatingForms(PinBoard panel,Book book,List<string> pins){
        // Exercise real WinForms hide/show and styles outside the virtual desktop.
        var area=new Rectangle(SystemInformation.VirtualScreen.Right+100,0,1280,720);
        panel.Arrange(IntPtr.Zero,area,book,pins);
        panel.DropAt(new Point(area.Left+410,area.Top+240));
        var prior=panel.Bounds;
        for(int pass=0;pass<3;pass++){
            panel.Show();
            Check(panel.Visible&&panel.Grip.Visible&&panel.Bounds==prior&&panel.Grip.Location==prior.Location,"show board "+pass);
            Check((WindowLong(panel.Handle,-20)&0x08000020)==0x08000020,"pass-through rows");
            Check((WindowLong(panel.Grip.Handle,-20)&0x08000020)==0x08000000,"draggable nonactivating title");
            panel.Hide();
            Check(!panel.Visible&&!panel.Grip.Visible,"hidden board "+pass);
        }
        using(var overlay=new Glass()){
            var first=new List<Hit>();
            foreach(var id in new[]{"vaal","divine","exalted","alch"})
                first.Add(new Hit{Item=book.ById[id],Bounds=new Rectangle(450,170+first.Count*70,145,46)});
            var second=new List<Hit>{new Hit{Item=book.ById["divine"],Bounds=new Rectangle(640,395,145,46)}};
            var empty=new List<Rectangle>();
            var oldTime=book.Market.Time;
            try{
                book.Market.Time=DateTimeOffset.UtcNow;
                var foreground=Native.GetForegroundWindow();
                for(int i=0;i<8;i++){
                    Check(overlay.Display(area,book,first,null,empty,image=>{
                        Check(!overlay.Visible,"window displayed before the image was ready");
                        Check(image.GetPixel(0,0).A==0&&image.GetPixel(1100,700).A==0,"opaque background");
                        Check(image.GetPixel(616,193).A==255,"first tag missing");
                    })==4&&overlay.Visible,"first four tags");
                    Check((WindowLong(overlay.Handle,-20)&0x08080028)==0x08080028,"overlay window style");
                    Check(overlay.Display(area,book,second,null,empty,image=>{
                        Check(image.GetPixel(616,193).A==0&&image.GetPixel(806,418).A==255,"stale or missing tag");
                    })==1&&overlay.Visible,"new frame while visible");
                    var unpriced=new List<Hit>{new Hit{Item=book.All.First(candidate=>book.Get(candidate)==null),Bounds=second[0].Bounds}};
                    Check(overlay.Display(area,book,unpriced,null,empty)==0&&overlay.Visible&&overlay.Dashes==1,"only dash visible");
                    overlay.RefreshPrices();
                    Check(overlay.Dashes==1,"dash refreshed");
                    overlay.Dismiss();
                    overlay.RefreshPrices();
                    Check(!overlay.Visible,"hidden and discarded");
                }
                Check(foreground==Native.GetForegroundWindow(),"overlay took focus");
                foreach(var size in new[]{new Size(1920,1080),new Size(2560,1440),new Size(3840,2160)}){
                    var rect=new Rectangle(area.Location,size);
                    Check(overlay.Display(rect,book,first,null,empty,image=>{
                        Check(image.GetPixel(0,0).A==0&&image.GetPixel(size.Width-1,size.Height-1).A==0,"background "+size);
                    })==4&&overlay.Visible,"resized overlay "+size);
                    overlay.Dismiss();
                }
            }finally{book.Market.Time=oldTime;}
        }
    }
    static void TestPriceCount(Book book,StringBuilder log){
        using(var image=new Bitmap(1280,720))
        using(var g=Graphics.FromImage(image)){
            var blocked=new Rectangle(420,4,440,64);
            var hits=new List<Hit>{
                new Hit{Item=book.ById["chaos"],Bounds=new Rectangle(200,150,120,35),Slot=new Rectangle(330,150,150,35)},
                new Hit{Item=book.ById["divine"],Bounds=new Rectangle(200,210,120,35),Slot=new Rectangle(330,210,2,35)}
            };
            string text=null;Rectangle header=Rectangle.Empty;
            int shown=PaintLabels.Render(g,image.Size,book,hits,null,true,new List<Rectangle>{blocked},null,
                (msg,r)=>{text=msg;header=r;});
            Check(shown==1&&text==PaintLabels.Caption(true,1,0),"count displayed prices only");
            Check(!header.IsEmpty&&!header.IntersectsWith(blocked),"caption covers item");
        }
        log.AppendLine("Unplaceable price omitted from count, caption avoids loot OK");
    }
    static void TestUniquePrices(Book book,StringBuilder log){
        var original=book.Market;
        try{
            var data=MarketData.Load(new StringReader(original.Save()),book);
            book.Market=data;
            var now=data.Time;
            string stamp=now.ToString("o",Book.Inv);
            Func<string,string,string,string,string,string> row=(name,unit,price,exalted,time)=>
                "{\"nameTw\":\""+name+"\",\"economyType\":\"UniqueAccessories\",\"unit\":\""+unit+
                "\",\"primary\":\""+price+"\",\"exaltedValue\":\""+exalted+"\",\"volume\":\"3\",\"updatedAt\":\""+time+"\"}";
            var rows=new[]{
                row("獵首","divine","2","1600",stamp),
                row("魔血","exalted","400","400",stamp),
                row("卡蘭德之觸","divine","1","800",now.AddHours(-25).ToString("o",Book.Inv)),
                row("澤佛伊披肩","divine","1","800",stamp),
                row("薩弗林的決心","divine","1","800",stamp),
                row("薩弗林的決心","divine","2","1600",stamp),
                row("崇高石","exalted","8","8",stamp),
                row("掘地者","divine","4","400",stamp)
            };
            string html="\"economy\":{\"available\":true,\"realmIsolated\":true,\"realm\":\"tw\",\"window\":\"1h\","+
                "\"leagueGroup\":\"current\",\"leagueNameTw\":\""+data.League+"\",\"type\":\"UniqueAccessories\","+
                "\"updatedAt\":\""+stamp+"\",\"rates\":{\"exalted\":\"800\"},\"lines\":["+String.Join(",",rows)+"]}";
            Func<string,string> page=type=>html.Replace("\"type\":\"UniqueAccessories\"","\"type\":\""+type+"\"");
            UniquePrices.FillMissing(book,data,type=>page(type).Replace("\"tw\"","\"us\""));
            Check(data.Unique.Count==0&&data.Partial,"foreign realm");
            UniquePrices.FillMissing(book,data,type=>page(type).Replace(data.League,"other"));
            Check(data.Unique.Count==0,"wrong league");
            data.Warning="";
            var head=book.ByZh["獵首"];
            var belt=book.ByZh["魔血"];
            data.Values.Add(head.Id,99);
            data.Volume.Add(head.Id,0);
            data.Pricer.Add(head.Id,new PricerEntry{Divine=0.1,Updated=now});
            data.Values.Add(belt.Id,222);
            data.Volume.Add(belt.Id,25);
            UniquePrices.FillMissing(book,data,page);
            Check(data.Unique.Count==0&&book.Get(head).E==99&&book.Get(belt).E==222,"primary and database prices win");
            data.Pricer.Remove(head.Id);
            foreach(var item in new[]{head,belt}){
                data.Values.Remove(item.Id);
                data.Volume.Remove(item.Id);
            }
            UniquePrices.FillMissing(book,data,page);
            Check(data.Unique.Count==2&&book.Get(head).Provider=="52BD"&&book.Get(head).E==1600&&
                PaintLabels.Value(book,book.Get(head))=="* 2 D"&&book.Get(belt).Divine==.5&&book.Get(belt).E==400,"52BD denominations");
            var saved=MarketData.Load(new StringReader(data.Save()),book);
            book.Market=saved;
            Check(saved.Save()==data.Save()&&book.Get(head).Provider=="52BD"&&book.Get(head).Volume==3,"52BD cache");
            saved.Unique[head.Id].Updated=now.AddHours(-25);
            Check(book.Get(head)==null,"expired unique quote");
            log.AppendLine("52BD TW league, source priority, stale and duplicate rejection, conversion, cache OK");
        }finally{book.Market=original;}
    }
    static void TestRate(Book book,StringBuilder log){
        var now=DateTimeOffset.UtcNow;
        Func<Item,DateTimeOffset,string,string> row=(item,stamp,value)=>
            "{\"code\":\""+item.Id+"\",\"name\":\""+item.Name+"\",\"last_updated\":\""+
            stamp.ToString("o",Book.Inv)+"\",\"price\":{"+value+"}}";
        var rows=new List<string>{
            row(book.ById["divine"],now.AddHours(2),"\"exaltPer1\":9999"),
            row(book.ById["divine"],now.AddHours(-3),"\"exaltPer1\":300"),
            row(book.ById["divine"],now,"\"exaltPer1\":900"),
            row(book.ById["chaos"],now,"\"divinePer1\":0.1")
        };
        foreach(var item in book.All.Where(it=>it.Id!="divine"&&it.Id!="chaos").Take(32))
            rows.Add(row(item,now,"\"exaltPer1\":1"));
        var result=Pricer.Read(book,"test","["+String.Join(",",rows)+"]");
        Check(result.Values["divine"]==900&&result.Values["chaos"]==90,"conversion rate must match latest valid divine");
        log.AppendLine("Future and duplicate quotes ignored for D to E conversion OK");
    }
    static void Check(bool ok,string test){if(!ok)throw new Exception(test);}
    static void Reject(Action run,string test){try{run();}catch{return;}throw new Exception(test);}
    static void TestExpedition(Book book,StringBuilder log){
        // Change the order, position and stack sizes so row numbers cannot
        // determine the reward. Include a non-rune and an unknown recipe.
        var items=book.All.Where(item=>item.Id.StartsWith("warding-rune-of-")).Reverse().ToList();
        items.Insert(1,book.ById["carved-cunning"]);
        items.Insert(4,book.ById["rune-of-vital-flame"]);
        items.Add(items.First());
        using(var img=new Bitmap(3840,2160))
        using(var g=Graphics.FromImage(img))
        using(var font=PaintLabels.FontPx(35))
        using(var paper=new SolidBrush(Color.FromArgb(202,187,166)))
        using(var format=new StringFormat(StringFormat.GenericTypographic)){
            g.Clear(Color.FromArgb(61,54,41));
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            format.Alignment=StringAlignment.Far;
            format.LineAlignment=StringAlignment.Center;
            for(int i=0;i<=items.Count;i++){
                int y=70+95*i;
                g.FillRectangle(paper,610,y,985,80);
                for(int j=0;j<5;j++){
                    g.DrawRectangle(Pens.SaddleBrown,620+j*81,y+7,68,66);
                    g.FillEllipse(Brushes.Black,635+j*81,y+22,32,34);
                }
                var name=i<items.Count?items[i].Name:"未知保護符文";
                g.DrawString((i%2==0?"1x ":"12x ")+name,font,Brushes.Black,new PointF(1580,y+40),format);
            }
            string note;
            var hits=Reader.Find(img,book,out note).OrderBy(hit=>hit.Bounds.Y).ToList();
            Check(hits.Select(hit=>hit.Item).SequenceEqual(items)&&hits.All(hit=>hit.Expedition),
                "expedition "+String.Join(",",hits.Select(hit=>hit.Item.Name))+" "+note);
            string caption=null;
            int placed=PaintLabels.Render(g,img.Size,book,hits,null,true,null,(hit,tag)=>{
                int top=70+hits.IndexOf(hit)*95;
                Check(tag.Left>1012&&tag.Right<hit.Bounds.Left&&tag.Top>=top&&tag.Bottom<=top+80,
                    "expedition tag overlap "+hit.Item.Name);
            },(text,rect)=>caption=text);
            Check(placed==items.Count&&caption==PaintLabels.Caption(false,placed,0,true),"expedition caption or prices");
            log.AppendLine("Expedition shuffled rewards, mixed quantities, unknown row and unobstructed prices OK "+placed);
        }
    }
    static void TestExchange(Book book,StringBuilder log){
        // No game image, no previous price tags and a different column order.
        var ids=new[]{"greater-regal-orb","perfect-jewellers-orb","chaos","exalted","divine","greater-orb-of-augmentation",
            "perfect-chaos-orb","regal","alch","annul","aug","vaal"};
        using(var img=new Bitmap(2560,1440))
        using(var g=Graphics.FromImage(img))
        using(var font=PaintLabels.FontPx(24))
        using(var brush=new SolidBrush(Color.FromArgb(254,234,175))){
            g.Clear(Color.FromArgb(42,36,31));
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            for(int i=0;i<ids.Length;i++){
                int left=808+297*(i%3),top=294+63*(i/3);
                g.FillRectangle(Brushes.DarkSlateBlue,left-55,top-10,51,51);
                g.DrawString(book.ById[ids[i]].Name,font,brush,left,top);
            }
            var cells=Exchange.Locate(img);
            Check(cells.Count==ids.Length,"exchange cells "+cells.Count);
            string note;
            var hits=Reader.Find(img,book,out note);
            Check(hits.Count==ids.Length&&hits.All(h=>!h.Slot.IsEmpty)
                &&hits.Select(h=>h.Item.Id).OrderBy(x=>x).SequenceEqual(ids.OrderBy(x=>x)),
                "exchange recognition "+String.Join(",",hits.Select(h=>h.Item.Name))+" "+note);
            var tags=new List<Rectangle>();
            int shown=PaintLabels.Render(g,img.Size,book,hits,null,false,null,(hit,rect)=>{
                Check((hit.Slot.Contains(rect)||hit.Icon.Contains(rect))&&!hits.Any(k=>k.IntersectsText(rect))&&
                    !tags.Any(k=>k.IntersectsWith(rect)),"overlapping exchange price");
                tags.Add(rect);
            });
            Check(shown==ids.Length&&tags.Count==ids.Length,"exchange inline layout "+tags.Count);
            log.AppendLine("Exchange shifted grid "+shown+" / "+ids.Length+", separate quotes OK");
        }
    }
    static void TestMissingPrices(Book book,StringBuilder log){
        var saved=book.Market;
        try{
            var market=new MarketData{League="test",Time=DateTimeOffset.UtcNow,DatabaseRate=800};
            book.Market=market;market.Values["divine"]=1000;
            var target=book.ById["perfect-stone-rune"];
            var ids=new[]{"perfect-iron-rune","perfect-glacial-rune","perfect-body-rune","perfect-desert-rune","greater-ward-rune"};
            for(int i=0;i<ids.Length;i++){
                double d=new double[]{1,3,5,50,99}[i];
                market.Values[ids[i]]=d*1000;
                market.Pricer[ids[i]]=new PricerEntry{Divine=d,Updated=market.Time};
            }
            Check(book.Get(target)==null&&PaintLabels.Value(book,book.Get(target))=="—","other runes cannot price this item");
            using(var image=new Bitmap(1280,720))
            using(var g=Graphics.FromImage(image)){
                var hits=new List<Hit>{
                    new Hit{Item=target,Bounds=new Rectangle(200,150,120,35),Slot=new Rectangle(330,150,150,35)},
                    new Hit{Item=target,Bounds=new Rectangle(200,215,120,35),Slot=new Rectangle(330,215,3,35),Icon=new Rectangle(150,220,40,25)},
                    new Hit{Item=target,Expedition=true,Bounds=new Rectangle(600,280,120,35),Slot=new Rectangle(430,280,150,35)},
                    new Hit{Item=target,Bounds=new Rectangle(500,410,120,35)},
                    new Hit{Item=target,Bounds=new Rectangle(200,345,120,35),Slot=new Rectangle(330,345,2,35)}
                };
                var blocked=new Rectangle(621,410,110,35);
                var dashes=new List<Rectangle>();
                string caption=null;
                Action<Hit,Rectangle> checkDash=(hit,tag)=>{
                    Check(!hits.Any(h=>h.IntersectsText(tag))&&!dashes.Any(t=>t.IntersectsWith(tag))&&!blocked.IntersectsWith(tag),"dash overlaps item");
                    Check(hit.Slot.IsEmpty||hit.Slot.Contains(tag)||hit.Icon.Contains(tag),"dash outside own cell");
                    Check(image.GetPixel(tag.X+tag.Width/2,tag.Y+tag.Height/2).ToArgb()==Palette.Gray.ToArgb(),"dash pixel");
                    dashes.Add(tag);
                };
                int placed=PaintLabels.Render(g,image.Size,book,hits,null,true,new List<Rectangle>{blocked},null,(msg,r)=>caption=msg,checkDash);
                Check(placed==0&&dashes.Count==4&&caption==PaintLabels.Caption(true,0,4,true),"all missing batch");
                var paid=new Hit{Item=book.ById[ids[0]],Bounds=new Rectangle(200,100,120,35),Slot=hits[0].Slot};
                hits.Add(paid);market.Volume[paid.Item.Id]=0;
                g.Clear(Color.Transparent);
                dashes.Clear();
                placed=PaintLabels.Render(g,image.Size,book,hits,null,true,new List<Rectangle>{blocked},null,(msg,r)=>caption=msg,checkDash);
                Check(placed==1&&dashes.Count==3&&caption==PaintLabels.Caption(true,1,3,true),"numeric price has priority");
                market.Values["mirror"]=1450000;market.Volume["mirror"]=0;
                market.Pricer["mirror"]=new PricerEntry{Divine=1450,Updated=market.Time.AddHours(-25)};
                var mirror=new Hit{Item=book.ById["mirror"],Bounds=new Rectangle(180,500,140,22),Slot=new Rectangle(325,490,77,42)};
                Check(PaintLabels.Value(book,book.Get(mirror.Item))=="† 1450 D","older mirror");
                Check(PaintLabels.Render(g,image.Size,book,new List<Hit>{mirror},null,false,null,
                    (hit,r)=>Check(hit.Slot.Contains(r),"narrow exchange slot"))==1,"older price with age marker");
            }
            market.Values[target.Id]=800;market.Volume[target.Id]=7;
            Check(book.Get(target).Provider=="編年史","database fills missing rune");
            market.Pricer[target.Id]=new PricerEntry{Divine=7,Updated=market.Time};market.Values[target.Id]=7000;
            Check(book.Get(target).Provider=="PoE Pricer TW"&&book.Get(target).Divine==7,"direct replaces missing rune");
            market.Time=market.Time.AddHours(-25);
            Check(book.Get(target)==null,"expired feed");
            log.AppendLine("Missing rune, exchange and icon, expedition, crowded ground, price priority and stale cutoff OK");
        }finally{book.Market=saved;}
    }
    static void TestWrapped(Book book,StringBuilder log){
        var list=book.All.Where(x=>x.Category=="符文"&&x.Name.Length>=10).Reverse().ToArray();
        using(var img=new Bitmap(3840,2160))
        using(var g=Graphics.FromImage(img))
        using(var f=PaintLabels.FontPx(35))
        using(var brush=new SolidBrush(Color.FromArgb(254,234,175))){
            g.Clear(Color.FromArgb(42,36,31));
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            for(int i=0;i<list.Length;i++){
                string name=list[i].Name;
                int left=860+445*(i%3),top=540+95*(i/3);
                for(int k=0;k<name.Length;k++){
                    var dest=new Rectangle(left+k%9*35,top+51*(k/9),35,35);
                    PaintLabels.Write(g,name[k].ToString(),f,brush.Color,dest);
                }
            }
            var cells=Exchange.Locate(img);
            Check(cells.Count(c=>c.Wrapped)==list.Length,"wrapped cells "+cells.Count(c=>c.Wrapped));
            string note;
            var hits=Reader.Find(img,book,out note);
            Check(hits.Count==list.Length&&list.All(item=>hits.Any(h=>h.Item==item)),
                "missing wrapped "+String.Join(",",list.Where(item=>!hits.Any(h=>h.Item==item)).Select(x=>x.Name))+" "+note);
            var tags=new List<Rectangle>();
            var placed=PaintLabels.Render(g,img.Size,book,hits,null,false,null,(hit,tag)=>{
                Check(hit.Slot.Contains(tag)&&!hits.Any(h=>h.IntersectsText(tag))&&!tags.Any(t=>t.IntersectsWith(tag)),"wrapped overlap");
                tags.Add(tag);
            });
            Check(placed==hits.Count(h=>book.Get(h.Item)!=null),"missing tag");
            log.AppendLine("Two-line names without prior overlay "+hits.Count+" / "+list.Length+" and non-overlap OK");
        }
    }
    internal static void Run(string[] args){
        string dir=Path.GetFullPath(args[1]);Directory.CreateDirectory(dir);
        var log=new StringBuilder();
        try{
            var book=new Book(true);
            var data=book.Market;
            var now=DateTimeOffset.UtcNow;
            log.AppendLine("TW "+data.Values.Count+" / "+book.All.Count+"  extra "+data.Supplement.Count+"  "+data.Time.ToString("o"));
            // Keep offline fixtures usable after the embedded snapshot expires.
            // A separate case below explicitly exercises a 25-hour-old snapshot.
            data.Time=now;
            Check(book.All.Select(i=>i.Background.ToArgb()).Distinct().Count()==book.All.Count,"color collision");
            foreach(var it in book.Catalog)Check(Reader.Identify(book,it.Name)==it,"parse "+it.Name);
            Check(Reader.Identify(book,"仁 指揮官劍").Name=="仁","full unique");
            log.AppendLine("Dictionary "+book.Catalog.Count+" / "+book.All.Count+" coded. "+book.Catalog.Sum(i=>i.FullNames.Length)+" full unique text aliases");
            Check(Reader.Identify(book,"未切割的技能寶石 (20)").Id=="uncut-skill-gem-20","gem");
            Check(Reader.Identify(book,"3 x 完美崇高石").Id=="perfect-exalted-orb","stack");
            Check(book.Get(Reader.Identify(book,"未切割的技能寶石"))==null,"ambiguous");
            var siege=Reader.Identify(book,"握娜拉的圍攻");
            Check(siege.Id=="voranas-siege"&&Reader.Identify(book,"沃拉娜的圍攻")==siege,"Siege TW");
            var edge=new InputEdges();
            Check(!edge.Pressed(true)&&!edge.Pressed(false)&&edge.Pressed(true)&&!edge.Pressed(true),"hold");
            edge.Reset();
            Check(!edge.Pressed(false)&&edge.Pressed(true),"focus");
            Check(Hotkey.FromSettings(new[]{"1","0","1","divine","1","1"})==Keys.Menu,"Alt only after upgrade");
            Check(Hotkey.Valid(Keys.Control|Keys.F7)&&Hotkey.Matches(Keys.Control|Keys.F7,Keys.Control)
                &&!Hotkey.Matches(Keys.Control|Keys.F7,Keys.None)&&!Hotkey.Valid(Keys.LButton),"custom keys");
            var request=new PendingRead();
            request.Begin(450000);
            int first=request.Round;
            request.Begin(450030);
            int second=request.Round;
            Check(!request.Current(first)&&request.Current(second)&&!request.Consume(450160),"replace pending");
            Check(request.Consume(450175)&&!request.Consume(450190),"one read");
            request.Cancel();
            Check(!request.Current(second)&&!request.Active,"reject late OCR");
            request.Begin(455000);request.Cancel();
            Check(!request.Consume(455180),"dismiss before capture");
            request.Begin(460000);
            Check(!request.Consume(462000)&&!request.Active,"expired press");
            var watch=new LookupInput();
            Func<Keys,bool,Keys,LookupAction> keyEdge=(k,down,bind)=>watch.Decode(
                new LookupInput.Packet{Type=1,VKey=(ushort)k,KeyFlags=(ushort)(down?0:1)},bind);
            Check(keyEdge(Keys.LMenu,true,Keys.Menu)==LookupAction.Refresh&&
                keyEdge(Keys.Menu,true,Keys.Menu)==LookupAction.None&&
                keyEdge(Keys.Menu,false,Keys.Menu)==LookupAction.None&&
                keyEdge(Keys.RMenu,true,Keys.Menu)==LookupAction.Refresh,"Alt, repeat, release, refresh");
            Check(keyEdge(Keys.W,true,Keys.Menu)==LookupAction.Dismiss&&
                keyEdge(Keys.W,true,Keys.Menu)==LookupAction.None&&
                keyEdge(Keys.W,false,Keys.Menu)==LookupAction.None,"new movement press only");
            watch.Stop();
            Keys combo=Keys.Control|Keys.F8;
            Check(keyEdge(Keys.ControlKey,true,combo)==LookupAction.Dismiss&&
                keyEdge(Keys.F8,true,combo)==LookupAction.Refresh&&
                keyEdge(Keys.ControlKey,false,combo)==LookupAction.None&&
                keyEdge(Keys.F8,false,combo)==LookupAction.None&&
                keyEdge(Keys.F8,true,combo)==LookupAction.Dismiss,"modifier matching");
            foreach(int flag in new[]{1,4,16,64,256,1024,2048})
                Check(watch.Decode(new LookupInput.Packet{Buttons=(ushort)flag},Keys.Menu)==LookupAction.Dismiss,"button "+flag);
            foreach(int flag in new[]{0,2,8,32,128,512})
                Check(watch.Decode(new LookupInput.Packet{Buttons=(ushort)flag},Keys.Menu)==LookupAction.None,"motion / release "+flag);
            log.AppendLine("Single capture, re-press, cancellation before/during OCR, Alt, Ctrl+F8, mouse L/R/M/X1/X2 and wheels OK");
            using(var panel=new PinBoard()){
                var pinItems=new List<string>{"divine","chaos","greater-exalted-orb","perfect-exalted-orb","perfect-chaos-orb","annul","vaal","perfect-stone-rune"};
                int writes=0;panel.PositionChanged+=()=>writes++;
                var game=new Rectangle(70,50,3840,2160);
                panel.Arrange(IntPtr.Zero,game,book,pinItems);
                var original=panel.Bounds;
                panel.DropAt(new Point(2600,1160));
                panel.Arrange(IntPtr.Zero,game,book,pinItems);
                Check(panel.Left==2600&&panel.Top==1160&&panel.Grip.Location==panel.Location&&writes==1,"position survives pulse");
                var saved=panel.SavedPosition;
                panel.ResetLocation();
                Check(panel.Bounds==original&&writes==2,"double click reset");
                panel.Restore(new[]{"","","","","","","",saved});
                var small=new Rectangle(-1920,0,1920,1080);
                panel.Arrange(IntPtr.Zero,small,book,pinItems);
                double expectedX=small.Left+2530.0*(small.Width-panel.Width)/(game.Width-original.Width);
                double expectedY=small.Top+1110.0*(small.Height-panel.Height)/(game.Height-original.Height);
                Check(small.Contains(panel.Bounds)&&Math.Abs(panel.Left-expectedX)<1&&Math.Abs(panel.Top-expectedY)<1,
                    "relative placement "+panel.Bounds+" vs "+expectedX+","+expectedY);
                panel.DropAt(new Point(Int32.MaxValue,Int32.MaxValue));
                Check(panel.Bottom==small.Bottom&&panel.Right==small.Right,"lower clamp");
                panel.DropAt(new Point(-5000,-4000));
                Check(panel.Location==small.Location,"upper clamp");
                panel.Restore(new[]{"","","","","","","","-3,99999999999"});
                panel.Arrange(IntPtr.Zero,game,book,pinItems);
                Check(panel.Bounds==original,"invalid placement");
                using(var shot=new Bitmap(panel.Width,panel.Height)){
                    panel.DrawToBitmap(shot,panel.ClientRectangle);
                    panel.Grip.DrawToBitmap(shot,panel.Grip.ClientRectangle);
                    shot.Save(Path.Combine(dir,"PinBoard.png"),ImageFormat.Png);
                }
                TestFloatingForms(panel,book,pinItems);
            }
            log.AppendLine("Board and overlay OK. Layered window: 8 show/update/hide cycles, no activation, transparent background, 4 -> 1 tags, 1080p/1440p/4K OK");
            Check(Native.IsGameName("PathOfExileSteam","Path of Exile 2")&&!Native.IsGameName("chrome","Path of Exile 2"),"foreground");
            Check(MainWindow.Next(now.AddMinutes(-50),now)==now.AddMinutes(10)&&MainWindow.Next(now.AddMinutes(-61),now)==now,"schedule");
            var copy=MarketData.Load(new StringReader(data.Save()),book);
            Check(copy.Values.Count==data.Values.Count&&copy.Values["divine"]==data.Values["divine"],"cache");
            Reject(()=>MarketData.Load(new StringReader("Global\nexalted\t1"),book),"foreign cache");
            Reject(()=>MarketData.Load(new StringReader(data.Save().Substring(0,125)),book),"incomplete cache");
            copy.Time=now.AddHours(-25);book.Market=copy;
            Check(book.Get(book.ById["divine"])==null,"stale");
            copy.Time=now;book.Market=copy;
            var askPath=Path.Combine(dir,"asks-test.tsv");
            var a=new Listings(askPath);
            a.Save(siege,2.5,"D",now);
            var reload=new Listings(askPath);reload.Load(book);
            Check(reload.FreshCount==1&&reload.Get(siege,700).E==1750&&reload.Get(siege,700).Mark=="掛","ask roundtrip");
            a.Save(siege,1,"E",now.AddHours(-25));reload=new Listings(askPath);reload.Load(book);
            Check(reload.Get(siege,700)==null,"expired ask");
            Check(book.Market.Pricer.ContainsKey("voranas-siege")&&book.Get(siege).Provider=="PoE Pricer TW","gem price");
            Check(!PaintLabels.Value(book,book.Get(siege)).Contains("台"),"no price prefix");
            Check(PaintLabels.Value(book,null)=="—","empty price");
            log.AppendLine("Pricer "+data.Pricer.Count+" / database "+(data.Values.Count-data.Pricer.Count)+" Siege "+PaintLabels.Value(book,book.Get(siege)));
            Reject(()=>Pricer.League("{\"gameVersion\":\"poe1\",\"league\":\"test\",\"ready\":true}"),"reject POE1");
            var primary=MarketData.Load(new StringReader(data.Save()),book);
            var database=MarketData.Load(new StringReader(data.Save()),book);
            foreach(string id in database.Values.Keys.ToArray())database.Volume[id]=18;
            database.Pricer.Clear();
            database.DatabaseRate=database.Values["divine"]=799;
            database.Values["voranas-siege"]=10;
            primary.Pricer.Remove("vaal");primary.Volume.Remove("vaal");primary.Values.Remove("vaal");
            database.Values["vaal"]=1598;
            primary.Pricer.Remove("chaos");primary.Volume.Remove("chaos");primary.Values.Remove("chaos");
            book.Market=Pricer.FillMissing(primary,database);
            Check(book.Get(book.ById["chaos"]).Provider=="編年史","missing currency");
            Check(book.Get(siege).E==data.Values["voranas-siege"]&&book.Get(siege).Provider=="PoE Pricer TW","priority");
            Check(book.Get(book.ById["vaal"]).Provider=="編年史"&&PaintLabels.Value(book,book.Get(book.ById["vaal"]))=="2 D","fallback local rate");
            book.Market=copy;
            log.AppendLine("Overlap priority, fallback with separate exchange rates and currency labels OK");
            Check(book.Get(book.ById["regal-shard"]).E==copy.Values["regal"]/10,"shard");
            copy.Values["regal-shard"]=3;copy.Volume["regal-shard"]=100;
            Check(book.Get(book.ById["regal-shard"]).E==3,"official priority");
            copy.Values.Remove("regal-shard");copy.Volume.Remove("regal-shard");
            log.AppendLine("Siege name, 24h personal listing, shard math and priority OK");
            string example="<h5>TW Realm Economy Currency /1</h5>24h Value 24h volume traded<tbody><tr><td><a href=\"Economy_annul\">無效石</a></td><td>1 <a href=\"Economy_divine\">D</a> 4 <a href=\"Economy_annul\">x</a></td><td></td><td>10</td></tr></tbody>";
            Check(Feed.Read("Currency",example).Single().Ratio==.25,"inverse");
            Reject(()=>Feed.Read("Currency",example.Replace("TW Realm","US Realm")),"US blocked");
            Reject(()=>Feed.Read("Currency",example.Replace("/1","/2")),"truncation blocked");
            Reject(()=>Feed.Read("Currency",example.Replace("4 <a","0 <a")),"divide by zero");
            log.AppendLine("Cache / scheduling / stale suppression / TW only / malformed and incomplete pages OK");
            using(var blank=new Bitmap(500,300))
            using(var buffer=Graphics.FromImage(blank)){
                var unknown=Reader.Identify(book,"保衛之盔");
                if(unknown==null)unknown=book.Catalog.First(item=>item.Category=="護甲"&&book.Get(item)==null);
                var drops=new List<Hit>{new Hit{Item=unknown,Bounds=new Rectangle(20,60,135,34)}};
                Rectangle dash=Rectangle.Empty;
                Check(PaintLabels.Render(buffer,blank.Size,book,drops,null,false,onDash:(hit,r)=>dash=r)==0&&
                    !dash.IsEmpty&&!dash.IntersectsWith(drops[0].Bounds),"unpriced overlay");
                drops.Add(new Hit{Item=siege,Bounds=new Rectangle(20,140,135,34)});
                Check(PaintLabels.Render(buffer,blank.Size,book,drops,null,false)==1,"only priced overlay");
                log.AppendLine("Unpriced armour shows a dash and counts as zero prices OK");
            }
            TestMissingPrices(book,log);
            TestRate(book,log);
            TestUniquePrices(book,log);
            TestPriceCount(book,log);
            TestWrapped(book,log);
            TestExpedition(book,log);
            TestExchange(book,log);
            var lower=book.ById["aug"];
            Check(Reader.ClippedBase(book,lower,.54,.43)&&!Reader.ClippedBase(book,lower,.06,.88),"unconfirmed lower tier");
            Check(Reader.ClippedBase(book,book.ByZh["遠見符文"],.32,.64),"unconfirmed rune tier");
            Check(Reader.TieredCurrency(book,"完美變石")==book.ById["perfect-orb-of-transmutation"]
                &&Reader.TieredCurrency(book,"30x高階增石")==book.ById["greater-orb-of-augmentation"]
                &&Reader.TieredCurrency(book,"完美石")==null&&Reader.TieredCurrency(book,"增幅石")==null,"incomplete tier");
            using(var img=new Bitmap(1920,1080,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(img)){
                var labels=new List<Rectangle>();
                g.Clear(Color.FromArgb(24,33,46));
                for(int y=0;y<8;y++)for(int x=0;x<4;x++){
                    var r=new Rectangle(500+x*200,250+y*48,195,47);
                    labels.Add(r);
                    using(var fill=new SolidBrush(Color.FromArgb(148,23,95)))g.FillRectangle(fill,r);
                    using(var gradient=new System.Drawing.Drawing2D.LinearGradientBrush(r,Color.White,Color.FromArgb(234,221,237),0f))
                    using(var outline=new Pen(gradient,1))g.DrawRectangle(outline,r);
                    if((x+y)%2==0)g.FillRectangle(Brushes.DarkGreen,r.Right-82,r.Top-1,91,14);
                }
                var boxes=new List<Rectangle>();
                Reader.Borders(img,book,new List<Hit>(),boxes);
                int seen=labels.Count(r=>boxes.Any(b=>Rectangle.Intersect(b,r).Width>180&&Rectangle.Intersect(b,r).Height>43));
                Check(seen==labels.Count,"gradient or obstructed borders "+seen);
                log.AppendLine("Gradient frames, half partly covered: "+seen+" / "+labels.Count);
                var protectedBox=new Rectangle(712,496,200,64);
                var drops=new List<Hit>{new Hit{Item=siege,Bounds=new Rectangle(500,498,198,48)}};
                g.Clear(Color.Black);
                Check(PaintLabels.Render(g,img.Size,book,drops,null,false,new List<Rectangle>{protectedBox})==1,"reserve unread frame");
                for(int y=protectedBox.Y;y<protectedBox.Bottom;y++)for(int x=protectedBox.X;x<protectedBox.Right;x++)
                    Check(img.GetPixel(x,y).ToArgb()==Color.Black.ToArgb(),"painted over candidate");
            }
            var priced=book.All.ToList();
            int matched=0;
            for(int k=0;k<priced.Count;k+=48){
                var batch=priced.Skip(k).Take(48).ToList();
                using(var img=new Bitmap(3840,2160,PixelFormat.Format32bppArgb)){
                    using(var g=Graphics.FromImage(img))
                    using(var f=PaintLabels.FontPx(32,true)){
                        g.Clear(Color.FromArgb(21,26,34));
                        for(int j=0;j<batch.Count;j++){
                            var it=batch[j];int x=(j%4)*950+45,y=(j/4)*177+35;
                            var rect=new Rectangle(x,y,Math.Min(850,(int)g.MeasureString(it.Name,f).Width+46),66);
                            using(var bg=new SolidBrush(it.Background))g.FillRectangle(bg,rect);
                            using(var pen=new Pen(book.Get(it)==null?Palette.Gray:book.Get(it).Border,3))g.DrawRectangle(pen,rect);
                            PaintLabels.Write(g,it.Name,f,Color.White,rect);
                        }
                    }
                    string note;
                    var found=Reader.Find(img,book,out note);
                    if(found.Count!=batch.Count||found.Any(h=>!h.ColorMatch)||!batch.All(it=>found.Any(h=>h.Item.Id==it.Id))){
                        log.AppendLine("Missed "+String.Join(",",batch.Where(it=>!found.Any(h=>h.Item==it&&h.ColorMatch)).Select(it=>it.Id))+" count "+found.Count+" extra "+String.Join(",",found.Where(h=>!batch.Contains(h.Item)).Select(h=>h.Item.Id)));
                        log.AppendLine(String.Join(" | ",found.Where(h=>found.Count(k2=>k2.Item==h.Item)>1).Select(h=>h.Item.Id+" "+h.Bounds+" "+h.ColorMatch)));
                        img.Save(Path.Combine(dir,"miss.png"),ImageFormat.Png);
                    }
                    Check(found.Count==batch.Count&&found.All(h=>h.ColorMatch)&&batch.All(it=>found.Any(h=>h.Item.Id==it.Id)),"4K batch "+k);
                    matched+=found.Count;
                }
            }
            log.AppendLine("4K synthetic complete color ID pass "+matched+"/"+priced.Count);
            if(args.Length>=3){
                string orig=File.ReadAllText(args[2]);
                string target=Path.Combine(dir,Filter.Filename);
                int n;
                var generated=Filter.Make(book,orig,out n);
                Check(n>=book.All.Count(t=>data.Values.ContainsKey(t.Id))&&generated.EndsWith(orig,StringComparison.Ordinal),"tail");
                if(orig.Contains("\"Vorana's Siege\""))Check(generated.Contains("BaseType == \"Vorana's Siege\"\r\n"),"Vorana filter");
                Check(generated.Contains("BaseType == \"Uncut Skill Gem\"\r\n    GemLevel 20\r\n"),"level 20");
                foreach(var it in book.All.Where(t=>data.Values.ContainsKey(t.Id))){
                    Color bg=it.Background;
                    Check(generated.Contains("SetBackgroundColor "+bg.R+" "+bg.G+" "+bg.B+" 255"),"missing "+it.Id);
                }
                Book.Write(target,generated);
                Check(!Filter.Refresh(book,target),"idempotent filter");
                var legacy=Path.Combine(dir,"old-tw.filter");
                Book.Write(legacy,generated.Replace(Filter.Marker,"# LootTW | TW-2 | "));
                Check(Filter.Refresh(book,legacy)&&File.ReadAllText(legacy)==generated,"2.0 filter upgrade");
                if(args.Length>4){
                    var prior=Path.Combine(dir,"migration.filter");
                    string existing=File.ReadAllText(args[4]);
                    string previousSource=Filter.Original(existing);
                    Book.Write(prior,existing);
                    // A subscription can update while the installed copy still
                    // contains an earlier revision. Recolor its own rules only.
                    int previousCount;
                    var expected=Filter.Make(book,previousSource,out previousCount);
                    Filter.Refresh(book,prior);
                    Check(File.ReadAllText(prior)==expected&&Filter.Original(expected)==previousSource&&!Filter.Refresh(book,prior),
                        "existing filter migration");
                    log.AppendLine("Installed copy retains its own source, subscription "+(previousSource==orig?"unchanged":"differs"));
                }
                double prev=copy.Values["divine"];copy.Values["divine"]=1500;
                Check(Filter.Refresh(book,target)==(prev<1000),"price tier change");
                copy.Values["divine"]=prev;Filter.Refresh(book,target);
                Check(File.ReadAllText(target)==generated,"roundtrip");
                var edited=Path.Combine(dir,"changed.txt");
                Book.Write(edited,generated+"# manual change");
                Reject(()=>Filter.Refresh(book,edited),"edited copy");
                log.AppendLine("Filter "+n+" codes, "+generated.Length+" chars. Recolor, original preserved, modified copy skipped OK.");
            }
            foreach(int width in new[]{1920,3840})foreach(bool encoded in new[]{true,false})
                using(var img=PaintLabels.Pattern(book,encoded,width,width*9/16)){
                    string msg;
                    var hits=Reader.Find(img,book,out msg,null,true);
                    log.AppendLine(width+" tagged "+encoded+" / "+hits.Count+"  "+msg+" "+String.Join(",",hits.Select(h=>h.Item.Name)));
                    Check(hits.Select(i=>i.Item.Id).OrderBy(i=>i).SequenceEqual(new[]{"chaos","divine","exalted","greater-exalted-orb","perfect-exalted-orb","regal-shard","vaal","voranas-siege"}),"eight labels");
                    if(encoded)Check(hits.All(h=>h.ColorMatch),"border");
                    if(encoded&&width==1920){
                        using(var g=Graphics.FromImage(img))PaintLabels.Render(g,img.Size,book,hits,"Exile PriceCat    /    每件參考價    ·    E 崇高石    D 神聖石",true);
                        img.Save(Path.Combine(dir,"preview.png"),ImageFormat.Png);
                    }
                }
            using(var img=new Bitmap(1920,1080,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(img))
            using(var font=PaintLabels.FontPx(23,true))
            using(var outline=new Pen(Palette.Gray,2)){
                g.Clear(Color.FromArgb(24,33,46));
                for(int y=0;y<12;y++)for(int x=0;x<6;x++){
                    var item=(x+y)%2==0?siege:book.ById["regal-shard"];
                    var r=new Rectangle(420+x*180,200+y*49,174,44);
                    using(var fill=new SolidBrush(item.Background))g.FillRectangle(fill,r);
                    g.DrawRectangle(outline,r);PaintLabels.Write(g,item.Name,font,Color.White,r);
                }
                var list=new List<Hit>();Reader.Borders(img,book,list,new List<Rectangle>());
                Check(list.Count==72,"dense color count "+list.Count);
                var placed=PaintLabels.Render(g,img.Size,book,list,null,false);
                log.AppendLine("Dense 72 coded, "+placed+" drawn / 72 including named overflow");
                Check(placed==72,"lost dense labels");
                img.Save(Path.Combine(dir,"dense.png"),ImageFormat.Png);
                g.Clear(Color.FromArgb(24,33,46));
                using(var fill=new SolidBrush(siege.Background))for(int x=0;x<3;x++){
                    var r=new Rectangle(660+x*180,500,180,44);g.FillRectangle(fill,r);
                    g.DrawRectangle(outline,r);PaintLabels.Write(g,siege.Name,font,Color.White,r);
                }
                list.Clear();Reader.Borders(img,book,list,new List<Rectangle>());
                Check(list.Count==3,"touching horizontal labels "+list.Count);
                g.Clear(Color.FromArgb(24,33,46));
                var bg=siege.Background;
                using(var fill=new SolidBrush(Color.FromArgb(bg.R-2,bg.G+2,bg.B-1)))
                using(var pen=new Pen(Color.FromArgb(Palette.Gray.R+1,Palette.Gray.G+2,Palette.Gray.B-1),2))
                for(int y=0;y<3;y++){
                    var r=new Rectangle(660,500+44*y,180,44);
                    g.FillRectangle(fill,r);g.DrawRectangle(pen,r);PaintLabels.Write(g,siege.Name,font,Color.White,r);
                }
                list.Clear();Reader.Borders(img,book,list,new List<Rectangle>());
                Check(list.Count==3&&list.All(h=>h.Item==siege),"touching vertical labels and RGB tolerance "+list.Count);
                log.AppendLine("Touching horizontal and vertical, RGB rounding OK");
            }
            using(var img=new Bitmap(1920,1080,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(img))
            using(var f=PaintLabels.FontPx(26,true))
            using(var p=new Pen(Color.BurlyWood,2)){
                g.Clear(Color.FromArgb(24,33,46));
                for(int i=0;i<65;i++){
                    var r=new Rectangle(70+i%5*360,35+i/5*78,195,48);
                    g.FillRectangle(Brushes.Black,r);g.DrawRectangle(p,r);
                    PaintLabels.Write(g,"神聖石",f,Color.White,r);
                }
                string note;
                var found=Reader.Find(img,book,out note);
                var boxes=new List<Rectangle>();Reader.Borders(img,book,new List<Hit>(),boxes);
                log.AppendLine("OCR 65 labels across batches: "+found.Count+" boxes="+boxes.Count+" "+note);
                if(found.Count<65)log.AppendLine("unmatched "+String.Join(",",boxes.Where(r=>!found.Any(hit=>r.IntersectsWith(hit.Bounds)))));
                Check(found.Count==65,"more than 60");
            }
            using(var img=PaintLabels.Pattern(book,true,1920,1080)){
                using(var g=Graphics.FromImage(img))using(var f=PaintLabels.FontPx(32,true)){
                    PaintLabels.Write(g,"神聖石",f,Color.White,new Rectangle(805,480,255,64));
                }
                string note;var hits=Reader.Find(img,book,out note,fast=>{});
                Check(hits.Count==9&&hits.Count(x=>!x.ColorMatch&&x.Item.Id=="divine")==1,"mixed "+hits.Count);
                log.AppendLine("Mixed coded and borderless same-name drops OK");
            }
            if(args.Length>3)using(var town=new Bitmap(args[3])){
                string msg;Check(Reader.Find(town,book,out msg,null,true).Count==0,"town");
                log.AppendLine("Town false positives 0");
            }
            if(args.Length>5){
                using(var previous=new MainWindow(true,File.ReadAllLines(args[5]))){
                    previous.TestLegacy(File.ReadAllLines(args[5]));log.AppendLine("Legacy actions and pin preferences OK");
                }
            }
            foreach(float scale in new[]{1f,1.25f,1.5f,1.75f,2f,2.25f}){
                using(var notice=new SourceWindow(scale)){
                    notice.CreateControl();
                    foreach(Control control in notice.Controls){
                        Check(notice.ClientRectangle.Contains(control.Bounds),"notice outside window "+scale);
                        Check(control.PreferredSize.Width<=control.Width&&control.PreferredSize.Height<=control.Height,
                            "notice clipped "+scale+" "+control.Text+" "+control.PreferredSize+" "+control.Size);
                    }
                }
                using(var test=new MainWindow(true,null,scale)){
                    test.CreateControl();
                    test.TestHeader();
                    if(scale==2f){
                        using(var header=new Bitmap(test.ClientSize.Width,142)){
                            using(var g=Graphics.FromImage(header))g.Clear(test.BackColor);
                            foreach(Control c in test.Controls)
                                if(c.Bottom<=header.Height)c.DrawToBitmap(header,c.Bounds);
                            header.Save(Path.Combine(dir,"Header200.png"),ImageFormat.Png);
                        }
                    }
                }
            }
            log.AppendLine("League and realm header 100%, 125%, 150%, 175%, 200%, 225% OK");
            foreach(var form in new Window[]{new MainWindow(true),new ChooseKey(Keys.Menu),new SourceWindow()})
            using(form){
                form.CreateControl();
                if(form is MainWindow)((MainWindow)form).TestRows();
                if(form is ChooseKey){
                    var keyDialog=(ChooseKey)form;
                    var msg=Message.Create(form.Handle,0x100,(IntPtr)Keys.F8,IntPtr.Zero);
                    // PreProcessMessage reads live modifiers even for a synthetic key.
                    Keys expected=Keys.F8|Control.ModifierKeys;
                    keyDialog.PreProcessMessage(ref msg);
                    Check(keyDialog.Binding==expected,"capture function key "+keyDialog.Binding+" vs "+expected);
                }
                log.AppendLine(form.Text+" UI OK");
                using(var img=new Bitmap(form.Width,form.Height)){
                    form.DrawToBitmap(img,new Rectangle(Point.Empty,form.Size));
                    var off=form.PointToScreen(Point.Empty);
                    foreach(Control c in form.Controls){
                        var id=c.Handle;var r=c.Bounds;r.Offset(off.X-form.Left,off.Y-form.Top);c.DrawToBitmap(img,r);
                    }
                    using(var thumb=new Bitmap(img,920,(int)(img.Height*920.0/img.Width)))
                        thumb.Save(Path.Combine(dir,form.GetType().Name+".png"),ImageFormat.Png);
                }
            }
            log.AppendLine("OK");
        }catch(Exception ex){log.AppendLine(ex.ToString());Environment.ExitCode=1;}
        finally{File.WriteAllText(Path.Combine(dir,"result.txt"),log.ToString(),new UTF8Encoding(true));}
    }
}
}
