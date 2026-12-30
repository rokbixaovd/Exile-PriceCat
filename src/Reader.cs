using System;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;
using System.Threading;
using Windows.Globalization;
using Windows.Media.Ocr;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace LootTW {
class Hit {
    public Item Item;
    public Rectangle Bounds;
    public bool ColorMatch;
    public bool Expedition;
    public Rectangle Slot,First,Second,Icon;
    public bool IntersectsText(Rectangle rect){
        return Second.IsEmpty?Bounds.IntersectsWith(rect):First.IntersectsWith(rect)||Second.IntersectsWith(rect);
    }
}
static class Reader {
    public static string Available(){
        try{return OcrEngine.TryCreateFromLanguage(new Language("zh-Hant-TW"))==null?"未安裝繁中 OCR":"繁中 OCR 就緒";}
        catch{return "系統無法啟動 OCR";}
    }
    public static void Add(List<Hit> hits,Hit h){
        foreach(var old in hits){
            var ov=Rectangle.Intersect(old.Bounds,h.Bounds);
            if(ov.Width>Math.Min(old.Bounds.Width,h.Bounds.Width)*0.42&&ov.Height>Math.Min(old.Bounds.Height,h.Bounds.Height)*0.4)return;
        }
        hits.Add(h);
    }
    public static Item Identify(Book book,string raw){
        string name=Book.Key(raw).Trim(' ','|','丨','[',']','〈','〉','【','】','·','•','~','—','_');
        name=Regex.Replace(name,@"^(?:[xX×]?\d{1,6}[xX×*個枚]?|\(\d{1,6}\))","");
        if(!name.StartsWith("未切割的"))name=Regex.Replace(name,@"(?:[xX×*]\d{1,6}|\(\d{1,6}\))$","");
        name=name.Replace("祟高石","崇高石").Replace("神聖右","神聖石").Replace("混沌右","混沌石");
        name=Regex.Replace(name,@"^(未切割的(?:技能|輔助|精魂)寶石)(?:\(?等級[:：]?(\d{1,2})\)?|\((\d{1,2})\))$",m=>m.Groups[1].Value+"(等級"+m.Groups[2].Value+m.Groups[3].Value+")");
        if(name.Length==0)return null;
        if(name.EndsWith("的圍攻")&&Regex.IsMatch(name,@"^[沃握渥][娜拉][娜拉]的圍攻$"))name="沃拉娜的圍攻";
        Item item;
        if(book.ByZh.TryGetValue(name,out item))return item;
        return null;
    }
    static readonly int[] Edges={Palette.Green.ToArgb()&0xffffff,Palette.Gold.ToArgb()&0xffffff,Palette.Pink.ToArgb()&0xffffff,Palette.Sky.ToArgb()&0xffffff,Palette.Gray.ToArgb()&0xffffff};
    // Codes are eight units apart in RGB space. A 2-level display rounding
    // tolerance cannot place one pixel in two acceptable code ranges.
    static bool Near(int rgb,int target){
        return Math.Abs((rgb>>16)-(target>>16))<=2&&Math.Abs(((rgb>>8)&255)-((target>>8)&255))<=2&&Math.Abs((rgb&255)-(target&255))<=2;
    }
    static bool Edge(int rgb){
        foreach(int target in Edges)if(Near(rgb,target))return true;
        return false;
    }
    static bool Decode(Dictionary<int,Item> lookup,int key,out Item item){
        if(lookup.TryGetValue(key,out item))return true;
        int r=key>>16,g=(key>>8)&255,b=key&255;
        int rounded=(((r+4)&~7)<<16)|((((g+2)&~7)+2)<<8)|((b&~7)+4);
        return Near(key,rounded)&&lookup.TryGetValue(rounded,out item);
    }
    internal static unsafe void Borders(Bitmap src,Book book,List<Hit> hits,List<Rectangle> other){
        var lookup=book.All.ToDictionary(i=>i.Background.ToArgb()&0xffffff);
        int w=src.Width,h=src.Height;
        var map=src.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            int stride=map.Stride/4;
            int* data=(int*)map.Scan0;
            for(int y=0;y<h-10;y++){
                int* row=data+y*stride;
                for(int x=0;x<w-25;x++){
                    int c=row[x]&0xffffff;
                    if((row[x+1]&0xffffff)!=c||(row[x+9]&0xffffff)!=c)continue;

                    int left=x;
                    while(x+1<w&&(row[x+1]&0xffffff)==c)x++;
                    int len=x-left+1;
                    if(len<26)continue;
                    bool known=Edge(c);
                    if(known&&len>55){
                        // Two equal top borders can form one run. Split at a shared vertical edge.
                        for(int column=left+25;column<x-20;column++){
                            if((row[6*stride+column]&0xffffff)!=c||(row[9*stride+column]&0xffffff)!=c)continue;
                            int last=column;
                            while(last<x-1&&(row[6*stride+last+1]&0xffffff)==c)last++;
                            if(last-column>15){column=last;continue;}
                            if((row[3*stride+column]&0xffffff)!=c)continue;
                            x=(column+last)/2;
                            len=x-left+1;
                            break;
                        }
                    }
                    if(len<26||len>Math.Min(1400,w*0.75))continue;
                    int a=left+len/4,b=x-len/4;
                    if(y>0&&(row[a-stride]&0xffffff)==c&&(row[b-stride]&0xffffff)==c)continue;
                    for(int bottom=y+10;bottom<Math.Min(h,y+Math.Min(len,Math.Max(105,h/13)));bottom++){
                        int* lo=data+bottom*stride;
                        if((lo[a]&0xffffff)!=c||(lo[b]&0xffffff)!=c||(lo[left+5]&0xffffff)!=c)continue;
                        if((lo[left+len/2]&0xffffff)!=c)continue;
                        int count=0;
                        for(int j=y+1;j<bottom;j++)if((data[j*stride+left]&0xffffff)==c||(data[j*stride+x]&0xffffff)==c)count++;
                        if(count<(bottom-y)*.75)continue;
                        var rect=new Rectangle(left,y,len,bottom-y+1);
                        int best=0; Item named=null;
                        for(int k=1;known&&k<Math.Min(9,(bottom-y)/2);k++){
                            int* inside=row+k*stride;
                            for(int j=left+2;j<x-2;j++){
                                int key=inside[j]&0xffffff;
                                if(key==c)continue;
                                int start=j;
                                while(j+1<x-2&&(inside[j+1]&0xffffff)==key)j++;
                                Item found;
                                if(j-start>=Math.Max(8,len/6)&&j-start>best&&Decode(lookup,key,out found)){
                                    named=found;best=j-start;
                                }
                            }
                        }
                        if(named!=null)Add(hits,new Hit{Bounds=rect,Item=named,ColorMatch=true});
                        else if(rect.Height>=16 && rect.Width>=rect.Height*1.3 && rect.Width<rect.Height*17
                            && !other.Any(r=>r.Contains(rect)))other.Add(rect);
                        break;
                    }
                }
            }
            Frames.Add(data,stride,w,h,hits,other);
        }finally{src.UnlockBits(map);}
        // Existing badges sometimes resemble the filter's colour codes.
        // Do not paint ground prices over a panel before its row OCR completes.
        if(hits.Count>0&&(Exchange.Locate(src).Count>0||ExpeditionRow.Locate(src).Count>0))hits.Clear();
    }
    // Remove solid borders and combine the interior labels into horizontal rows.
    // This keeps short centered Chinese names from being treated as rotated text.
    static void LabelSheet(Bitmap src,Book book,List<Rectangle> boxes,List<Hit> hits,Dictionary<Rectangle,Item> incomplete,OcrEngine engine,int pass=0,bool tightCrop=false){
        bool high=pass>0;
        if(boxes.Count==0)return;
        if(boxes.Count>48){
            for(int i=0;i<boxes.Count;i+=48)LabelSheet(src,book,boxes.GetRange(i,Math.Min(48,boxes.Count-i)),hits,incomplete,engine,pass,tightCrop);
            return;
        }
        int step=high?78:64,w=900,h=step*boxes.Count+24;
        int drawHeight=new[]{44,56,32,48,62,45,54}[pass];
        if(engine==null)return;
        using(var bmp=new Bitmap(w,h,PixelFormat.Format32bppArgb))
        using(var writer=new DataWriter()){
            var widths=new int[boxes.Count];
            using(var g=Graphics.FromImage(bmp)){
                g.Clear(Color.White);
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                for(int k=0;k<boxes.Count;k++){
                    var r=boxes[k];
                    int pad=Math.Max(2,Math.Min(r.Height/7,(int)Math.Round(src.Height/315.0)));
                    r.Inflate(-Math.Min(3,pad),-pad);
                    if(pass==3){
                        int trim=r.Height/5;
                        r.Y+=trim;r.Height-=trim;
                    }
                    var bg=src.GetPixel(r.Left+1,r.Top+1);
                    int width=Math.Min(w-42,(int)(r.Width*(double)drawHeight/r.Height));
                    widths[k]=width;
                    var dest=new Rectangle(20,20+step*k,width,drawHeight);
                    using(var attr=new ImageAttributes()){
                        var mat=new ColorMatrix();
                        if(pass>=4){
                            int low=bg.R<=bg.G&&bg.R<=bg.B?0:bg.G<=bg.B?1:2;
                            mat.Matrix00=mat.Matrix11=mat.Matrix22=0;
                            for(int c=0;c<3;c++){
                                mat[low,c]=pass==4?-2.8f:pass==5?-2:-4;
                                mat[4,c]=pass==4?2.2f:pass==5?1.4f:3.3f;
                            }
                        }else if(pass==1){
                            bool light=src.GetPixel(r.Right-3,r.Top+r.Height/2).GetBrightness()>.72;
                            mat.Matrix00=mat.Matrix11=mat.Matrix22=light?4:-4;
                            mat.Matrix40=mat.Matrix41=mat.Matrix42=light?-.92f:3.37f;
                        }else if(pass>=2){
                            // Isolate the light text or the dark text from a saturated fill.
                            mat.Matrix00=mat.Matrix11=mat.Matrix22=0;
                            for(int channel=0;channel<3;channel++){
                                bool bright=pass!=3;
                                mat[bright?0:1,channel]=bright?-6:5;
                                mat[4,channel]=bright?5.3f:-.6f;
                            }
                        }else if(bg.GetBrightness()<.5f){
                            mat.Matrix00=mat.Matrix11=mat.Matrix22=-1;
                            mat.Matrix40=mat.Matrix41=mat.Matrix42=1;
                        }
                        attr.SetColorMatrix(mat);
                        g.DrawImage(src,dest,r.X,r.Y,r.Width,r.Height,GraphicsUnit.Pixel,attr);
                    }
                }
            }
            writer.WriteBytes(Gray(bmp,false));
            using(var sb=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Gray8,w,h,BitmapAlphaMode.Ignore)){
                var op=engine.RecognizeAsync(sb);
                try{
                    while(op.Status==Windows.Foundation.AsyncStatus.Started)Thread.Sleep(4);
                    foreach(var line in op.GetResults().Lines){
                        if(line.Words.Count==0)continue;
                        var p=line.Words[0].BoundingRect;
                        var last=line.Words.Last().BoundingRect;
                        double firstY=p.Y+p.Height/2,lastY=last.Y+last.Height/2;
                        int index=(int)Math.Round(((firstY+lastY)/2-20-drawHeight/2.0)/step);
                        if(index<0||index>=boxes.Count)continue;
                        // Windows OCR can auto-rotate the sheet. Allow for drift
                        // in tightly cropped panel cells, with a dead zone
                        // between rows so a reading cannot move to its neighbor.
                        double center=20+step*index+drawHeight/2.0;
                        double tolerance=tightCrop?step*.36:drawHeight*.45;
                        if(Math.Abs(firstY-center)>tolerance||Math.Abs(lastY-center)>tolerance)continue;
                        if(p.X+p.Width/2<16||last.X+last.Width/2>24+widths[index])continue;
                        double fraction=(last.X+last.Width-p.X)/widths[index];
                        // In panels the crop follows the text closely.
                        // A reading confined to its right edge has lost the prefix.
                        if(tightCrop&&(fraction<.63||p.X-20>widths[index]*.23))continue;
                        if(fraction<.55&&pass>0)continue;
                        var item=Identify(book,line.Text);
                        if(item==null)item=TieredCurrency(book,line.Text);
                        if(item==null){
                            string text=Regex.Replace(Book.Key(line.Text),@"^\d{1,6}[xX×]?", "");
                            if(text.Length==3&&fraction>=.58&&fraction<.84){
                                var possible=TieredCurrency(book,text+"石");
                                if(possible!=null){
                                    Item previous;
                                    var b=boxes[index];
                                    incomplete[b]=incomplete.TryGetValue(b,out previous)&&previous!=possible?null:possible;
                                }
                            }
                            continue;
                        }
                        if(item.Code<0&&fraction<.62)continue;
                        if(ClippedBase(book,item,(p.X-20)/widths[index],fraction))continue;
                        // A base type or gem name may be only part of a longer label.
                        if(!tightCrop&&item.Code<0&&fraction<.91&&!hits.Any(old=>old.Bounds==boxes[index]))
                            item=book.Shapes.Match(book,src,boxes[index])??item;
                        Add(hits,new Hit{Item=item,Bounds=boxes[index]});
                    }
                }finally{op.Close();}
            }
        }
    }
    // A right-aligned partial reading of "增幅石" may have lost "高階" or "完美".
    // Centered short text remains valid even in a wide label.
    internal static bool ClippedBase(Book book,Item item,double left,double fraction){
        if(left<.24||fraction>=.75)return false;
        return book.WithPrefix.Contains(item);
    }
    // A partially occluded currency name can lose one glyph. Require the entire
    // tier, a unique dictionary match and at least four recognized characters.
    internal static Item TieredCurrency(Book book,string raw){
        string text=Regex.Replace(Book.Key(raw),@"^\d{1,6}[xX×]?", "");
        if(text.Length<4||!Regex.IsMatch(text,@"^(完美|高階|低階)"))return null;
        Item candidate=null;
        foreach(var it in book.All){
            if(it.Category!="通貨"||it.Name.Length!=text.Length+1||!it.Name.EndsWith("石"))continue;
            for(int i=2;i<it.Name.Length;i++){
                if(it.Name.Remove(i,1)!=text)continue;
                if(candidate!=null&&candidate!=it)return null;
                candidate=it;
            }
        }
        return candidate;
    }
    // A bar over the top of one stack can leave an exact copy of the lower
    // strokes. Compare the entire line, including the stack and tier prefix.
    static unsafe bool SameStrokes(BitmapData pixels,Rectangle a,Rectangle b){
        if(Math.Abs(a.Width-b.Width)>1||Math.Abs(a.Height-b.Height)>1)return false;
        int w=Math.Min(a.Width,b.Width),h=Math.Min(a.Height,b.Height);
        if(h<24||w<2*h)return false;
        int pad=Math.Max(3,h/14);
        int ink=0,differences=0,parts=0;
        for(int y=h/2;y<h*4/5;y++){
            byte* left=(byte*)pixels.Scan0+pixels.Stride*(a.Y+y)+a.X*4;
            byte* right=(byte*)pixels.Scan0+pixels.Stride*(b.Y+y)+b.X*4;
            for(int x=pad;x<w-pad;x++){
                bool p=left[x*4+1]>=184,q=right[x*4+1]>=184;
                if(p!=q){if(++differences>w/40)return false;}
                else if(p){ink++;parts|=1<<(x*6/w);}
            }
        }
        int size=(w-2*pad)*(h*4/5-h/2);
        return parts==63&&ink>=size/12&&ink<size*.62&&differences*150<=ink;
    }
    // The same stack can start at a half pixel after display scaling. Fit a
    // single offset for the whole line. Require agreement in every segment
    // so a shared suffix alone never supplies another stack's price.
    static unsafe bool ScaledCopy(BitmapData pixels,Rectangle a,Rectangle b){
        int w=Math.Min(a.Width,b.Width),h=Math.Min(a.Height,b.Height);
        if(h<28||w<2*h||Math.Abs(a.Width-b.Width)>2||Math.Abs(a.Height-b.Height)>3)return false;
        int pad=Math.Max(4,h/14),rows=h*83/100-h/2;
        for(int dy=-3;dy<=3;dy++)for(int offset=-2;offset<=2;offset++){
            int total=0;
            bool ok=true;
            for(int part=0;part<6&&ok;part++){
                int start=pad+(w-2*pad)*part/6,stop=pad+(w-2*pad)*(part+1)/6;
                int diff=0,bright=0,count=rows*(stop-start);
                for(int y=h/2;y<h/2+rows;y++){
                    byte* p=(byte*)pixels.Scan0+pixels.Stride*(a.Y+y)+4*a.X+1;
                    byte* q=(byte*)pixels.Scan0+pixels.Stride*(b.Y+y+dy)+4*b.X+1;
                    for(int x=start;x<stop;x++){
                        int i=4*x,j=i+4*(offset>>1);
                        int u=p[i-4]+2*p[i]+p[i+4];
                        int v=(offset&1)==0?q[j-4]+2*q[j]+q[j+4]:2*(q[j]+q[j+4]);
                        diff+=Math.Abs(u-v);
                        if(p[i]>=184)bright++;
                    }
                    if(diff>count*56){ok=false;break;}
                }
                if(bright<count/14||bright>count*.63)ok=false;
                total+=diff;
            }
            if(ok&&total<=40*rows*(w-2*pad))return true;
        }
        return false;
    }
    // Only complete a three-character reading when a known currency in the
    // same screenshot has an almost identical last glyph, aligned on the right.
    static unsafe void ConfirmSuffix(Bitmap src,Dictionary<Rectangle,Item> incomplete,List<Hit> hits){
        var known=hits.Where(h=>!h.ColorMatch&&h.Item.Category=="通貨"&&h.Item.Name.EndsWith("石")).ToList();
        if(known.Count==0)return;
        var map=src.LockBits(new Rectangle(0,0,src.Width,src.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            foreach(var pair in incomplete){
                var b=pair.Key;
                if(pair.Value==null||b.Height<30||b.Width<b.Height*2||hits.Any(h=>h.Bounds==b))continue;
                foreach(var hit in known){
                    var a=hit.Bounds;
                    if(Math.Abs(a.Height-b.Height)>Math.Max(2,b.Height/10)||a.Width<a.Height)continue;
                    int h=Math.Min(a.Height,b.Height),w=h*3/5;
                    // Align the bottom strokes of the last character even
                    // when part of a thin border has been lost to scaling.
                    bool confirmed=false;
                    for(int dy=-3;dy<=3&&!confirmed;dy++)for(int dx=-2;dx<=2;dx++){
                        int ink=0,delta=0,area=0;
                        for(int y=h/5;y<h*58/100;y++){
                            byte* p=(byte*)map.Scan0+map.Stride*(a.Bottom-y+dy)+4*(a.Right+dx);
                            byte* q=(byte*)map.Scan0+map.Stride*(b.Bottom-y)+4*b.Right;
                            for(int x=4;x<=w;x++){
                                bool u=p[1-x*4]>160,v=q[1-x*4]>160;
                                if(u!=v)delta++;
                                else if(u)ink++;
                                area++;
                            }
                        }
                        if(ink>area/9&&ink<area*.56&&delta*9<=2*ink){confirmed=true;break;}
                    }
                    if(confirmed){
                        Add(hits,new Hit{Item=pair.Value,Bounds=b});
                        break;
                    }
                }
            }
        }finally{src.UnlockBits(map);}
    }
    // Never infer a tier, level or long name from similar lower strokes.
    // Require room for a stack count and an actual obstruction of the top.
    static unsafe bool CoveredStack(BitmapData map,Hit known,Rectangle b){
        var a=known.Bounds;
        if(known.Item.Code<0||known.Item.Name.Any(c=>c<0x3400||c>0x9fff)
            ||a.Width<a.Height*(known.Item.Name.Length*.5+.8)
            ||Math.Abs(a.Width-b.Width)>2||Math.Abs(a.Height-b.Height)>3||b.Height<28)return false;
        int different=0,same=0;
        byte* p=(byte*)map.Scan0+map.Stride*(a.Top+a.Height/7)+4*a.Left;
        byte* q=(byte*)map.Scan0+map.Stride*(b.Top+b.Height/7)+4*b.Left;
        for(int i=1;i<=20;i++){
            int x=4*(Math.Min(a.Width,b.Width)*i/21);
            int delta=Math.Abs(p[x]-q[x])+Math.Abs(p[x+1]-q[x+1])+Math.Abs(p[x+2]-q[x+2]);
            if(delta>=100)different++;
            if(delta<=48)same++;
        }
        return different>=4&&same>=4;
    }
    static unsafe void Repeated(Bitmap src,List<Rectangle> boxes,List<Hit> hits,bool recover=false){
        if(boxes.Count<2||hits.Count==0)return;
        var matched=hits.Where(h=>!h.ColorMatch&&boxes.Contains(h.Bounds)).ToArray();
        if(matched.Length==0)return;
        int w=src.Width,hgt=src.Height;
        var map=src.LockBits(new Rectangle(0,0,w,hgt),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            foreach(var b in boxes){
                if(hits.Any(h=>h.Bounds==b))continue;
                foreach(var hit in matched){
                    var a=hit.Bounds;
                    if(recover&&CoveredStack(map,hit,b)&&(SameStrokes(map,a,b)||ScaledCopy(map,a,b))){
                        Add(hits,new Hit{Bounds=b,Item=hit.Item});
                        break;
                    }
                    if(a.Size!=b.Size)continue;
                    bool same=true;
                    for(int y=0;y<a.Height&&same;y++){
                        int* u=(int*)((byte*)map.Scan0+map.Stride*(a.Y+y))+a.X;
                        int* v=(int*)((byte*)map.Scan0+map.Stride*(b.Y+y))+b.X;
                        for(int x=0;x<a.Width;x++)if(u[x]!=v[x]){same=false;break;}
                    }
                    if(same){Add(hits,new Hit{Bounds=b,Item=hit.Item});break;}
                }
            }
        }finally{src.UnlockBits(map);}
    }
    static unsafe byte[] Gray(Bitmap bmp,bool contrast){
        int w=bmp.Width,h=bmp.Height;
        var buffer=new byte[w*h];
        var map=bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            int pos=0;
            for(int y=0;y<h;y++){
                byte* p=(byte*)map.Scan0+y*map.Stride;
                for(int x=0;x<w;x++,p+=4){
                    int gray=(p[2]*77+p[1]*150+p[0]*29)>>8;
                    buffer[pos++]=(byte)(contrast?255-Math.Min(255,Math.Max(0,(gray-85)*3)):gray);
                }
            }
        }finally{bmp.UnlockBits(map);}
        return buffer;
    }
    static void ReadLine(Book book,List<Hit> hits,OcrLine line,double ratio,List<Rectangle> boxes){
        var name=new StringBuilder();
        Rectangle bounds=Rectangle.Empty;
        Action flush=()=>{
            if(name.Length>0){
                var item=Identify(book,name.ToString());
                if(item!=null&&(item.Code>=0||Book.Key(name.ToString()).Length>=3)){
                    var frame=boxes.FirstOrDefault(r=>r.Contains(bounds.X+bounds.Width/2,bounds.Y+bounds.Height/2));
                    if(frame.IsEmpty||!ClippedBase(book,item,(bounds.Left-frame.Left)/(double)frame.Width,bounds.Width/(double)frame.Width))
                        Add(hits,new Hit{Item=item,Bounds=bounds});
                }
                name.Clear();bounds=Rectangle.Empty;
            }
        };
        foreach(var word in line.Words){
            var r=word.BoundingRect;
            var box=new Rectangle((int)Math.Round(r.X*ratio),(int)Math.Round(r.Y*ratio),
                (int)Math.Ceiling(r.Width*ratio),(int)Math.Ceiling(r.Height*ratio));
            if(!bounds.IsEmpty&&box.Left-bounds.Right>Math.Max(7,bounds.Height*.7))flush();
            bounds=bounds.IsEmpty?box:Rectangle.Union(box,bounds);
            name.Append(word.Text);
        }
        flush();
    }
    static void ReadOcr(Bitmap src,Book book,List<Hit> hits,bool contrast,OcrEngine engine,List<Rectangle> boxes){
        if(engine==null)throw new Exception("Windows 未安裝繁體中文文字辨識。");
        double scale=Math.Min(1.55,Math.Min((double)OcrEngine.MaxImageDimension/Math.Max(src.Width,src.Height),
            Math.Min(contrast?3000.0/src.Width:2280.0/src.Width,contrast?1690.0/src.Height:1320.0/src.Height)));
        int w=Math.Max(1,(int)Math.Round(src.Width*scale)),h=Math.Max(1,(int)Math.Round(src.Height*scale));
        using(var bmp=new Bitmap(w,h,PixelFormat.Format32bppArgb))
        using(var writer=new DataWriter()){
            using(var g=Graphics.FromImage(bmp)){
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                g.DrawImage(src,new Rectangle(0,0,w,h));
                // OCR is a supplement. Mask hits on the scaled copy so skewed OCR cannot
                // add the same drop at a shifted position, or misread a coded label.
                foreach(var hit in hits){
                    var b=hit.Bounds;
                    g.FillRectangle(Brushes.Black,(int)(b.X*scale)-1,(int)(b.Y*scale)-1,
                        (int)Math.Ceiling(b.Width*scale)+2,(int)Math.Ceiling(b.Height*scale)+2);
                }
            }
            writer.WriteBytes(Gray(bmp,contrast));
            using(var sb=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Gray8,w,h,BitmapAlphaMode.Ignore)){
                var op=engine.RecognizeAsync(sb);
                try {
                    while(op.Status==Windows.Foundation.AsyncStatus.Started)Thread.Sleep(5);
                    foreach(var line in op.GetResults().Lines)ReadLine(book,hits,line,1.0/scale,boxes);
                }finally{op.Close();}
            }
        }
    }
    static void ReadExpedition(Bitmap src,Book book,OcrEngine engine,List<ExpeditionRow> rows,
        List<Hit> hits,Func<bool> superseded){
        var incomplete=new Dictionary<Rectangle,Item>();
        for(int pass=0;engine!=null && pass<2 && rows.Count>0;pass++){
            if(superseded!=null && superseded())return;
            var found=new List<Hit>();
            LabelSheet(src,book,rows.Select(row=>row.Name).ToList(),found,incomplete,engine,pass,true);
            foreach(var h in found){
                var row=rows.First(r=>r.Name==h.Bounds);
                if(h.Item.Name.Length!=row.CharacterCount)continue;
                Add(hits,row.Match(h.Item));
                rows.Remove(row);
            }
        }
        var patterns=new Dictionary<char,bool[]>();
        foreach(var row in rows){
            if(superseded!=null && superseded())return;
            var item=row.CheckLetters(src,book,patterns);
            if(item!=null)Add(hits,row.Match(item));
        }
    }
    static void ReadExchange(Bitmap src,Book book,OcrEngine engine,List<ExchangeCell> cells,List<Hit> hits,
        Action<List<Hit>> quick,Func<bool> superseded){
        var found=new List<Hit>();
        var incomplete=new Dictionary<Rectangle,Item>();
        var todo=cells.Where(c=>!c.Wrapped).Select(c=>c.Crop).ToList();
        for(int pass=0;pass<3&&todo.Count>0;pass++){
            if(superseded!=null&&superseded())return;
            int before=hits.Count;
            found.Clear();
            LabelSheet(src,book,todo,found,incomplete,engine,pass,true);
            foreach(var h in found){
                var cell=cells.First(c=>c.Crop==h.Bounds);
                Add(hits,cell.Match(h.Item));
                todo.Remove(cell.Crop);
            }
            if(hits.Count>before&&quick!=null)quick(hits.ToList());
        }
        var wrapped=cells.Where(c=>c.Wrapped).ToList();
        if(wrapped.Count>0){
            int initial=hits.Count;
            List<Rectangle> regions;
            var patterns=new Dictionary<char,bool[]>();
            using(var strip=Wrapped.Join(src,wrapped,out regions)){
                found.Clear();
                for(int pass=0;pass<3;pass++){
                    if(superseded!=null&&superseded())return;
                    LabelSheet(strip,book,regions,found,incomplete,engine,pass,true);
                    if(found.Count==regions.Count)break;
                }
                for(int i=0;i<wrapped.Count;i++){
                    var cell=wrapped[i];
                    var read=found.FirstOrDefault(h=>h.Bounds==regions[i]);
                    if(superseded!=null&&superseded())return;
                    int chars=Wrapped.Characters(cell,cell.Upper)+Wrapped.Characters(cell,cell.Lower);
                    var match=read!=null&&Math.Abs(read.Item.Name.Length-chars)<=1
                        ?read.Item:Wrapped.Check(src,book,cell,patterns);
                    if(match!=null)Add(hits,cell.Match(match));
                }
            }
            if(hits.Count>initial&&quick!=null)quick(hits.ToList());
        }
        // Whole-screen OCR can recover a short label missed in isolation.
        // Only accept matches in the grid, and attach the price to the same cell.
        var frames=cells.Select(c=>c.Ink).ToList();
        for(int pass=0;pass<2;pass++){
            if(superseded!=null&&superseded())return;
            if(pass==1&&todo.Count==0)break;
            int before=hits.Count;
            var extra=hits.ToList();
            ReadOcr(src,book,extra,pass==1,engine,frames);
            foreach(var h in extra.Skip(before)){
                var b=h.Bounds;
                var cell=cells.FirstOrDefault(c=>c.Crop.Contains(b.X+b.Width/2,b.Y+b.Height/2));
                if(cell!=null){
                    if(cell.Wrapped||Rectangle.Intersect(b,cell.Ink).Width<cell.Ink.Width*.72)continue;
                    Add(hits,cell.Match(h.Item));
                    todo.Remove(cell.Crop);
                }else{
                    // A hover highlight can change the name colour. Reuse a
                    // nearby column's right margin only for an aligned name.
                    var neighbor=cells.FirstOrDefault(c=>Math.Abs(c.Ink.Left-b.Left)<src.Height*.006
                        &&Math.Abs(c.Ink.Top-b.Top)<src.Height*.10&&Math.Abs(c.Ink.Height-b.Height)<src.Height*.006);
                    if(neighbor==null)continue;
                    int mid=b.Y+b.Height/2;
                    var slot=Rectangle.FromLTRB(b.Right+Math.Max(3,src.Height/270),mid-neighbor.Slot.Height/2,
                        neighbor.Slot.Right,mid+neighbor.Slot.Height/2);
                    var hover=new ExchangeCell{Ink=b,Slot=slot,Pitch=neighbor.Pitch};
                    Add(hits,hover.Match(h.Item));
                }
            }
            if(hits.Count>before&&quick!=null)quick(hits.ToList());
        }
    }
    public static List<Hit> Find(Bitmap src,Book book,out string notice,Action<List<Hit>> quick=null,bool thorough=false,Func<bool> superseded=null) {
        notice="";
        var hits=new List<Hit>();
        var boxes=new List<Rectangle>();
        Borders(src,book,hits,boxes);
        if(hits.Count>0 && quick!=null)quick(hits.ToList());
        return More(src,book,hits,boxes,out notice,quick,thorough,superseded);
    }
    internal static List<Hit> More(Bitmap src,Book book,List<Hit> hits,List<Rectangle> boxes,out string notice,
        Action<List<Hit>> quick,bool thorough,Func<bool> superseded){
        notice="";
        try{
            if(superseded!=null&&superseded())return hits;
            int coded=hits.Count;
            var engine=OcrEngine.TryCreateFromLanguage(new Language("zh-Hant-TW"));
            var recipes=ExpeditionRow.Locate(src);
            if(recipes.Count>0){
                ReadExpedition(src,book,engine,recipes,hits,superseded);
                if(hits.Any(hit=>hit.Expedition))return hits;
            }
            var exchange=Exchange.Locate(src);
            if(exchange.Count>0&&engine!=null){
                ReadExchange(src,book,engine,exchange,hits,quick,superseded);
                if(hits.Any(h=>!h.Slot.IsEmpty))return hits;
            }
            var incomplete=new Dictionary<Rectangle,Item>();
            int sent=hits.Count;
            // Publish the first rows of large piles without waiting for later sheets.
            for(int i=0;i<boxes.Count;i+=48){
                if(superseded!=null&&superseded())return hits;
                LabelSheet(src,book,boxes.GetRange(i,Math.Min(48,boxes.Count-i)),hits,incomplete,engine);
                if(i+48<boxes.Count&&quick!=null&&hits.Count>sent){quick(hits.ToList());sent=hits.Count;}
            }
            var remaining=boxes.Where(b=>!hits.Any(h=>h.Bounds==b)).ToList();
            if(remaining.Count>0)Repeated(src,boxes,hits);
            for(int pass=1;pass<=6;pass++){
                if(hits.Count>sent&&quick!=null){quick(hits.ToList());sent=hits.Count;}
                if(superseded!=null&&superseded())return hits;
                if(remaining.All(b=>hits.Any(h=>h.Bounds==b)))break;
                if(pass>=4){
                    // Keep small sets horizontal and separated from unrelated HUD text.
                    var isolated=remaining.Where(b=>b.Height>=src.Height/85&&!hits.Any(h=>h.Bounds==b)).ToList();
                    if(isolated.Count==0)break;
                    if(isolated.Count>0&&isolated.Count<5)
                        isolated=isolated.SelectMany(b=>Enumerable.Repeat(b,4)).ToList();
                    LabelSheet(src,book,isolated,hits,incomplete,engine,pass);
                }else LabelSheet(src,book,remaining,hits,incomplete,engine,pass);
                Repeated(src,boxes,hits);
            }
            if(superseded!=null&&superseded())return hits;
            if(incomplete.Count>0)ConfirmSuffix(src,incomplete,hits);
            foreach(var b in remaining){
                if(superseded!=null&&superseded())return hits;
                if(hits.Any(h=>h.Bounds==b))continue;
                var matched=book.Shapes.Match(book,src,b);
                if(matched!=null)Add(hits,new Hit{Item=matched,Bounds=b});
            }
            if(remaining.Any(b=>!hits.Any(h=>h.Bounds==b)))Repeated(src,boxes,hits,true);
            if(hits.Count>sent&&quick!=null)quick(hits.ToList());
            if(superseded!=null&&superseded())return hits;
            // Search the same bitmap for borderless text, including mixed drops.
            if(thorough||quick!=null||hits.Count==0||hits.Count<coded+boxes.Count)ReadOcr(src,book,hits,false,engine,boxes);
            if(superseded!=null&&superseded())return hits;
            if(thorough||hits.Count==0||hits.Count<coded+boxes.Count)ReadOcr(src,book,hits,true,engine,boxes);
        }catch(Exception e){notice="文字辨識未完成。"+e.GetBaseException().Message;}
        return hits;
    }
}
}


