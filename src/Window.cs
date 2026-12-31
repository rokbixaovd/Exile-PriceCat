using System;
using System.Drawing;
using System.Reflection;
using System.IO;
using System.Windows.Forms;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Text;
using System.Runtime.InteropServices;

namespace LootTW {
class Window : Form {
    public float ScaleUI;
    protected int D(int px){return (int)Math.Round(px*ScaleUI);}
    protected Rectangle R(int x,int y,int w,int h){return new Rectangle(D(x),D(y),D(w),D(h));}
    protected Font Face(float size=14,bool bold=false){return PaintLabels.FontPx(size*ScaleUI,bold);}
    public Window(string title,int w,int h,float testScale=0){
        Text=title;
        BackColor=Palette.Ink;
        AutoScaleMode=AutoScaleMode.None;
        using(var g=CreateGraphics())ScaleUI=Math.Min(g.DpiX/96f,Math.Min((Screen.PrimaryScreen.WorkingArea.Height-72f)/h,(Screen.PrimaryScreen.WorkingArea.Width-30f)/w));
        if(testScale>0)ScaleUI=testScale;
        Font=Face();
        StartPosition=FormStartPosition.CenterScreen; FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false; ClientSize=new Size(D(w),D(h)); ForeColor=Palette.White;
        try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch{}
    }
    protected Label L(string value,int x,int y,int w,int h,Color c,float size=14,bool bold=false) {
        var l=new Label{Text=value,Bounds=R(x,y,w,h),ForeColor=c,Font=Face(size,bold),TextAlign=ContentAlignment.MiddleLeft,
            UseMnemonic=false,AutoEllipsis=true,BackColor=BackColor};
        Controls.Add(l);return l;
    }
    protected Button B(string value,int x,int y,int w,int h,Action action,bool primary=false) {
        var b=new Button{Text=value,Bounds=R(x,y,w,h),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
            BackColor=primary?Palette.Green:Palette.Panel,ForeColor=primary?Palette.Ink:Palette.White,Font=Face(14,true),UseVisualStyleBackColor=false};
        b.FlatAppearance.BorderSize=primary?0:1;
        b.FlatAppearance.BorderColor=Palette.Line;
        b.Click+=(s,e)=>Guard(action); Controls.Add(b);return b;
    }
    protected CheckBox C(string value,int x,int y,int w,bool initial) {
        var c=new CheckBox{Text=value,Bounds=R(x,y,w,31),ForeColor=Palette.White,Checked=initial,AutoSize=false,Cursor=Cursors.Hand,Font=Face(14)};
        Controls.Add(c); return c;
    }
    protected TextBox Input(int x,int y,int w){
        var t=new TextBox{Bounds=R(x,y,w,30),Font=Face(16),BackColor=Palette.Panel,ForeColor=Palette.White,BorderStyle=BorderStyle.FixedSingle};
        Controls.Add(t);return t;
    }
    protected void Line(int y){Controls.Add(new Panel{BackColor=Palette.Line,Bounds=R(26,y,776,1)});}
    protected void Guard(Action a){try{a();}catch(Exception ex){Warn(ex.GetBaseException().Message);}}
    protected void Warn(string msg){MessageBox.Show(this,msg,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);}
}
sealed class MainWindow:Window {
    Book book;
    CheckBox pin,autoColor;
    Keys binding;
    Button choose;
    Label providers,league;
    readonly InputEdges edges=new InputEdges();
    readonly LookupInput input=new LookupInput();
    IntPtr tracked;
    long retryForeground;
    int askCount,agedCount;
    readonly PendingRead pending=new PendingRead();
    Screenshot nextText;
    bool readingText;
    sealed class Screenshot:IDisposable {
        public Bitmap Image;
        public IntPtr Handle;
        public int Round;
        public Rectangle Area;
        public long Until,Started;
        public int Shown;
        public List<Hit> Hits=new List<Hit>();
        public List<Rectangle> Boxes=new List<Rectangle>();
        public void Dispose(){if(Image!=null)Image.Dispose();}
    }
    Label market,status,clock,summary;
    Button sync,pause,last;
    TextBox search;
    DataGridView grid;
    Glass glass=new Glass();
    PinBoard board=new PinBoard();
    List<string> pins=new List<string>{"divine","chaos","greater-exalted-orb","perfect-exalted-orb","perfect-chaos-orb","annul","vaal"};
    HashSet<string> recent=new HashSet<string>();
    Timer pulse=new Timer{Interval=15},schedule=new Timer{Interval=30000};
    Stopwatch time=Stopwatch.StartNew();
    long nextBoard;
    bool busy,paused,downloading,showLast,wasOld;
    string settings=Path.Combine(Book.Dir,"preferences.txt");
    long expires;
    DateTimeOffset next,manualAfter;
    static string AppTitle {get{return "Exile PriceCat "+typeof(MainWindow).Assembly.GetName().Version.ToString(2);}}
    public MainWindow(bool testing=false,string[] testPreferences=null,float testScale=0):base(AppTitle,828,701,testing?testScale:0){
        string[] pref=testPreferences??((!testing&&File.Exists(settings))?File.ReadAllLines(settings):new string[0]);
        book=new Book(testing);wasOld=book.Stale;askCount=book.Listings.FreshCount;
        next=book.Market.Partial||book.Market.Unique.Count==0?DateTimeOffset.UtcNow:Next(book.Market.Time,DateTimeOffset.UtcNow);
        binding=Hotkey.FromSettings(pref);
        board.Restore(pref);
        board.PositionChanged+=()=>{
            try{Preferences();}
            catch(Exception e){Status("常駐價目表已移動，但未能儲存位置。"+e.GetBaseException().Message);}
        };
        var cat=new PictureBox{Bounds=R(22,5,64,62),SizeMode=PictureBoxSizeMode.Zoom,AccessibleName="Exile PriceCat"};
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("pricecat.png"))
        using(var image=Image.FromStream(stream))cat.Image=new Bitmap(image);
        cat.Disposed+=(s,e)=>cat.Image.Dispose();
        Controls.Add(cat);
        // Opaque WinForms labels must not overlap, even in their empty padding.
        var realm=L("POE 2 / 台服",98,13,145,44,Palette.Green,19,true);
        league=L(book.Market.League,255,16,265,39,Palette.Dim,14);
        if(realm.Right>league.Left)realm.Width=league.Left-realm.Left-D(8);
        B("資料與聲明",535,17,128,39,Notice);
        B("使用說明",675,17,127,39,Guide);
        Line(72);
        market=L("",26,82,597,39,Palette.White,20,true);
        clock=L("",26,122,610,28,Palette.Dim,13);
        sync=B("立即更新",650,94,152,43,()=>RefreshMarket(true),true);
        providers=L("",26,151,776,28,Palette.Dim,14);
        Line(186);
        L("查價鍵",26,195,69,38,Palette.White,15,true);
        choose=B(Hotkey.Name(binding),102,195,212,38,Customize);
        choose.AccessibleName="自訂查價鍵";
        pin=C("常駐價目表",350,199,136,pref.Length>=4&&pref[1]=="1");
        autoColor=C("同步框色檔",504,199,142,pref.Length<4||pref[2]=="1");
        if(pref.Length>=4)pins=pref[3].Split(',').Where(k=>book.ById.ContainsKey(k)).Distinct().Take(10).ToList();
        pause=B("暫停查價",651,196,151,35,Toggle);
        L("搜尋",26,247,52,29,Palette.White,14,true);
        search=Input(79,248,194);
        summary=L("",286,244,101,37,Palette.Dim,13);
        last=B("上次掉落",393,244,111,37,()=>{showLast=!showLast;search.Clear();Rows(null);});
        B("台服市集 / 掛價",515,244,144,37,Trade);
        B("重建過濾器",670,244,132,37,CreateFilter);
        grid=new DataGridView{Bounds=R(26,294,776,274),BackgroundColor=Palette.Ink,GridColor=Palette.Line,ReadOnly=true,
            BorderStyle=BorderStyle.None,RowHeadersVisible=false,AllowUserToResizeRows=false,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
            MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,EnableHeadersVisualStyles=false,
            CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None,
            ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,ColumnHeadersHeight=D(32),
            AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,ScrollBars=ScrollBars.Vertical,Font=Face(14)};
        grid.RowTemplate.Height=D(30);
        grid.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=Palette.Panel,ForeColor=Palette.Dim,SelectionBackColor=Palette.Panel,Font=Face(13,true)};
        grid.DefaultCellStyle=new DataGridViewCellStyle{BackColor=Palette.Ink,ForeColor=Palette.White,SelectionBackColor=Color.FromArgb(38,66,79),SelectionForeColor=Palette.White,Padding=new Padding(D(5),0,0,0)};
        string[] headings={"物品名稱  ·  雙擊釘選","分類","行情來源","每件崇高石","參考單價"};
        int[] widths={225,118,138,125,148};
        for(int i=0;i<5;i++)grid.Columns.Add(new DataGridViewTextBoxColumn{Name="c"+i,HeaderText=headings[i],FillWeight=widths[i],SortMode=DataGridViewColumnSortMode.NotSortable});
        Controls.Add(grid);

