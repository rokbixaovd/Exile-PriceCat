using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
namespace LootTW {
// The exchange uses a repeated three-column grid with pale gold names.
// Locate glyphs before running OCR so icons, tier numerals and the panel
// background never form part of an item's name.
sealed class ExchangeCell {
    public Rectangle Ink, Crop, Slot, Upper, Lower;
    public int Pitch;
    public bool Wrapped {get{return !Lower.IsEmpty;}}
    public Hit Match(Item item){
        int mid=Ink.Top+Ink.Height/2;
        var icon=Rectangle.FromLTRB(Ink.Left-(int)(Pitch*.179),mid-Pitch/50,
            Ink.Left-Pitch/44,mid+(int)(Pitch*.076));
        return new Hit{Item=item,Bounds=Ink,Slot=Slot,First=Wrapped?Upper:Ink,Second=Lower,Icon=icon};
    }
}
static class Exchange {
    internal static bool Gold(int rgb){
        int r=(rgb>>16)&255;
        if(r<159)return false;
        int g=(rgb>>8)&255,b=rgb&255;
        return r-g>=5&&r-g<=30&&g-b>=31&&g-b<=73&&b>=90&&b<=204&&Math.Abs(3*g-4*b)<=20;
    }
    // Group nearby pixels into text runs at the current UI scale.
    static unsafe List<Rectangle> Lines(Bitmap image){
        int w=image.Width,h=image.Height,tile=Math.Max(2,(int)Math.Round(h/640.0));
        int cols=(w+tile-1)/tile,rows=(h+tile-1)/tile;
        var mask=new byte[cols*rows];
        var map=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            for(int y=0;y<h;y++){
                int* line=(int*)((byte*)map.Scan0+y*map.Stride);
                int offset=y/tile*cols;
                for(int x=0;x<w;x++)if(Gold(line[x]))mask[offset+x/tile]++;
            }
        }finally{image.UnlockBits(map);}
        var result=new List<Rectangle>();
        var queue=new Queue<int>();
        int reach=Math.Max(2,(int)Math.Round(h*.005/tile));
        for(int k=0;k<mask.Length;k++){
            if(mask[k]==0)continue;
            int l=cols,r=0,t=rows,b=0,n=mask[k];mask[k]=0;
            queue.Enqueue(k);
            while(queue.Count>0){
                int p=queue.Dequeue(),x=p%cols,y=p/cols;
                l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);
                for(int v=Math.Max(y-1,0);v<=Math.Min(y+1,rows-1);v++)
                    for(int u=Math.Max(x-reach,0);u<=Math.Min(x+reach,cols-1);u++){
                        int next=v*cols+u;
                        if(mask[next]==0)continue;
                        n+=mask[next];mask[next]=0;queue.Enqueue(next);
                    }
            }
            var a=Rectangle.FromLTRB(l*tile,t*tile,Math.Min((r+1)*tile,w),Math.Min((b+1)*tile,h));
            if(a.Height>=h*.011&&a.Height<=h*.023&&a.Width>=h*.021&&a.Width<=h*.164
                &&n>=a.Width*a.Height*.08)result.Add(a);
        }
        return result;
    }
    static ExchangeCell Single(Rectangle r,int x,int pitch,int w,int h){
        var crop=Rectangle.Inflate(r,(int)Math.Round(pitch*.023),(int)Math.Round(pitch*.038));
        crop.Intersect(new Rectangle(0,0,w,h));
        int right=Math.Min(w-3,x+(int)(pitch*.76));
        int mid=r.Top+r.Height/2;
        var slot=Rectangle.FromLTRB(r.Right+Math.Max(3,pitch/55),mid-pitch/14,right,mid+pitch/14);
        return new ExchangeCell{Ink=r,Crop=crop,Slot=slot,Pitch=pitch};
    }
    // Scan the text area of each column again. The first row of a wrapped
    // name can touch the cell border, and the continuation can be one glyph.
    static unsafe void Column(Bitmap image,int x,int pitch,List<ExchangeCell> cells){
        int w=image.Width,h=image.Height;
        int left=Math.Max(0,x-pitch/90),right=Math.Min(w,x+(int)(pitch*.745));
        if(right-left<pitch*.65)return;
        var lines=new List<Rectangle>();
        var map=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            int top=-1,bottom=0,min=right,max=left;
            for(int y=0;y<=h;y++){
                int l=right,r=left,n=0;
                if(y<h){
                    int* p=(int*)((byte*)map.Scan0+y*map.Stride);
                    for(int i=left;i<right;i++){
                        if(!Gold(p[i]))continue;
                        l=Math.Min(l,i);r=i;n++;
                    }
                }
                if(n>=Math.Max(2,pitch/135)){
                    if(top<0)top=y;
                    bottom=y;min=Math.Min(l,min);max=Math.Max(r,max);
                }
                if(top<0||y<h&&y-bottom<=Math.Max(1,pitch/170))continue;
                if(bottom-top+1>=pitch*.017&&bottom-top+1<=pitch*.096&&min<=x+pitch*.037)
                    lines.Add(Rectangle.FromLTRB(min,top,max+1,bottom+1));
                top=-1;min=right;max=left;
            }
        }finally{image.UnlockBits(map);}
        foreach(var a in lines){
            if(a.Width<pitch*.60)continue;
            var b=lines.FirstOrDefault(row=>row.Top>a.Bottom&&row.Bottom-a.Top>=pitch*.168
                &&row.Bottom-a.Top<=pitch*.210&&row.Width>=pitch*.042&&row.Width<=pitch*.70);
            if(b.IsEmpty)continue;
            int mid=(a.Top+b.Bottom)/2;
            int inset=Math.Max(2,pitch/55);
            var slot=Rectangle.FromLTRB(b.Right+inset,mid+(int)(pitch*.007),Math.Min(w-2,x+(int)(pitch*.76)),mid+(int)(pitch*.087));
            var bounds=Rectangle.Union(a,b);
            cells.RemoveAll(c=>c.Ink.IntersectsWith(bounds));
            cells.Add(new ExchangeCell{Ink=bounds,Upper=a,Lower=b,Slot=slot,Crop=bounds,Pitch=pitch});
        }
        // An illuminated icon can join the first glyph at smaller resolutions.
        // Recover it only when a different column confirms the row.
        foreach(var r in lines){
            if(r.Width<pitch*.11||r.Height<pitch*.053||cells.Any(c=>c.Ink.IntersectsWith(r)))continue;
            if(!cells.Any(c=>Math.Abs(c.Ink.Left-r.Left)>pitch*.8
                &&Math.Abs(c.Ink.Top+c.Ink.Height/2-r.Top-r.Height/2)<pitch*.024))continue;
            cells.Add(Single(r,x,pitch,w,h));
        }
    }
    public static List<ExchangeCell> Locate(Bitmap src){
        var lines=Lines(src);
        var cells=new List<ExchangeCell>();
        int height=src.Height;
        if(lines.Count<4||lines.Count>250)return cells;
        var best=new List<Rectangle>();
        int pitch=0,first=0;
        foreach(var a in lines)foreach(var b in lines){
            int dx=b.Left-a.Left;
            if(dx<height*.175||dx>height*.235||Math.Abs(a.Top-b.Top)>height*.005)continue;
            // Require aligned columns and repeated rows, never the absolute
            // screen position of a panel or a fixed order of item names.
            for(int offset=0;offset<=1;offset++){
                int x0=a.Left-offset*dx;
                if(x0<0||x0+2*dx>=src.Width)continue;
                var group=lines.Where(r=>{
                    int c=(int)Math.Round((r.Left-x0)/(double)dx);
                    return c>=0&&c<=2&&Math.Abs(r.X-x0-c*dx)<dx*.035;
                }).ToList();
                if(group.Count<=best.Count)continue;
                int paired=group.Count(r=>group.Any(s=>s!=r&&Math.Abs(r.Top-s.Top)<dx*.025&&Math.Abs(r.Left-s.Left)>dx*.8));
                if(paired<4)continue;
                best=group;pitch=dx;first=x0;
            }
        }
        foreach(var r in best.OrderBy(b=>b.Top).ThenBy(b=>b.Left)){
            int col=(int)Math.Round((r.Left-first)/(double)pitch);
            cells.Add(Single(r,first+col*pitch,pitch,src.Width,src.Height));
        }
        if(pitch>0)for(int col=0;col<3;col++)Column(src,first+col*pitch,pitch,cells);
        return cells;
    }
}
}
