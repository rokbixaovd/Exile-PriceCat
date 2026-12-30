using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace LootTW {
// The game shades label borders, so an exact RGB run will often stop after one pixel.
// Start on a long horizontal stroke. Its opposite edge may be partly hidden by a life bar.
static class Frames {
    static bool Same(int a,int b,int tolerance){
        return Math.Abs(((a>>16)&255)-((b>>16)&255))<=tolerance
            && Math.Abs(((a>>8)&255)-((b>>8)&255))<=tolerance
            && Math.Abs((a&255)-(b&255))<=tolerance;
    }
    static unsafe int Coverage(int* p,int step,int count,int inner,int color){
        int yes=0;
        for(int i=1;i<=20;i++){
            int* point=p+step*(count*i/21);
            if(Same(*point,color,52)&&!Same(point[inner],color,68))yes++;
        }
        return yes;
    }
    static unsafe int Opposite(int* start,int stride,int width,int available,int minHeight,int maxHeight,int color){
        int limit=Math.Min(available,Math.Min(maxHeight,width*4/3));
        if(limit<minHeight||Coverage(start,1,width,5*stride,color)<14)return 0;
        int best=0,score=0;
        for(int h=minHeight;h<=limit;h++){
            int* end=start+h*stride;
            // A corner at the opposite edge must continue horizontally. This
            // rejects short high-contrast strokes in the middle of a glyph.
            int leftSpan=0,rightSpan=0;
            int required=Math.Max(10,width/6);
            while(leftSpan<required&&Same(end[leftSpan],color,52))leftSpan++;
            while(rightSpan<required&&Same(end[width-rightSpan],color,52))rightSpan++;
            if(leftSpan<required&&rightSpan<required)continue;
            int bottom=Coverage(end,1,width,-5*stride,color);
            if(bottom<4)continue;
            int left=Coverage(start,stride,h,5,color);
            int right=Coverage(start+width,stride,h,-5,color);
            if(Math.Min(left,right)<5||Math.Max(left,right)<15||left+right+bottom<35)continue;
            if(left+right+bottom>score){
                best=h;score=left+right+bottom;
                if(score==60)break;
            }
        }
        return best;
    }
    // A thin border can disappear when the display is scaled. For bright or
    // saturated fills require a contrasting exterior on all four sides.
    static unsafe int FilledPanel(int* start,int stride,int width,int available,int minHeight,int maxHeight,int color){
        int r=(color>>16)&255,g=(color>>8)&255,b=color&255;
        int high=Math.Max(r,Math.Max(g,b)),low=Math.Min(r,Math.Min(g,b));
        if(low<200&&(high<145||high-low<76))return 0;
        int limit=Math.Min(available-3,Math.Min(maxHeight,width*4/3));
        if(limit<minHeight||Coverage(start,1,width,-3*stride,color)<16)return 0;
        for(int h=limit;h>=minHeight;h--){
            int* end=start+h*stride;
            if(!Same(end[0],color,52)||!Same(end[width],color,52))continue;
            if(Same(end[3*stride],color,68)&&Same(end[width+3*stride],color,68))continue;
            if(Coverage(end,1,width,3*stride,color)>=16&&Coverage(start,stride,h,-3,color)>=16
                &&Coverage(start+width,stride,h,3,color)>=16)return h;
        }
        return 0;
    }
    // Downsampling can leave only a single clean edge of a drop. Look for a
    // consistent fill and a transition within three pixels on each side.
    static unsafe int Transitions(int* start,int step,int width,int outside,int color){
        int n=0;
        for(int i=1;i<=20;i++){
            int* p=start+step*(i*width/21);
            if(Same(*p,color,60)&&(!Same(p[outside],color,56)||!Same(p[2*outside],color,56)
                ||!Same(p[3*outside],color,56)))n++;
        }
        return n;
    }
    static unsafe int PartialPanel(int* start,int stride,int dx,int available,int height,int color){
        int r=(color>>16)&255,g=(color>>8)&255,b=color&255;
        int high=Math.Max(r,Math.Max(g,b)),low=Math.Min(r,Math.Min(g,b));
        if(high<129||high-low<63||dx<height/19)return 0;
        int min=Math.Max(16,height/38),max=Math.Min(available-3,height/22);
        if(max<min||Transitions(start,1,dx,-stride,color)<16)return 0;
        int best=0,score=0;
        for(int h=max;h>=min;h--){
            int* opposite=start+h*stride;
            int far=Transitions(opposite,1,dx,stride,color);
            if(far<5)continue;
            int left=Transitions(start,stride,h,-1,color),right=Transitions(start+dx,stride,h,1,color);
            if(Math.Min(left,right)<7||Math.Max(left,right)<14||left+right+far<33)continue;
            if(left+right+far>score){score=left+right+far;best=h;}
        }
        return best;
    }
    public static unsafe void Add(int* data,int stride,int width,int height,List<Hit> hits,List<Rectangle> boxes){
        int minHeight=Math.Max(14,height/64);
        int maxHeight=Math.Max(66,height/16);
        int minWidth=Math.Max(26,height/40);
        int maxWidth=Math.Min(1400,width*3/4);
        var found=new List<Rectangle>();
        var partial=new List<Rectangle>();
        for(int y=0;y<height;y++){
            int* row=data+y*stride;
            for(int x=0;x<width-minWidth;x++){
                int color=row[x];
                if(x>0&&Same(color,row[x-1],46))continue;
                if(!Same(color,row[x+5],48)||!Same(color,row[x+minWidth/2],48))continue;
                // Retry from an interior sample when a resampled edge pixel is tinted.
                for(int sample=0;sample<=2;sample+=2){
                    if(sample>0&&(Same(color,row[x+sample],8)||!Same(color,row[x+sample],42)))break;
                    color=row[x+sample];
                    int span=1;
                    while(x+span<width&&Same(row[x+span],color,48))span++;
                    if(span<minWidth||span>maxWidth)continue;
                    int dx=span-1;
                    int down=Opposite(row+x,stride,dx,height-1-y,minHeight,maxHeight,color);
                    int up=Opposite(row+x,-stride,dx,y,minHeight,maxHeight,color);
                    if(down==0&&up==0&&y>=3&&x>=3&&x+dx+3<width)
                        down=FilledPanel(row+x,stride,dx,height-1-y,minHeight,maxHeight,color);
                    if(down>0)found.Add(new Rectangle(x,y,span,down+1));
                    if(up>0)found.Add(new Rectangle(x,y-up,span,up+1));
                    if(down>0||up>0){x+=dx;break;}
                    if(y>=3&&y+3<height&&x>=3&&x+dx+3<width&&span>=height/19){
                        down=PartialPanel(row+x,stride,dx,height-1-y,height,color);
                        up=PartialPanel(row+x,-stride,dx,y,height,color);
                        if(down>0)partial.Add(new Rectangle(x,y,span,down+1));
                        if(up>0)partial.Add(new Rectangle(x,y-up,span,up+1));
                    }
                }
            }
        }
        foreach(var r in found.OrderByDescending(b=>b.Width*b.Height).Concat(partial.OrderByDescending(b=>b.Width*b.Height))){
            // Inner strokes of Chinese glyphs can look like small frames.
            // Prefer an enclosing label, preserving coded hits and parallel rows.
            if(hits.Any(h=>SameLabel(h.Bounds,r)))continue;
            boxes.RemoveAll(b=>r.Contains(b)&&b.Height<r.Height*.60&&b.Width<r.Width*.65);
            if(boxes.Any(b=>SameLabel(b,r)))continue;
            boxes.Add(r);
        }
    }
    static bool SameLabel(Rectangle a,Rectangle b){
        var overlap=Rectangle.Intersect(a,b);
        return overlap.Width>Math.Min(a.Width,b.Width)*.65&&overlap.Height>Math.Min(a.Height,b.Height)*.65;
    }
}
}
