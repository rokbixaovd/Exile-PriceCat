using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;

namespace LootTW {
// Each combination is a strip of parchment. The glyphs start on the left,
// while the quantity and reward are aligned to the right edge of the strip.
sealed class ExpeditionRow {
    public Rectangle Paper, Reward, Name, Slot;
    Rectangle letters;
    public int CharacterCount {get{return (int)Math.Round(letters.Width/(Paper.Width*.036));}}

    public Hit Match(Item item){
        return new Hit{Item=item,Bounds=Reward,Slot=Slot,Expedition=true};
    }

    // Compare each glyph separately. A common suffix such as 保護符文
    // must never compensate for a different or unreadable first character.
    public Item CheckLetters(Bitmap image,Book book,Dictionary<char,bool[]> patterns){
        int count=CharacterCount;
        if(count<2 || count>16)return null;
        var candidates=book.All.Where(item=>item.Name.Length==count && item.Name.All(ch=>ch>=0x3400&&ch<=0x9fff)).ToList();
        if(candidates.Count==0)return null;
        double pitch=(letters.Width+Paper.Width*.003)/count;
        int side=(int)Math.Ceiling(pitch);
        int top=(letters.Top+letters.Bottom-side)/2;
        using(var font=PaintLabels.FontPx(Wrapped.Size)){
            for(int index=0;index<count;index++){
                int left=(int)Math.Round((letters.Left+letters.Right)*.5+(index-count*.5)*pitch);
                var letter=new Wrapped.Letter(image,left,top,side,false,false,true);
                var scores=new Dictionary<char,double>();
                foreach(char ch in candidates.Select(item=>item.Name[index]).Distinct()){
                    if(!patterns.ContainsKey(ch))patterns.Add(ch,Wrapped.Pattern(ch,font));
                    double best=0;
                    for(int dy=-4;dy<=4;dy++)for(int dx=-4;dx<=4;dx++)
                        best=Math.Max(best,letter.Similarity(patterns[ch],dx,dy));
                    scores.Add(ch,best);
                }
                double minimum=Math.Max(side<17?.47:.54,scores.Values.Max()-.06);
                candidates.RemoveAll(item=>scores[item.Name[index]]<minimum);
                if(candidates.Count==0)return null;
            }
        }
        return candidates.Count==1?candidates[0]:null;
    }

    static bool IsPaper(int pixel){
        int r=(pixel>>16)&255, g=(pixel>>8)&255, b=pixel&255;
        return r>=153 && g>=137 && b>=95 && r>=g && r-g<=45 && g-b>=4 && g-b<=55;
    }

    // Locate wide, pale bands at the actual UI scale. Small gaps across a
    // scanline are expected where the ink and the edges of the tiles fall.
    static unsafe List<Rectangle> Bands(BitmapData pixels){
        int step=Math.Max(1,pixels.Height/420);
        var groups=new List<List<Rectangle>>();
        int maxGap=pixels.Height/56;
        for(int y=0;y<pixels.Height;y+=step){
            int* row=(int*)((byte*)pixels.Scan0+y*pixels.Stride);
            int start=-1,last=0,count=0;
            for(int x=0;x<pixels.Width+step;x+=step){
                if(x<pixels.Width && IsPaper(row[x])){
                    if(start<0)start=x;
                    last=x;
                    count++;
                    continue;
                }
                if(start<0 || (x<pixels.Width && x-last<=maxGap))continue;
                int width=last+step-start;
                if(width>=pixels.Height*.31 && width<=pixels.Height*.62 && count*step>=width*.55){
                    var span=new Rectangle(start,y,width,step);
                    var group=groups.LastOrDefault(g=>{
                        var prev=g[g.Count-1];
                        return y-prev.Bottom<=step*2 && Math.Abs(prev.Right-span.Right)<pixels.Height*.09;
                    });
                    if(group==null){
                        group=new List<Rectangle>();
                        groups.Add(group);
                    }
                    group.Add(span);
                }
                start=-1;
                count=0;
            }
        }
        var result=new List<Rectangle>();
        foreach(var group in groups){
            if(group.Count<5)continue;
            int middle=group.Count/2;
            int left=group.Select(s=>s.Left).OrderBy(v=>v).ElementAt(middle);
            int right=group.Select(s=>s.Right).OrderBy(v=>v).ElementAt(middle);
            var band=Rectangle.FromLTRB(left,group[0].Top,Math.Min(right,pixels.Width),
                Math.Min(group.Last().Bottom,pixels.Height));
            if(band.Width>=band.Height*9 && band.Width<=band.Height*16)result.Add(band);
        }
        return result;
    }

    static unsafe ExpeditionRow ReadBounds(BitmapData pixels,Rectangle paper){
        // The five tiles occupy about 41% of the row. Search the rest for
        // black strokes, excluding the decorative edges above and below.
        double unit=paper.Width/28.2;
        int safeLeft=paper.Left+(int)(paper.Width*.425);
        int top=paper.Top+paper.Height/6,bottom=paper.Bottom-paper.Height/6;
        int x0=paper.Right,x1=0,y0=bottom,y1=0;
        var columns=new int[paper.Width];
        int tileInk=0;
        for(int y=top;y<bottom;y++){
            int* line=(int*)((byte*)pixels.Scan0+y*pixels.Stride);
            for(int x=paper.Left;x<safeLeft;x++){
                if(((line[x]>>8)&255)<90)tileInk++;
            }
            for(int x=safeLeft;x<paper.Right-(int)(unit*.26);x++){
                int color=line[x];
                if(((color>>16)&255)>95 || ((color>>8)&255)>95 || (color&255)>95)continue;
                columns[x-paper.Left]++;
                x0=Math.Min(x0,x);
                x1=Math.Max(x1,x+1);
                y0=Math.Min(y0,y);
                y1=y+1;
            }
        }
        if(tileInk<(safeLeft-paper.Left)*(bottom-top)*.025)return null;
        if(x1-x0<unit*2.6 || paper.Right-x1>unit || y1-y0<unit*.58 || y1-y0>unit*1.24)return null;
        // Keep the quantity in the protected area but crop it out of OCR.
        // The space following "1x" is wider than gaps between CJK glyphs.
        int nameStart=x0,gap=0;
        for(int x=x0;x<Math.Min(x1,x0+unit*3);x++){
            if(columns[x-paper.Left]==0){
                gap++;
                continue;
            }
            if(gap>=unit*.18 && x-x0>=unit*1.05){
                nameStart=x;
                break;
            }
            gap=0;
        }
        int margin=Math.Max(2,(int)Math.Round(unit*.27));
        var reward=Rectangle.FromLTRB(x0,y0,x1,y1);
        var name=Rectangle.FromLTRB(nameStart-margin,y0-margin,x1+margin,y1+margin);
        name.Intersect(paper);
        var slot=Rectangle.FromLTRB(safeLeft,paper.Top+margin,x0-margin,paper.Bottom-margin);
        if(slot.Width<unit || name.Width<unit*2)return null;
        return new ExpeditionRow{Paper=paper,Reward=reward,Name=name,Slot=slot,
            letters=Rectangle.FromLTRB(nameStart,y0,x1,y1)};
    }

    public static List<ExpeditionRow> Locate(Bitmap image){
        var area=new Rectangle(0,0,image.Width,image.Height);
        var pixels=image.LockBits(area,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            var rows=new List<ExpeditionRow>();
            foreach(var band in Bands(pixels)){
                var row=ReadBounds(pixels,band);
                if(row!=null)rows.Add(row);
            }
            return rows;
        }finally{image.UnlockBits(pixels);}
    }
}
}
