using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text;
namespace LootTW {
// No in-game resources. Exercise real frame detection and Chinese OCR with
// ordinary gradient labels instead of filter item codes.
static class GroundAudit {
    public static void Run(string[] args){
        var book=new Book(true);
        book.Market.Time=DateTimeOffset.UtcNow;
        int height=int.Parse(args[2]),width=height*16/9;
        string mode=args[3];
        double scale=height/2160.0;
        var entries=book.Catalog.Where(it=>args[4]=="all"||args[4]=="short"&&it.Name.Length<=2||args[4]=="idols"&&it.Name.EndsWith("魔偶")||
            args[4]=="market"&&(it.Code>=0||book.Get(it)!=null)).ToList();
        using(var output=new StreamWriter(args[1],false,new UTF8Encoding(true))){
            output.AutoFlush=true;
            output.WriteLine("Name\tCategory\tExpected\tRead\tRegion\tResult\tId\tProvider");
            int correct=0,wrong=0,miss=0,priced=0,tagged=0,extra=0,dashes=0;
            for(int k=0;k<entries.Count;k+=48){
                var batch=entries.Skip(k).Take(48).ToList();
                var expected=new List<Rectangle>();
                using(var image=new Bitmap(width,height,PixelFormat.Format32bppArgb)){
                    using(var g=Graphics.FromImage(image))
                    using(var font=PaintLabels.FontPx((float)(41*scale))){
                        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                        g.Clear(Color.FromArgb(28,31,38));
                        for(int i=0;i<batch.Count;i++){
                            var name=batch[i].Name;
                            int w=(int)Math.Round(g.MeasureString(name,font,2000,StringFormat.GenericTypographic).Width+18*scale);
                            int h=(int)Math.Round(77*scale);
                            int x=(int)((i%4+.5)*width/4-w/2),y=(int)((i/4+.5)*height/12-h/2);
                            var r=new Rectangle(x,y,w,h);expected.Add(r);
                            Color bg=Color.FromArgb(216,201,36),fg=Color.FromArgb(246,246,246);
                            if(mode=="mixed"){
                                switch((i+k)%6){
                                    case 1:bg=Color.FromArgb(178,70,184);break;
                                    case 2:bg=Color.FromArgb(18,157,185);break;
                                    case 3:bg=Color.FromArgb(205,43,82);break;
                                    case 4:bg=Color.FromArgb(234,249,240);fg=Color.FromArgb(28,24,26);break;
                                    case 5:bg=Color.FromArgb(247,139,39);break;
                                }
                            }
                            using(var fill=new LinearGradientBrush(r,bg,Color.FromArgb(bg.R-15,bg.G>22?bg.G-20:bg.G,bg.B+10),0f))
                            using(var edge=new LinearGradientBrush(r,Color.White,Color.FromArgb(229,230,232),0f))
                            using(var pen=new Pen(edge,1)){
                                g.FillRectangle(fill,r);g.DrawRectangle(pen,r);
                                using(var brush=new SolidBrush(fg))
                                using(var fmt=new StringFormat(StringFormat.GenericTypographic)){
                                    fmt.Alignment=StringAlignment.Center;fmt.LineAlignment=StringAlignment.Center;
                                    g.DrawString(name,font,brush,new PointF(r.X+r.Width/2f,r.Y+r.Height/2f),fmt);
                                }
                            }
                        }
                    }
                    var boxes=new List<Rectangle>();
                    var hits=new List<Hit>();
                    Reader.Borders(image,book,hits,boxes);
                    string note;
                    Reader.More(image,book,hits,boxes,out note,null,false,null);
                    if(!String.IsNullOrEmpty(note))throw new Exception(note);
                    for(int i=0;i<batch.Count;i++){
                        var target=expected[i];
                        var it=batch[i];
                        var q=book.Get(it);
                        var seen=hits.Where(h=>target.Contains(h.Bounds.Left+h.Bounds.Width/2,h.Bounds.Top+h.Bounds.Height/2)).ToArray();
                        var region=boxes.Any(b=>b.Contains(target.X+target.Width/2,target.Y+target.Height/2));
                        bool ok=seen.Length==1&&seen[0].Item==it;
                        if(ok)correct++;else if(seen.Length==0)miss++;else wrong++;
                        if(q!=null)priced++;
                        output.WriteLine(String.Join("\t",it.Name,it.Category,PaintLabels.Value(book,q),
                            String.Join("|",seen.Select(h=>h.Item.Name)),region?"frame":"none",ok?"ok":seen.Length==0?"miss":"wrong",it.Id,
                            q==null?"無報價":q.Provider));
                    }
                    extra+=hits.Count(h=>!expected.Any(r=>r.Contains(h.Bounds.X+h.Bounds.Width/2,h.Bounds.Y+h.Bounds.Height/2)));
                    using(var g=Graphics.FromImage(image))tagged+=PaintLabels.Render(g,image.Size,book,hits,null,false,boxes,onDash:(hit,r)=>dashes++);
                }
            }
            output.WriteLine("# names "+entries.Count+" ok "+correct+" missing "+miss+" wrong "+wrong+" extras "+extra+" priced "+priced+" drawn "+tagged+" dashes "+dashes);
        }
    }
}
}
