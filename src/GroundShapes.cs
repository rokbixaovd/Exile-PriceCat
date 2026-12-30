using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;

namespace LootTW {
// Last resort for single-line, evenly filled loot labels. Compare the full
// ink pattern against the local font, never just a substring or a price tier.
// Keep only one font size in memory. Build width groups on demand.
sealed class GroundShapes {
    sealed class Pattern {
        public Item Item;
        public int Width;
        public byte[] Ink;
    }
    float fontSize;
    readonly Dictionary<int,List<Pattern>> groups=new Dictionary<int,List<Pattern>>();
    const int Grid=10;
    static unsafe byte[] Sample(BitmapData pixels,Rectangle crop,int channel,int threshold,bool dark,int columns){
        int left=crop.Right,right=0,top=crop.Bottom,bottom=0;
        var dots=new List<Point>();
        for(int y=crop.Top;y<crop.Bottom;y++){
            byte* row=(byte*)pixels.Scan0+pixels.Stride*y+channel;
            for(int x=crop.Left;x<crop.Right;x++){
                if(dark?row[x*4]>threshold:row[x*4]<threshold)continue;
                if(x<left)left=x;if(x>right)right=x;if(y<top)top=y;bottom=y;
                dots.Add(new Point(x,y));
            }
        }
        int w=right-left+1,h=bottom-top+1;
        if(w<columns||h<Grid||w<crop.Width*(columns==Grid?.60:.72)||h<crop.Height*.36||h>crop.Height*.89
            ||dots.Count<w*h*.08||dots.Count>w*h*.61)return null;
        var bins=new int[columns*Grid];
        foreach(var p in dots)bins[((p.Y-top)*Grid/h)*columns+(p.X-left)*columns/w]++;
        var ink=new byte[bins.Length];
        for(int y=0;y<Grid;y++){
            int dy=((y+1)*h+Grid-1)/Grid-(y*h+Grid-1)/Grid;
            for(int x=0;x<columns;x++){
                int dx=((x+1)*w+columns-1)/columns-(x*w+columns-1)/columns;
                int i=y*columns+x;
                ink[i]=(byte)(255*bins[i]/(dx*dy));
            }
        }
        return ink;
    }
    static float Pitch(Item it){
        // Only a rough width filter. The measured width below includes punctuation.
        return (float)it.Name.Sum(ch=>ch<128?.47:1.0);
    }
    List<Pattern> References(Book book,int units){
        List<Pattern> saved;
        if(groups.TryGetValue(units,out saved))return saved;
        var result=new List<Pattern>();
        int size=(int)Math.Ceiling(fontSize);
        int height=size*2,width=(units+3)*size;
        using(var font=PaintLabels.FontPx(fontSize))
        using(var bmp=new Bitmap(width,height*32,PixelFormat.Format32bppArgb))
        using(var format=new StringFormat(StringFormat.GenericTypographic)){
            var candidates=book.Catalog.Where(it=>Math.Abs(Pitch(it)-units)<=1.3).ToArray();
            format.Alignment=StringAlignment.Center;format.LineAlignment=StringAlignment.Center;
            for(int i=0;i<candidates.Length;i+=32){
                int count=Math.Min(32,candidates.Length-i);
                var widths=new int[count];
                using(var g=Graphics.FromImage(bmp)){
                    g.Clear(Color.Black);g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    for(int j=0;j<count;j++){
                        string name=candidates[i+j].Name;
                        int w=(int)Math.Round(g.MeasureString(name,font,width,format).Width);
                        if(Math.Abs(w-fontSize*units)>size*.65)continue;
                        widths[j]=w;
                        g.DrawString(name,font,Brushes.White,new PointF(size+w/2f,j*height+size),format);
                    }
                }
                var map=bmp.LockBits(new Rectangle(0,0,bmp.Width,bmp.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try{
                    for(int j=0;j<count;j++){
                        int w=widths[j];if(w==0)continue;
                        var crop=new Rectangle(size-2,height*j+2,w+4,height-4);
                        var ink=Sample(map,crop,0,128,false,units*Grid);
                        if(ink!=null)result.Add(new Pattern{Item=candidates[i+j],Width=w,Ink=ink});
                    }
                }finally{bmp.UnlockBits(map);}
            }
        }
        groups.Add(units,result);
        return result;
    }
    static double Difference(byte[] sample,byte[] reference,int units){
        int total=0;
        for(int k=0;k<units;k++){
            int area=0;
            for(int y=0;y<Grid;y++){
                int offset=(y*units+k)*Grid;
                for(int x=offset;x<offset+Grid;x++)area+=Math.Abs(sample[x]-reference[x]);
            }
            // A single mismatched character can change the entire quote.
            if(area>Grid*Grid*32)return 255;
            total+=area;
        }
        return (double)total/sample.Length;
    }
    public Item Match(Book book,Bitmap src,Rectangle b){
        if(b.Height<Math.Max(29,src.Height/45)||b.Height>src.Height/18||b.Width>b.Height*10||b.Width<b.Height*.75)return null;
        // Default ground text scales with screen height. A one-pixel border
        // rounding error matters at small sizes. Use the label itself for
        // filters with a nonstandard size.
        float nominal=src.Height*(41f/2160);
        float px=Math.Abs(nominal-b.Height*.526)<1?nominal:(float)(Math.Round(b.Height*1.052)/2);
        int width=b.Width-1-(int)Math.Round(px*.44);
        int units=(int)Math.Round((double)width/px);
        if(units<1||units>18)return null;
        int pad=Math.Max(2,(int)px/10);
        var crop=Rectangle.Inflate(b,-pad,-pad);
        var a=src.GetPixel(crop.Left,crop.Top);
        var z=src.GetPixel(crop.Right-1,crop.Bottom-1);
        if(Math.Abs(a.R-z.R)+Math.Abs(a.G-z.G)+Math.Abs(a.B-z.B)>100)return null;
        int[] bg={(a.B+z.B)/2,(a.G+z.G)/2,(a.R+z.R)/2};
        bool dark=bg.Min()>174;
        int baseColor=dark?bg.Max():bg.Min();
        int channel=Array.IndexOf(bg,baseColor);
        byte[] sample;
        var map=src.LockBits(b,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            crop.Offset(-b.Left,-b.Top);
            sample=Sample(map,crop,channel,(baseColor+(dark?26:246))/2,dark,units*Grid);
        }finally{src.UnlockBits(map);}
        if(sample==null)return null;
        if(fontSize!=px){fontSize=px;groups.Clear();}
        double best=255,next=255;
        Item winner=null;
        foreach(var p in References(book,units)){
            if(Math.Abs(p.Width-width)>Math.Max(px*.21,width*.024))continue;
            double d=Difference(sample,p.Ink,units);
            if(d<best){next=best;best=d;winner=p.Item;}
            else next=Math.Min(next,d);
        }
        return best<=(units==1?6:18)&&next-best>=6?winner:null;
    }
}
}