        L("每件框色",26,576,96,29,Palette.Dim,14,true);
        L("< 1 E",137,576,95,29,Palette.Gray,14,true);
        L("1 E 起",248,576,105,29,Palette.Green,14,true);
        L("10 E 起",370,576,105,29,Palette.Sky,14,true);
        L("100 E 起",493,576,117,29,Palette.Gold,14,true);
        L("1,000 E 起",642,576,142,29,Palette.Pink,14,true);
        Line(612);
        status=L(Reader.Available()+"。點選查價鍵可自訂按鍵。每次按下辨識一張遊戲畫面。",26,621,776,38,Palette.White,14);
        L("價格僅供參考。  — 暫無報價    † 超過 24 小時    * 成交量低    折 碎片換算    掛 手填價格",26,659,776,29,Palette.Dim,13);
        grid.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0)BeginInvoke(new Action(()=>Guard(Pin)));};
        search.TextChanged+=(s,e)=>Rows(null);
        pin.CheckedChanged+=(s,e)=>Guard(()=>{board.Hide();nextBoard=0;Preferences();
            if(pin.Checked)Status(pins.Count>0?"拖曳遊戲內價目表的標題列可移動位置，雙擊標題列可回到左側。":"請雙擊下方清單中的物品來釘選。");});
        autoColor.CheckedChanged+=(s,e)=>Guard(()=>{Preferences();if(autoColor.Checked&&!book.Stale)UpdateFilter();});
        Rows(null);
        pulse.Tick+=(s,e)=>Tick();
        schedule.Tick+=(s,e)=>CheckDue();
        if(!testing)Shown+=(s,e)=>{pulse.Start();schedule.Start();CheckDue();};
        FormClosed+=(s,e)=>{ResetGlass();pulse.Dispose();schedule.Dispose();glass.Dispose();board.Dispose();};
    }
    public static DateTimeOffset Next(DateTimeOffset loaded,DateTimeOffset now){
        return loaded.AddHours(1)>now?loaded.AddHours(1):now;
    }
    int AgedQuotes(){
        var cutoff=DateTimeOffset.UtcNow.AddHours(-24);
        return book.Market.Pricer.Values.Count(p=>p.Updated<cutoff)+book.Market.Unique.Values.Count(p=>p.Updated<=cutoff);
    }
    void CheckDue(){
        // Individual quotes can cross the 24-hour cutoff between downloads.
        // Refresh age badges and expired manual listings on every visible surface.
        if(wasOld!=book.Stale||askCount!=book.Listings.FreshCount||agedCount!=AgedQuotes()){
            var selected=Selected();
            askCount=book.Listings.FreshCount;wasOld=book.Stale;
            if(book.Stale)ResetGlass();
            else {
                board.Invalidate();
                try{glass.RefreshPrices();}
                catch(Exception e){EndLookup();Status("價籤更新失敗。"+e.GetBaseException().Message);}
            }
            Rows(selected==null?null:selected.Id);
        }
        Info();
        if(!downloading&&DateTimeOffset.UtcNow>=next)RefreshMarket(false);
    }
    void Info(){
        market.ForeColor=book.Stale?Palette.Gold:Palette.White;
        var data=book.Market;
        league.Text=data.League;
        int fragments=Book.Parts.Count(p=>!data.Values.ContainsKey(p.Key)&&data.Values.ContainsKey(p.Value));
        int freshUnique=data.Unique.Values.Count(p=>p.Updated>DateTimeOffset.UtcNow.AddHours(-24));
        int count=data.Pricer.Count+data.DatabaseCount+freshUnique;
        market.Text=book.Stale?"行情已過期，等待更新":String.Format("{0} 種行情  ＋  {1} 種折算      1 D ≈ {2} E",
            count,fragments,Book.Fmt(data.Values["divine"]));
        providers.Text="PoE Pricer TW  "+data.Pricer.Count+" 種    ·    編年史補價  "+
            (data.DatabaseRate>0?data.DatabaseCount+" 種":"待重試")+"    ·    52BD 傳奇  "+freshUnique+" 種     E 崇高石    D 神聖石";
        if(!downloading)clock.Text="成功讀取  "+book.Market.Time.LocalDateTime.ToString("MM/dd HH:mm")+"     ·     每小時更新     ·     下次檢查  "+next.LocalDateTime.ToString("MM/dd HH:mm");
    }
    void Preferences(){
        Book.Write(settings,String.Join("\r\n",PreferenceRows(binding))+"\r\n");
    }
    string[] PreferenceRows(Keys selected){
        return new[]{selected==Keys.Menu?"1":"0",pin.Checked?"1":"0",autoColor.Checked?"1":"0",
            String.Join(",",pins),"0","0",((int)selected).ToString(Book.Inv),board.SavedPosition};
    }
    void Customize(){
        ResetGlass();
        using(var dialog=new ChooseKey(binding)){
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            Book.Write(settings,String.Join("\r\n",PreferenceRows(dialog.Binding))+"\r\n");
            binding=dialog.Binding;
            choose.Text=Hotkey.Name(binding);
            Status("已儲存查價鍵 "+choose.Text+"。在遊戲中按一次即可顯示價格。");
        }
    }
    void ClearOverlay(){
        if(nextText!=null){nextText.Dispose();nextText=null;}
        glass.Dismiss();nextBoard=0;expires=0;
    }
    void EndLookup(){
        edges.Pressed(input.Holding(binding));
        pending.Cancel();input.Stop();ClearOverlay();
    }
    void ResetGlass(){EndLookup();board.Hide();edges.Reset();tracked=IntPtr.Zero;}
    void HandleAction(LookupAction action,long now){
        if(action==LookupAction.None)return;
        if(action==LookupAction.Dismiss){
            EndLookup();
            Status("已收起價籤。按 "+Hotkey.Name(binding)+" 可重新查價。");
            return;
        }
        bool starting=!pending.Active;
        pending.Begin(now);
        if(starting)input.Start(Handle);
        ClearOverlay();board.Hide();
        Remember(new List<Hit>());
        Status("正在辨識這一批物品。");
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0xff&&pending!=null&&pending.Active&&tracked!=IntPtr.Zero){
            if(Native.GetForegroundWindow()!=tracked||paused||!Enabled)ResetGlass();
            else HandleAction(input.Read(m.LParam,binding),time.ElapsedMilliseconds);
        }
        base.WndProc(ref m);
    }
    void Toggle(){
        paused=!paused;ResetGlass();
        pause.Text=paused?"恢復查價":"暫停查價";
        Status(paused?"已暫停擷取。台服行情仍會自動更新。":"遊戲中按 "+Hotkey.Name(binding)+" 查價。");
    }
    void Status(string msg){status.Text=msg;}
    Item Selected(){return grid.CurrentRow==null?null:grid.CurrentRow.Tag as Item;}
    void Pin(){
        Item it=Selected();if(it==null)return;
        if(pins.Contains(it.Id))pins.Remove(it.Id);
        else if(pins.Count<10){pins.Add(it.Id);pin.Checked=true;}
        else{Warn("最多釘選 10 項。請先雙擊已標星的物品取消釘選。");return;}
        ResetGlass();Preferences();Rows(it.Id);Status("常駐價目表已釘選 "+pins.Count+" 項。");
    }
    void Trade(){
        Item it=Selected();
        if(it==null){Warn("請先搜尋並選取一個品名。");return;}
        using(var dialog=new TradeWindow(book,it)){
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            askCount=book.Listings.FreshCount;ResetGlass();Rows(it.Id);
            Status(it.Name+(book.Listings.Peek(it)==null?" 已移除手填掛價。":" 已儲存台服掛價，有效 24 小時。"));
        }
    }
    List<Hit> Ordered(List<Hit> hits){return hits.OrderByDescending(h=>{var q=book.Get(h.Item);return q==null?-1:q.E;}).ToList();}
    void Remember(List<Hit> hits){
        var latest=new HashSet<string>(hits.Select(h=>h.Item.Id));
        if(recent.SetEquals(latest))return;
        recent=latest;if(showLast)Rows(null);
    }
    void Rows(string focus){
        agedCount=AgedQuotes();Info();var q=Book.Key(search.Text.Trim());
        last.Text=showLast?"看全部行情":"上次掉落";
        var rows=new List<DataGridViewRow>();int active=0;
        var matches=book.Catalog.Where(i=>(!showLast||recent.Contains(i.Id))&&
            (q==""||Book.Key(i.Name+" "+i.English+" "+i.Category+" "+i.Id+" "+String.Join(" ",i.FullNames)).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0));
        foreach(var entry in matches.Select(i=>new{item=i,quote=book.Get(i)}).Where(x=>showLast||q!=""||x.quote!=null||x.item.Code>=0||pins.Contains(x.item.Id))
                .OrderByDescending(x=>q!=""&&Book.Key(x.item.Name)==q).ThenByDescending(x=>x.quote==null?-1:x.quote.E)){
            var item=entry.item;var quote=entry.quote;
            var row=new DataGridViewRow{Tag=item};
            string provider=quote==null?"":quote.Provider;
            row.CreateCells(grid,(pins.Contains(item.Id)?"★  ":"")+item.Name,item.Category,provider,
                quote==null?"":Book.Fmt(quote.E),PaintLabels.Value(book,quote));
            if(quote==null){
                row.Cells[2].ToolTipText=row.Cells[4].ToolTipText=book.Stale?"行情已過期，請先更新。":"此物品暫無報價。";
            }
            else if(quote.From52BD)
                row.Cells[2].ToolTipText="52BD 台服  "+quote.Published.Value.LocalDateTime.ToString("yyyy/MM/dd HH:mm")+
                    "  ·  每小時成交量 "+quote.Volume.ToString("N0",Book.Inv);
            else if(quote.Published.HasValue)
                row.Cells[2].ToolTipText="PoE Pricer TW 更新時間  "+quote.Published.Value.LocalDateTime.ToString("yyyy/MM/dd HH:mm");
            else if(quote.Volume>0)
                row.Cells[2].ToolTipText="編年史 24 小時成交量  "+(book.Market.Supplement.Contains(item.Id)?"約 ":"")+quote.Volume.ToString("N0",Book.Inv);
            row.Height=D(30);
            row.Cells[4].Style.ForeColor=row.Cells[4].Style.SelectionForeColor=quote==null?Palette.Gray:quote.Border;
            if(quote!=null&&(quote.Older||(quote.Volume>0&&quote.Volume<5)))row.Cells[2].Style.ForeColor=Palette.Gold;
            if(focus==item.Id)active=rows.Count;
            rows.Add(row);
        }
        grid.SuspendLayout();grid.Rows.Clear();
        if(rows.Count>0){
            grid.Rows.AddRange(rows.ToArray());grid.CurrentCell=grid.Rows[active].Cells[0];
            grid.FirstDisplayedScrollingRowIndex=Math.Max(0,active-2);
        }
        grid.ResumeLayout();summary.Text=(showLast?"上次  ":q==""?"清單  ":"找到  ")+rows.Count+" 種";
    }
    internal void TestLegacy(string[] pref){
        if(binding!=Hotkey.FromSettings(pref)||pin.Checked!=(pref[1]=="1")||
            autoColor.Checked!=(pref[2]=="1")||String.Join(",",pins)!=pref[3])throw new Exception("legacy settings");
    }
    internal void TestHeader(){
        var realm=Controls.OfType<Label>().Single(c=>c.Text=="POE 2 / 台服");
        if(Controls.Cast<Control>().Any(c=>c!=league&&c.Bounds.IntersectsWith(league.Bounds))
            ||league.PreferredWidth>league.Width||realm.PreferredWidth>realm.Width
            ||league.PreferredHeight>league.Height||realm.PreferredHeight>realm.Height
           ||providers.PreferredWidth>providers.Width||providers.PreferredHeight>providers.Height)
            throw new Exception("overlapping or clipped league label at "+ScaleUI);
    }
    internal void TestRows(){
        TestHeader();
        var missing=book.All.First(i=>book.Get(i)==null);
        var row=grid.Rows.Cast<DataGridViewRow>().Single(r=>r.Tag==missing);
        if(!Equals(row.Cells[4].Value,"—")||!Equals(row.Cells[2].Value,"")||!Equals(row.Cells[3].Value,""))
            throw new Exception("compact missing price in default list");
        search.Text=missing.Name;
        if(Selected()!=missing||!Equals(grid.Rows[0].Cells[4].Value,"—"))throw new Exception("missing price in search");
        search.Text="握娜拉的圍攻";
        if(grid.Rows.Count!=1||Selected()==null||Selected().Id!="voranas-siege"||
           !Equals(grid.Rows[0].Cells[4].Value,PaintLabels.Value(book,book.Get(Selected()))))throw new Exception("Siege alias / grid");
        if(Hotkey.FromSettings(PreferenceRows(Keys.Control|Keys.F8))!=(Keys.Control|Keys.F8))
            throw new Exception("hotkey preference");
        if(Controls.OfType<CheckBox>().Count()!=2||Text!="Exile PriceCat 4.11"||Controls.OfType<PictureBox>().Single().Image==null)
            throw new Exception("branding or retired controls");
        var siege=Selected();
        search.Clear();
        Remember(new List<Hit>{new Hit{Item=siege},new Hit{Item=missing},new Hit{Item=missing}});
        showLast=true;Rows(null);
        if(grid.Rows.Count!=2||!grid.Rows.Cast<DataGridViewRow>().Any(r=>r.Tag==missing&&Equals(r.Cells[4].Value,"—")))
            throw new Exception("recent mixed");
        string before=status.Text;
        pending.Begin(1000);
        var old=new Screenshot{Round=pending.Round,Handle=Native.GetForegroundWindow(),Until=Int64.MaxValue};
        expires=7000;
        nextText=new Screenshot{Round=old.Round,Image=new Bitmap(1,1)};
        HandleAction(LookupAction.Refresh,1100);
        if(grid.Rows.Count!=0||recent.Count!=0||glass.Visible||
            expires!=0||nextText!=null||pending.Current(old.Round))throw new Exception("previous batch remained");
        Remember(new List<Hit>{new Hit{Item=book.ById["divine"]}});
        Present(old,new List<Hit>{new Hit{Item=siege}},"old callback");
        if(grid.Rows.Count!=1||Selected().Id!="divine")throw new Exception("late callback");
        var second=new Screenshot{Round=pending.Round,Handle=old.Handle,Until=Int64.MaxValue};
        HandleAction(LookupAction.Dismiss,1120);
        Present(second,new List<Hit>{new Hit{Item=siege}},"dismissed callback");
        if(pending.Active||pending.Consume(1300)||grid.Rows.Count!=1||Selected().Id!="divine")
            throw new Exception("dismissed callback");
        Remember(new List<Hit>());Status(before);
        showLast=false;Rows(null);
    }
    void UpdateFilter(){
        if(!File.Exists(Filter.Target)){Status("台服行情已更新。要使用框色，請先按「重建過濾器」。");return;}
        Status(Filter.Refresh(book,Filter.Target)?"台服數字已更新，框色檔有變更。請在遊戲內重新載入一次。":"台服行情已更新，框色未變。");
    }
    async void RefreshMarket(bool manual){
        if(downloading)return;
        if(manual&&DateTimeOffset.UtcNow<manualAfter){Status("剛剛已嘗試連線，請稍後再試。");return;}
        manualAfter=DateTimeOffset.UtcNow.AddMinutes(2);
        downloading=true;sync.Enabled=false;
        Status("正在下載台服價格，完成驗證後才會替換上次行情。");
        var report=new Progress<int>(n=>{if(!IsDisposed&&downloading)clock.Text=(n<=2?"PoE Pricer TW":n<=20?"流亡 2 編年史補價":"52BD 傳奇補價")+"     "+n+" / "+(20+UniquePrices.PageCount);});
        try{
            var data=await Task.Run(()=>Feed.Download(book,n=>((IProgress<int>)report).Report(n)));
            if(IsDisposed)return;
            var selected=Selected();
            book.Apply(data);
            next=data.Partial?DateTimeOffset.UtcNow.AddMinutes(15):Next(data.Time,DateTimeOffset.UtcNow);wasOld=book.Stale;
            ResetGlass();Rows(selected==null?null:selected.Id);Status("台服行情已更新。");
            if(autoColor.Checked)try{UpdateFilter();}catch(Exception e){Status("行情已更新，框色未同步。"+e.GetBaseException().Message);}
            if(data.Warning!="")Status(data.Warning);
        }catch(Exception e){
            next=DateTimeOffset.UtcNow.AddMinutes(15);
            if(!IsDisposed)Status("更新失敗，15 分鐘後重試。"+(book.Stale?"已停止標價。":"暫用上次台價。")+e.GetBaseException().Message);
        }finally{downloading=false;if(!IsDisposed){sync.Enabled=true;Info();}}
    }
    void CreateFilter(){
        if(book.Stale){Warn("台服資料已過期，請先更新。");return;}
        string path=Filter.DefaultSource();
        using(var file=new OpenFileDialog{Title="選擇原始 POE2 過濾器，不要選 LootTW 副本",Filter="原始過濾器或線上訂閱|*.*",InitialDirectory=String.IsNullOrEmpty(path)?Filter.GameDir:Path.GetDirectoryName(path),FileName=Path.GetFileName(path)}){
            if(file.ShowDialog(this)!=DialogResult.OK)return;
            int count=Filter.Export(book,file.FileName,Filter.Target);
            Warn("已建立 "+count+" 種品名的標色副本。請在遊戲選取並載入 "+Path.GetFileNameWithoutExtension(Filter.Filename)+"。原檔未變。");
        }
    }
    void Guide(){
        Warn("請使用無邊框或視窗模式。可沿用原本的過濾器。使用 LootTW-Conquerors-of-Wraeclast 可透過顏色加快辨識。\n\n目前查價鍵為 "+Hotkey.Name(binding)+"。點選主畫面的按鍵名稱即可更換。遊戲在前景時，每次按下讀取一張畫面，在本機辨識，顯示約 4 秒。在探險「符形組合」或交易所的物品清單中，按同一組查價鍵即可逐列顯示參考單價。長按只觸發一次。再按查價鍵會換成新一批。按其他鍵、點滑鼠或捲動滾輪即可收起價籤，移動游標或放開按鍵不會收起。按「暫停查價」可停止擷取。\n\n傳奇裝備依序查 PoE Pricer TW、編年史及 52BD 台服。52BD 只採用 24 小時內的報價。\n\nE 代表崇高石，D 代表神聖石。堆疊物品顯示每件單價。灰色「—」表示已辨識品名，暫無報價。† 表示網站報價已超過 24 小時，* 表示來源成交量低於 5。將游標移到「行情來源」可看更新時間或成交量。\n\n物品密集時，數字價格會優先顯示。放不下的缺價標記可在「上次掉落」查看。「上次掉落」的同名物品只列一筆。可使用「台服市集 / 掛價」記錄 24 小時的手填價。雙擊清單可釘選。啟用「常駐價目表」後，拖曳頂端標題列即可移動，放開自動記住位置，雙擊標題列可回到左側。框色變更後請在遊戲內重新載入過濾器。");
    }
    void Notice(){
        using(var dialog=new SourceWindow())dialog.ShowDialog(this);
    }
    void Tick(){
        var now=time.ElapsedMilliseconds;
        var hwnd=Native.GetForegroundWindow();
        if(board.Visible&&(hwnd!=board.Target||paused||!pin.Checked))board.Hide();
        if(paused||!Enabled||hwnd==IntPtr.Zero){
            if(tracked!=IntPtr.Zero)ResetGlass();
            return;
        }
        Rectangle rect;
        if(hwnd!=tracked){
            if(tracked!=IntPtr.Zero)ResetGlass();
            if(now<retryForeground)return;
            if(!Native.Game(hwnd,out rect)){retryForeground=now+160;return;}
            tracked=hwnd;edges.Reset();retryForeground=0;
        }
        if(board.Visible)board.Follow();
        if(pending.Active){
            HandleAction(input.Fallback(binding),now);
            if(expires!=0&&now>=expires)EndLookup();
        }else if(edges.Read(binding))HandleAction(LookupAction.Refresh,now);
        if(pin.Checked&&pins.Count>0&&!pending.Active&&now>=nextBoard){
            nextBoard=now+500;
            if(Native.Game(hwnd,out rect)){
                board.Arrange(hwnd,rect,book,pins);
                if(!board.Visible&&!glass.Visible&&Native.GetForegroundWindow()==hwnd)board.Show();
            }else if(board.Visible)board.Hide();
        }
        if(!pending.Active||busy)return;
        if(!pending.Consume(now)){
            if(!pending.Active){EndLookup();Status("查價等待過久，請再按一次查價鍵。");}
            return;
        }
        if(hwnd==tracked&&Native.Game(hwnd,out rect))Scan(hwnd,rect);
        else ResetGlass();
    }
    int Place(int round,IntPtr hwnd,Rectangle rect,List<Hit> hits,string msg,long until,List<Rectangle> obstacles){
        if(!pending.Current(round)||IsDisposed||Native.GetForegroundWindow()!=hwnd||paused||time.ElapsedMilliseconds>=until)return -1;
        Rectangle after;
        if(!Native.Game(hwnd,out after)||rect!=after)return -1;
        hits=Ordered(hits);
        if(book.Stale)msg="行情已過期，請先更新。";
        else if(hits.Count>0)msg=null;
        else if(String.IsNullOrEmpty(msg))return 0;
        return glass.Display(rect,book,hits,msg,obstacles);
    }
    // The fast pass runs once per accepted press. Expensive OCR can process the
    // previous bitmap in parallel, but never delays a fresh set of coded labels.
    async void Scan(IntPtr hwnd,Rectangle rect){
        busy=true;
        var frame=new Screenshot{Round=pending.Round,Handle=hwnd,Area=rect};
        bool retained=false;
        try{
            frame.Image=Native.Once(hwnd,rect);
            frame.Started=time.ElapsedMilliseconds;
            expires=frame.Until=frame.Started+4100;
            await Task.Run(()=>Reader.Borders(frame.Image,book,frame.Hits,frame.Boxes));
            if(IsDisposed||!pending.Current(frame.Round)||Native.GetForegroundWindow()!=hwnd)return;
            if(frame.Hits.Count>0)Present(frame,frame.Hits.ToList(),"");
            if(!pending.Current(frame.Round))return;
            if(nextText!=null)nextText.Dispose();
            nextText=frame;retained=true;
            if(!readingText)ReadNext();
        }catch(Exception e){if(!IsDisposed&&pending.Current(frame.Round)){EndLookup();Status("讀取畫面失敗。"+e.GetBaseException().Message);}}
        finally{if(!retained)frame.Dispose();busy=false;}
    }
    void Present(Screenshot frame,List<Hit> hits,string note){
        if(!pending.Current(frame.Round)||IsDisposed||Native.GetForegroundWindow()!=frame.Handle)return;
        if(hits.Count<frame.Shown)return;
        long now=time.ElapsedMilliseconds;
        if(now>=frame.Until){EndLookup();return;}
        if(hits.Count>frame.Shown){
            frame.Shown=hits.Count;
            expires=frame.Until=Math.Min(frame.Started+6100,now+4100);
        }
        int placed=Place(frame.Round,frame.Handle,frame.Area,hits,note,frame.Until,frame.Boxes);
        if(placed<0||!pending.Current(frame.Round))return;
        Remember(hits);
        int priced=hits.Count(h=>book.Get(h.Item)!=null);
        bool inPanel=hits.Any(h=>!h.Slot.IsEmpty);
        string panel=hits.Any(h=>h.Expedition)?"探險":"交易所";
        string count=inPanel?panel+"辨識 "+hits.Count+" 項":"上次辨識 "+hits.Count+" 堆，共 "+recent.Count+" 種";
        int missing=hits.Count-priced;
        int skipped=hits.Count-placed-glass.Dashes;
        string result=missing>0&&priced==0?"，暫無報價":"，已顯示 "+placed+" 筆價格"+(missing>0?"，"+missing+" 筆暫無報價":"");
        Status(count+result+"。"+
            (skipped>0?"有 "+skipped+" 筆空間不足，請看「上次掉落」。":"")+note);
    }
    async void ReadNext(){
        readingText=true;
        try{
            while(!IsDisposed&&nextText!=null){
                using(var frame=nextText){
                    nextText=null;
                    if(!pending.Current(frame.Round))continue;
                    try{
                        string note="";
                        var notify=new Progress<List<Hit>>(more=>Present(frame,more,""));
                        int original=frame.Hits.Count;
                        var hits=await Task.Run(()=>Reader.More(frame.Image,book,frame.Hits,frame.Boxes,out note,
                            more=>((IProgress<List<Hit>>)notify).Report(more),false,()=>!pending.Current(frame.Round)));
                        if(hits.Count!=original||hits.Count==0||note!="")Present(frame,hits,note);
                        if(pending.Current(frame.Round)&&!glass.Visible)EndLookup();
                    }catch(Exception e){
                        if(!IsDisposed&&pending.Current(frame.Round)){
                            if(!glass.Visible)EndLookup();
                            Status("文字辨識失敗。"+e.GetBaseException().Message);
                        }
                    }
                }
            }
        }finally{readingText=false;}
    }
}
}



