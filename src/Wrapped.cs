using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Collections.Generic;
using System.Linq;

namespace LootTW {
// Read both lines in a single OCR row. A price from an earlier version
// can hide the middle of the cell. Use only visible pixels for comparison.
static class Wrapped {
    public static int Characters(ExchangeCell cell,Rectangle row){
        return Math.Max(1,(int)Math.Round((row.Right-cell.Ink.Left)/(cell.Pitch*.079)));
    }
    public static Bitmap Join(Bitmap src,List<ExchangeCell> cells,out List<Rectangle> regions){
        var result=new Bitmap(930,100*cells.Count);
        regions=new List<Rectangle>();
        using(var g=Graphics.FromImage(result)){
            g.Clear(Color.Black);
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            for(int i=0;i<cells.Count;i++){
                var c=cells[i];
                int x=18,y=i*100+18;
                foreach(var r in new[]{c.Upper,c.Lower}){
                    int w=Characters(c,r)*42;
                    int side=(int)Math.Round(c.Pitch*.079);
                    int top=r==c.Upper?c.Upper.Top-1:c.Lower.Bottom-side+1;
                    g.DrawImage(src,new Rectangle(x,y,w,42),c.Ink.Left-1,top,(int)Math.Round(w*c.Pitch*.079/42),side,GraphicsUnit.Pixel);
                    x+=w;
                }
                regions.Add(new Rectangle(10,i*100+9,x-2,60));
            }
        }
        return result;
    }
    internal const int Size=35;
    internal static bool[] Pattern(char ch,Font f){
        var pixels=new bool[Size*Size];
        using(var bmp=new Bitmap(Size,Size))
        using(var g=Graphics.FromImage(bmp)){
            g.Clear(Color.Black);
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            PaintLabels.Write(g,ch.ToString(),f,Color.White,new Rectangle(0,0,Size,Size));
            for(int y=0;y<Size;y++)for(int x=0;x<Size;x++)pixels[y*Size+x]=bmp.GetPixel(x,y).R>=144;
        }
        return pixels;
    }
    internal sealed class Letter {
        public int[] indices;
        public bool[] strokes=new bool[Size*Size];
        public int total;
        public Letter(Bitmap src,int x,int y,int side,bool clipped,bool above,bool dark=false){
            var points=new List<int>();
            for(int v=0;v<Size;v++){
                if(clipped&&(above?v>12:v<23))continue;
                int sy=y+v*side/Size;
                if(sy<0||sy>=src.Height)continue;
                int start=points.Count,overlay=0;
                for(int u=0;u<Size;u++){
                    int sx=x+u*side/Size;
                    if(sx<0||sx>=src.Width)continue;
                    int color=src.GetPixel(sx,sy).ToArgb();
                    if(color==Palette.Ink.ToArgb())overlay++;
                    int r=(color>>16)&255,g=(color>>8)&255,b=color&255;
                    strokes[v*Size+u]=dark?g<111:r>142&&g>119&&r-g>=4&&r-g<=37&&g-b>=25&&g-b<=72&&b<=204;
                    points.Add(v*Size+u);
                }
                if(overlay>Size/3)points.RemoveRange(start,points.Count-start);
            }
            indices=points.ToArray();
            total=indices.Count(i=>strokes[i]);
        }
        public double Similarity(bool[] reference,int dx,int dy){
            int n=0,both=0;
            foreach(int i in indices){
                int x=i%Size+dx,y=i/Size+dy;
                if(x<0||x>=Size||y<0||y>=Size||!reference[y*Size+x])continue;
                n++;if(strokes[i])both++;
            }
            return total<12||n==0?0:(2.0*both)/(total+n);
        }
    }
    public static Item Check(Bitmap src,Book book,ExchangeCell cell,Dictionary<char,bool[]> patterns){
        int up=Characters(cell,cell.Upper),down=Characters(cell,cell.Lower);
        if(up<6||down<1||down>up)return null;
        var candidates=book.All.Where(it=>it.Name.Length==up+down&&it.Name.All(ch=>ch>=0x3400&&ch<=0x9fff)).ToList();
        if(candidates.Count==0)return null;
        var chars=new List<Letter>();
        int side=(int)Math.Round(cell.Pitch*.079);
        for(int i=0;i<up+down;i++){
            int x=cell.Ink.Left-1+(int)Math.Round((i<up?i:i-up)*cell.Pitch*.079);
            int y=i<up?cell.Upper.Top-1:cell.Lower.Bottom-side+1; 
            chars.Add(new Letter(src,x,y,side,cell.Lower.Height<side*.64,i<up));
        }
        using(var font=PaintLabels.FontPx(Size)){
            foreach(var item in candidates)foreach(char c in item.Name)
                if(!patterns.ContainsKey(c))patterns.Add(c,Pattern(c,font));
        }
        double best=0,runner=0;
        Item winner=null;
        foreach(var candidate in candidates){
            double score=0;
            for(int dx=-4;dx<=4;dx++)for(int dy=-4;dy<=4;dy++){
                double sum=0;
                for(int i=0;i<chars.Count;i++)sum+=chars[i].Similarity(patterns[candidate.Name[i]],dx,dy);
                score=Math.Max(score,sum/chars.Count);
            }
            if(score>best){runner=best;winner=candidate;best=score;}
            else runner=Math.Max(runner,score);
        }
        // Require both strong absolute agreement and a clear lead over
        // lookalikes. A matching length or a matching prefix alone is insufficient.
        return best>=.58&&best-runner>=.09?winner:null;
    }
}
}
