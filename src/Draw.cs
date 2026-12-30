using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace LootTW {
static class PaintLabels {
    public static Font FontPx(float size, bool bold=false){return new Font("Microsoft JhengHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
    public static void Write(Graphics g,string text,Font f,Color fg,Rectangle area){
        using(var br=new SolidBrush(fg))using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
            g.DrawString(text,f,br,area,fmt);
    }
    public static string Value(Book book,Quote q){
        if(q==null)return "—";
        double divine=q.Divine>0?q.Divine:q.E/book.Market.Values["divine"];
        if(q.Item.Id!="divine"&&divine>=1)return q.Format(divine,"D");
        return q.Badge;
    }
    internal static string Caption(bool exchange,int priced,int missing,bool expedition=false){
        string unit=exchange||expedition?" 項":" 堆";
        string title=expedition?"探險參考單價":exchange?"交易所參考單價":"每件參考價";
        if(priced==0&&missing>0)return title+"    /    "+missing+unit+"暫無報價";
        string note=missing==0?"":"有價   ·   "+missing+unit+"缺價";
        return title+"    /    "+priced+unit+note+"    ·    E 崇高石   D 神聖石";
    }
    static bool Free(Rectangle r,Size area,List<Rectangle> used){
        return r.Left>=1&&r.Top>=1&&r.Right<area.Width&&r.Bottom<area.Height&&!used.Any(u=>u.IntersectsWith(r));
    }
    static Rectangle Adjacent(Rectangle b,int w,int ht,int gap,Size area,List<Rectangle> used){
        int mid=b.Top+(b.Height-ht)/2;
        return new[]{
            new Rectangle(b.Right+gap,mid,w,ht),new Rectangle(b.Left-gap-w,mid,w,ht),
            new Rectangle(b.Left+(b.Width-w)/2,b.Top-gap-ht,w,ht),
            new Rectangle(b.Left+(b.Width-w)/2,b.Bottom+gap,w,ht)
        }.FirstOrDefault(r=>Free(r,area,used));
    }
    static Rectangle FindSpace(Rectangle b,int w,int ht,int gap,Size area,List<Rectangle> used){
        int y=Math.Max(2,Math.Min(area.Height-ht-2,b.Top+(b.Height-ht)/2));
        for(int shift=0;shift<=area.Height;shift+=ht+3){
            for(int side=0;side<(shift==0?1:2);side++){
                int top=y+(side==0?shift:-shift);
                if(top<1||top+ht>=area.Height)continue;
                var row=new Rectangle(0,top,area.Width,ht);
                var free=new List<Rectangle>();
                int from=2;
                foreach(var r in used.Where(r=>row.IntersectsWith(r)).OrderBy(r=>r.Left)){
                    if(r.Left-from>=w+gap)free.Add(new Rectangle(from,top,r.Left-from-gap,ht));
                    from=Math.Max(from,r.Right+gap);
                }
                if(area.Width-2-from>=w)free.Add(new Rectangle(from,top,area.Width-2-from,ht));
                if(free.Count>0){
                    var left=free.Select(r=>Math.Max(r.Left,Math.Min(b.Left,r.Right-w))).OrderBy(x=>Math.Abs(x-b.Left)).First();
                    return new Rectangle(left,top,w,ht);
                }
            }
        }
        return Rectangle.Empty;
    }
    static bool ClearOfText(Rectangle rect,List<Hit> hits,List<Rectangle> tags){
        var margin=Rectangle.Inflate(rect,1,1);
        return !hits.Any(b=>b.IntersectsText(margin))&&!tags.Any(t=>t.IntersectsWith(margin));
    }
    static Rectangle InlineDash(Rectangle slot,int fs,Size area,List<Hit> hits,List<Rectangle> tags){
        int w=Math.Min(slot.Width,Math.Min(fs*3/2,slot.Height));
        if(w<12)return Rectangle.Empty;
        int ht=w*2/3;
        var rect=new Rectangle(slot.Right-w,slot.Top+(slot.Height-ht)/2,w,ht);
        if(!new Rectangle(Point.Empty,area).Contains(rect)||!ClearOfText(rect,hits,tags))return Rectangle.Empty;
        return rect;
    }
    // Keep each quote inside its own row or cell. Long names leave less room,
    // so measure the actual text (including shard and stale-price markers).
    static Rectangle InlinePrice(Graphics g,Rectangle slot,string value,Color color,Brush back,Size area,List<Hit> hits,List<Rectangle> tags,bool compact=false){
        if(slot.Width<=0||slot.Height<=0||!new Rectangle(Point.Empty,area).Contains(slot))return Rectangle.Empty;
        int max=Math.Max(12,(int)Math.Round(slot.Height*.54));
        int min=Math.Max(10,(int)Math.Round(slot.Height*(compact?.32:.37)));
        for(int size=max;size>=min;size--){
            using(var font=FontPx(size,true)){
                int width=(int)Math.Ceiling(g.MeasureString(value,font).Width)+Math.Max(2,compact?size/5:size/2);
                if(width>slot.Width)continue;
                int height=Math.Min(slot.Height,(int)Math.Ceiling(size*1.64));
                var rect=new Rectangle(slot.Right-width,slot.Top+(slot.Height-height)/2,width,height);
                if(!ClearOfText(rect,hits,tags))continue;
                g.FillRectangle(back,rect);
                using(var pen=new Pen(color,Math.Max(1,size/16)))g.DrawRectangle(pen,rect);
                Write(g,value,font,color,rect);
                return rect;
            }
        }
        return Rectangle.Empty;
    }
    public static int Render(Graphics g,Size area,Book book,List<Hit> hits,string info,bool caption,List<Rectangle> obstacles=null,Action<Hit,Rectangle> inline=null,Action<string,Rectangle> banner=null,Action<Hit,Rectangle> onDash=null){
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        int fs=Math.Max(14,Math.Min(42,(int)Math.Round(area.Height/58.0)));
        // Reserve unread frames too, including while later OCR passes are pending.
        var used=hits.Select(h=>h.Bounds).ToList();
        if(obstacles!=null)used=used.Union(obstacles).ToList();
        foreach(var h in hits.Where(it=>!it.Slot.IsEmpty)){
            var row=Rectangle.FromLTRB(h.Bounds.Left-area.Height/24,h.Slot.Top,
                Math.Max(h.Bounds.Right,h.Slot.Right),h.Slot.Bottom);
            used.Add(row);
        }
        for(int i=0;i<used.Count;i++)used[i]=Rectangle.Inflate(used[i],2,2);
        int placed=0,marked=0;
        using(var f=FontPx(fs,true))
        using(var small=FontPx(Math.Max(13,fs*.78f),true))
        using(var back=new SolidBrush(Palette.Ink)){
            var overflow=new List<Hit>();
            var unpriced=new List<Hit>();
            var tags=new List<Rectangle>();
            foreach(var h in hits.OrderByDescending(z=>!z.Slot.IsEmpty).ThenByDescending(z=>z.ColorMatch)){
                Quote q=book.Get(h.Item);
                if(q==null){unpriced.Add(h);continue;}
                string val=Value(book,q);
                if(!h.Slot.IsEmpty){
                    var tag=InlinePrice(g,h.Slot,val,q.Border,back,area,hits,tags);
                    // Keep the currency and age marker even in narrow cells.
                    if(tag.IsEmpty)tag=InlinePrice(g,h.Slot,val.Replace(" ",""),q.Border,back,area,hits,tags,true);
                    // Only the exchange provides a fallback area in the item icon.
                    if(tag.IsEmpty&&!h.Icon.IsEmpty)tag=InlinePrice(g,h.Icon,val.Replace(" ",""),q.Border,back,area,hits,tags,true);
                    if(tag.IsEmpty)continue;
                    tags.Add(tag);
                    if(inline!=null)inline(h,tag);
                    used.Add(Rectangle.Inflate(tag,2,2));
                    placed++;
                    continue;
                }
                int w=(int)g.MeasureString(val,f).Width+fs;
                int ht=(int)Math.Ceiling(fs*1.7);
                var pick=Adjacent(h.Bounds,w,ht,Math.Max(5,fs/2),area,used);
                if(pick.IsEmpty){overflow.Add(h);continue;}
                placed++;
                tags.Add(pick);
                used.Add(Rectangle.Inflate(pick,2,2));
                Color c=q.Border;
                g.FillRectangle(back,pick);
                using(var pen=new Pen(c,Math.Max(1,fs/14)))g.DrawRectangle(pen,pick);
                Write(g,val,f,c,pick);
            }
            // When another drop blocks all adjacent slots, include its name in the callout.
            foreach(var h in overflow){
                Quote q=book.Get(h.Item);
                if(q==null)continue;
                string text=h.Item.Name+"  ·  "+Value(book,q);
                int w=(int)Math.Ceiling(g.MeasureString(text,small).Width)+fs;
                var pick=FindSpace(h.Bounds,w,(int)(fs*1.55),4,area,used);
                if(pick.IsEmpty)continue;
                used.Add(Rectangle.Inflate(pick,2,2));placed++;
                tags.Add(pick);
                Color c=q.Border;
                g.FillRectangle(back,pick);
                using(var pen=new Pen(c,Math.Max(1,fs/14)))g.DrawRectangle(pen,pick);
                Write(g,text,small,c,pick);
            }
            // Never move a bare dash away from its item or displace a numeric price.
            using(var gray=new SolidBrush(Palette.Gray))
            foreach(var h in unpriced){
                Rectangle tag;
                if(h.Slot.IsEmpty){
                    tag=Adjacent(h.Bounds,fs*3/2,fs,Math.Max(4,fs/3),area,used);
                }else{
                    tag=InlineDash(h.Slot,fs,area,hits,tags);
                    if(tag.IsEmpty&&!h.Icon.IsEmpty)tag=InlineDash(h.Icon,fs,area,hits,tags);
                }
                if(tag.IsEmpty)continue;
                tags.Add(tag);
                used.Add(Rectangle.Inflate(tag,2,2));
                g.FillRectangle(back,tag);
                int stroke=Math.Max(2,tag.Height/10),pad=tag.Width/5;
                g.FillRectangle(gray,tag.X+pad,tag.Y+(tag.Height-stroke)/2,tag.Width-pad*2,stroke);
                marked++;
                if(onDash!=null)onDash(h,tag);
            }
            // The price tags have priority. Count only those which actually
            // fit, and use the remaining space for the summary.
            if(caption){
                string msg=String.IsNullOrEmpty(info)?Caption(hits.Any(h=>!h.Slot.IsEmpty),placed,marked,hits.Any(h=>h.Expedition)):info;
                int cw=Math.Min(area.Width-4,(int)g.MeasureString(msg,small).Width+fs*2);
                var bar=new Rectangle((area.Width-cw)/2,fs,cw,(int)(fs*1.9));
                if(!Free(bar,area,used))bar=FindSpace(bar,cw,bar.Height,4,area,used);
                if(!bar.IsEmpty){
                    g.FillRectangle(back,bar);
                    Write(g,msg,small,Palette.White,bar);
                    if(banner!=null)banner(msg,bar);
                }
            }
        }
        return placed;
    }
    // Standalone test pattern, rendered with ordinary Windows fonts and no game assets.
    public static Bitmap Pattern(Book book,bool encoded,int w,int h){
        var bmp=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(bmp)){
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.FromArgb(24,33,46));
            int fs=(int)Math.Round(h/37.0);
            string[] ids={"divine","chaos","greater-exalted-orb","perfect-exalted-orb","exalted","vaal","voranas-siege","regal-shard"};
            string[] count={"","3 x ","","","12 x ","","",""};
            using(var f=FontPx(fs,true)){
                for(int i=0;i<ids.Length;i++){
                    Item it=book.ById[ids[i]];
                    var q=book.Get(it);
                    string txt=count[i]+it.Name;
                    int width=(int)g.MeasureString(txt,f).Width+fs;
                    int height=(int)(fs*1.73);
                    var rect=new Rectangle((int)(w*(i%2==0?.30:.65)-width/2), (int)(h*(.18+(i/2)*.195+(i%2)*.075)),width,height);
                    using(var br=new SolidBrush(encoded?it.Background:Color.FromArgb(14,15,20)))g.FillRectangle(br,rect);
                    using(var pen=new Pen(encoded?(q==null?Palette.Gray:q.Border):Color.BurlyWood,Math.Max(2,h/530)))g.DrawRectangle(pen,rect);
                    Write(g,txt,f,Palette.White,rect);
                }
            }
        }
        return bmp;
    }
}
// Only the header receives clicks. The price rows keep their click-through
// layered window so that moving the board never makes a large game area inert.
sealed class BoardGrip : Form {
    public int Px;
    public bool Stale;
    public BoardGrip(){
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        BackColor=Palette.Panel;ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;
        AutoScaleMode=AutoScaleMode.None;Cursor=Cursors.SizeAll;
        SetStyle(ControlStyles.StandardDoubleClick,true);
    }
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000080;return p;}}
    protected override void WndProc(ref Message m){
        if(m.Msg==0x21){m.Result=(IntPtr)3;return;} // MA_NOACTIVATE, still deliver the click
        base.WndProc(ref m);
    }
    protected override void OnPaint(PaintEventArgs e){
        if(Px<1)return;
        var g=e.Graphics;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        using(var dots=new SolidBrush(Palette.Green))
        using(var title=PaintLabels.FontPx(Px,true))
        using(var hint=PaintLabels.FontPx(Px*.83f)){
            int dot=Math.Max(2,Px/6);
            for(int x=0;x<2;x++)for(int y=-1;y<=1;y++)
                g.FillEllipse(dots,Px*3/4+x*Px/3,Height/2+y*Px/3-dot/2,dot,dot);
            PaintLabels.Write(g,Stale?"行情已過期":"常駐價目表",title,Stale?Palette.Gold:Palette.White,
                new Rectangle(Px*3/2,0,Px*6,Height));
            PaintLabels.Write(g,"拖曳移動",hint,Palette.Dim,new Rectangle(Width-Px*5,0,Px*5,Height));
        }
    }
}
class PinBoard : Form {
    Book book;
    List<Item> items;
    int px;
    public IntPtr Target;
    internal readonly BoardGrip Grip=new BoardGrip();
    public event Action PositionChanged;
    Rectangle gameArea;
    const int ScaleMax=1000000;
    Point? anchor;
    Point offset,dragOrigin;
    bool dragging;
    public string SavedPosition {get{return anchor.HasValue?anchor.Value.X.ToString(Book.Inv)+","+anchor.Value.Y.ToString(Book.Inv):"default";}}
    public void Restore(string[] prefs){
        anchor=null;
        if(prefs.Length<8)return;
        var fields=prefs[7].Split(',');
        int x,y;
        if(fields.Length==2&&Int32.TryParse(fields[0],out x)&&Int32.TryParse(fields[1],out y)
            &&x>=0&&y>=0&&x<=ScaleMax&&y<=ScaleMax)anchor=new Point(x,y);
    }
    static int Ratio(int position,int span){
        return (int)Math.Round(position*(double)ScaleMax/Math.Max(1,span));
    }
    Point SavedLocation(){
        int w=gameArea.Width-Width,h=gameArea.Height-Height;
        return !anchor.HasValue?new Point(gameArea.Left+px,gameArea.Top+h/2):
            new Point(gameArea.Left+(int)Math.Round(w*(double)anchor.Value.X/ScaleMax),
                      gameArea.Top+(int)Math.Round(h*(double)anchor.Value.Y/ScaleMax));
    }
    void LocateBoard(Point pos){
        int x=Math.Max(gameArea.Left,Math.Min(pos.X,gameArea.Right-Width));
        int y=Math.Max(gameArea.Top,Math.Min(pos.Y,gameArea.Bottom-Height));
        if(Left!=x||Top!=y)Location=new Point(x,y);
        var header=new Rectangle(x,y,Width,px*5/2);
        if(Grip.Bounds!=header)Grip.Bounds=header;
    }
    internal void DropAt(Point pos){
        LocateBoard(pos);
        anchor=new Point(Ratio(Left-gameArea.Left,gameArea.Width-Width),Ratio(Top-gameArea.Top,gameArea.Height-Height));
        if(PositionChanged!=null)PositionChanged();
    }
    internal void ResetLocation(){
        anchor=null;LocateBoard(SavedLocation());
        if(PositionChanged!=null)PositionChanged();
    }
    void FinishDrag(){
        if(!dragging)return;
        dragging=false;
        Grip.Capture=false;
        if(Location!=dragOrigin)DropAt(Location);
    }
    public void Follow(){
        if(!dragging)return;
        if(!InputEdges.Down(Keys.LButton)){FinishDrag();return;}
        LocateBoard(Cursor.Position-new Size(offset));
    }
    public PinBoard(){
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        BackColor=Palette.Ink;ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;
        AutoScaleMode=AutoScaleMode.None;Opacity=.87;
        Grip.MouseDown+=(s,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            if(e.Clicks>=2){ResetLocation();return;}
            dragging=true;offset=e.Location;dragOrigin=Location;Grip.Capture=true;
        };
        Grip.MouseMove+=(s,e)=>Follow();
        Grip.MouseUp+=(s,e)=>{
            if(!dragging||e.Button!=MouseButtons.Left)return;
            LocateBoard(Cursor.Position-new Size(offset));FinishDrag();
        };
        VisibleChanged+=(s,e)=>{
            if(Visible)Grip.Show(this);
            else {FinishDrag();Grip.Hide();}
        };
    }
    protected override void Dispose(bool disposing){
        if(disposing&&!Grip.IsDisposed)Grip.Dispose();
        base.Dispose(disposing);
    }
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x080800A0;return p;}}
    public void Arrange(IntPtr target,Rectangle game,Book prices,List<string> pins){
        Target=target;book=prices;gameArea=game;
        items=pins.Where(p=>book.ById.ContainsKey(p)).Select(p=>book.ById[p]).ToList();
        px=Math.Max(12,Math.Min(32,game.Height/79));
        int height=(items.Count+2)*px*2+px;
        var desired=new Size(px*18,height);
        if(Size!=desired)Size=desired;
        LocateBoard(dragging?Location:SavedLocation());
        if(Grip.Px!=px||Grip.Stale!=book.Stale){
            Grip.Px=px;Grip.Stale=book.Stale;Grip.Invalidate();Invalidate();
        }
    }
    protected override void OnPaint(PaintEventArgs e){
        if(book==null||items==null)return;
        var g=e.Graphics;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        using(var head=PaintLabels.FontPx(px,true))
        using(var f=PaintLabels.FontPx(px))
        using(var foot=PaintLabels.FontPx(px*.9f,true))
        using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
        using(var white=new SolidBrush(Palette.White))
        using(var line=new Pen(Palette.Line,2)){
            int pos=px*5/2;
            g.DrawLine(line,px,pos,Width-px,pos);
            foreach(var it in items){
                Quote q=book.Get(it);
                using(var br=new SolidBrush(q==null?Palette.Gray:q.Border)){
                    g.FillRectangle(br,px/2,pos+px/2,Math.Max(2,px/4),px);
                    fmt.Alignment=StringAlignment.Near;
                    g.DrawString(it.Name,f,white,new RectangleF(px,pos,px*9,px*2),fmt);
                    fmt.Alignment=StringAlignment.Far;
                    g.DrawString(PaintLabels.Value(book,q),head,br,new RectangleF(px*10,pos,px*7.5f,px*2),fmt);
                }
                pos+=px*2;
            }
            g.DrawLine(line,px,pos,Width-px,pos);
            PaintLabels.Write(g,"† 舊價   * 量少   折 換算   掛 手填",foot,Palette.Dim,new Rectangle(0,pos,Width,px*2));
        }
    }
}
static class Native {
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int v);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point pt);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rectangle rect);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int max);
    public static bool Game(IntPtr hwnd,out Rectangle rect){
        rect=Rectangle.Empty;
        try {
            uint pid;
            if(hwnd==IntPtr.Zero || GetWindowThreadProcessId(hwnd,out pid)==0)return false;
            string name;
            using(var proc=Process.GetProcessById((int)pid))name=proc.ProcessName;
            if(!name.StartsWith("PathOfExile",StringComparison.OrdinalIgnoreCase)&&!name.StartsWith("POE2",StringComparison.OrdinalIgnoreCase))return false;
            var title=new StringBuilder(256);GetWindowText(hwnd,title,title.Capacity);
            if(!IsGameName(name,title.ToString()))return false;
            Point pt=Point.Empty;
            if(!GetClientRect(hwnd,out rect)||!ClientToScreen(hwnd,ref pt))return false;
            rect.Location=pt;
            return rect.Width>=640&&rect.Height>=400&&rect.Width<=9000&&rect.Height<=5000&&SystemInformation.VirtualScreen.Contains(rect);
        }catch{return false;}
    }
    internal static bool IsGameName(string name,string title){
        if(!Regex.IsMatch(name,@"^(PathOfExile|POE2)[\w.-]*$",RegexOptions.IgnoreCase)
            ||Regex.IsMatch(name,@"launcher|patcher|overlay|trade|helper",RegexOptions.IgnoreCase))return false;
        if(Regex.IsMatch(name,@"^(?:PathOfExile_?2|POE2)(?:Steam|_?x64|_?Garena|_?TW|_?EGS|_?Client)*$",RegexOptions.IgnoreCase))return true;
        return Regex.IsMatch(title.Normalize(NormalizationForm.FormKC),@"(?:Path\s*of\s*Exile|流亡黯道|POE)\s*(?:2|II)\b",RegexOptions.IgnoreCase);
    }
    public static Bitmap Once(IntPtr hwnd,Rectangle rect){
        var bmp=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppArgb);
        try{
            using(var g=Graphics.FromImage(bmp)){
                if(GetForegroundWindow()!=hwnd)throw new Exception("遊戲已切到背景");
                g.CopyFromScreen(rect.Location,Point.Empty,rect.Size,CopyPixelOperation.SourceCopy);
            }
            return bmp;
        }catch{bmp.Dispose();throw;}
    }
}
}

