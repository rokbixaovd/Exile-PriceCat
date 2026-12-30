using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LootTW {
sealed class PendingRead {
    // Only the UI thread starts/ends a lookup. An odd ticket identifies a live
    // request. Replacing it atomically invalidates both queued and running OCR.
    volatile int ticket;
    long due;
    public int Round {get{return ticket;}}
    public bool Active {get{return (ticket&1)!=0;}}
    public bool Current(int round){return (round&1)!=0&&ticket==round;}
    public void Begin(long now){
        ticket=unchecked((ticket+1)|1);
        due=now+145;
    }
    public void Cancel(){
        if(Active)ticket=unchecked(ticket+1);
        due=0;
    }
    public bool Consume(long now){
        if(due==0||now<due)return false;
        var scheduled=due;
        due=0;
        if(now-scheduled<=600)return true;
        Cancel();
        return false;
    }
}
sealed class InputEdges {
    bool initialized;
    bool held;
    public void Reset(){initialized=false;}
    internal bool Pressed(bool down){
        bool changed=initialized&&down&&!held;
        initialized=true;
        held=down;
        return changed;
    }
    internal static bool Down(Keys key){
        return (Native.GetAsyncKeyState((int)key)&0x8000)!=0;
    }
    public bool Read(Keys binding){
        if(!Pressed(Down(binding&Keys.KeyCode)))return false;
        if(Hotkey.Modifier(binding)!=Keys.None)return true;
        Keys modifiers=Keys.None;
        if(Down(Keys.ControlKey))modifiers|=Keys.Control;
        if(Down(Keys.Menu))modifiers|=Keys.Alt;
        if(Down(Keys.ShiftKey))modifiers|=Keys.Shift;
        return Hotkey.Matches(binding,modifiers);
    }
}
enum LookupAction { None, Refresh, Dismiss }

// Observe new presses only for the lifetime of a lookup. Never suppress events,
// translate them to text, send input, or persist the state of any key.
sealed class LookupInput {
    [StructLayout(LayoutKind.Sequential)]
    struct Device {
        public ushort Page, Usage;
        public uint Flags;
        public IntPtr Target;
    }
    // x64 RAWINPUTHEADER is 24 bytes. The union is RAWMOUSE or RAWKEYBOARD.
    [StructLayout(LayoutKind.Explicit,Size=48)]
    internal struct Packet {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(28)] public ushort Buttons;
        [FieldOffset(26)] public ushort KeyFlags;
        [FieldOffset(30)] public ushort VKey;
    }
    [DllImport("user32.dll")]
    static extern bool RegisterRawInputDevices([In] Device[] devices,uint count,uint cb);
    [DllImport("user32.dll")]
    static extern uint GetRawInputData(IntPtr handle,uint command,out Packet data,ref uint cb,uint header);
    static bool Register(IntPtr target){
        uint flags=target==IntPtr.Zero?1u:0x100u; // REMOVE / INPUTSINK
        var devices=new[]{new Device{Page=1,Usage=2,Flags=flags,Target=target},
                          new Device{Page=1,Usage=6,Flags=flags,Target=target}};
        return RegisterRawInputDevices(devices,2,(uint)Marshal.SizeOf(typeof(Device)));
    }
    readonly bool[] held=new bool[256];
    bool registered;
    public bool Holding(Keys binding){return held[(int)(binding&Keys.KeyCode)];}
    public void Start(IntPtr handle){
        registered=Register(handle);
        for(int v=1;v<255;v++)held[v]=InputEdges.Down((Keys)v);
    }
    public void Stop(){
        if(registered)Register(IntPtr.Zero);
        registered=false;
        Array.Clear(held,0,held.Length);
    }
    LookupAction Change(int v,bool down,Keys binding){
        if(v<=0||v>=255||held[v]==down)return LookupAction.None;
        held[v]=down;
        if(!down)return LookupAction.None;
        if((Keys)v!=(binding&Keys.KeyCode))return LookupAction.Dismiss;
        Keys mods=Keys.None;
        if(held[(int)Keys.ControlKey])mods|=Keys.Control;
        if(held[(int)Keys.Menu])mods|=Keys.Alt;
        if(held[(int)Keys.ShiftKey])mods|=Keys.Shift;
        return Hotkey.Modifier(binding)!=Keys.None||Hotkey.Matches(binding,mods)
            ?LookupAction.Refresh:LookupAction.Dismiss;
    }
    internal LookupAction Decode(Packet p,Keys binding){
        // L/R/M, both thumb buttons, vertical/horizontal wheel. Ignore motion and releases.
        if(p.Type==0)return (p.Buttons&0x0d55)!=0?LookupAction.Dismiss:LookupAction.None;
        if(p.Type!=1)return LookupAction.None;
        int v=p.VKey;
        if(v>=0xA0&&v<=0xA5)v=0x10+(v-0xA0)/2;
        return Change(v,(p.KeyFlags&1)==0,binding);
    }
    public LookupAction Read(IntPtr handle,Keys binding){
        if(!registered)return LookupAction.None;
        Packet p;uint cb=48;
        uint n=GetRawInputData(handle,0x10000003,out p,ref cb,24);
        return n>=40&&n<=48?Decode(p,binding):LookupAction.None;
    }
    public LookupAction Fallback(Keys binding){
        if(registered)return LookupAction.None;
        for(int v=1;v<255;v++){
            if(v>=0xA0&&v<=0xA5)continue;
            var action=Change(v,InputEdges.Down((Keys)v),binding);
            if(action!=LookupAction.None)return action;
        }
        return LookupAction.None;
    }
}
static class Hotkey {
    public const Keys Default=Keys.Menu;
    public static Keys Modifier(Keys key){
        switch(key&Keys.KeyCode){
            case Keys.Menu:return Keys.Alt;
            case Keys.ControlKey:return Keys.Control;
            case Keys.ShiftKey:return Keys.Shift;
            default:return Keys.None;
        }
    }
    public static bool Valid(Keys value){
        var key=value&Keys.KeyCode;
        var modifiers=value&Keys.Modifiers;
        if((modifiers&~(Keys.Control|Keys.Alt|Keys.Shift))!=0)return false;
        if(Modifier(key)!=Keys.None)return modifiers==Keys.None;
        if(key==Keys.F4&&(modifiers&Keys.Alt)!=0)return false;
        return (key>=Keys.A&&key<=Keys.Z)||(key>=Keys.D0&&key<=Keys.D9)||
            (key>=Keys.F1&&key<=Keys.F24)||(key>=Keys.NumPad0&&key<=Keys.Divide)||
            (key>=Keys.PageUp&&key<=Keys.Down)||key==Keys.Space||key==Keys.Insert||
            key==Keys.Delete||key==Keys.Back||(key>=Keys.Oem1&&key<=Keys.Oemtilde)||
            (key>=Keys.OemOpenBrackets&&key<=Keys.OemQuotes);
    }
    public static Keys FromSettings(string[] pref){
        int saved;
        if(pref.Length>6&&Int32.TryParse(pref[6],out saved)&&Valid((Keys)saved))return (Keys)saved;
        return Default;
    }
    public static bool Matches(Keys binding,Keys modifiers){
        return (binding&Keys.Modifiers)==modifiers;
    }
    public static string Name(Keys binding){
        var parts=new List<string>();
        var key=binding&Keys.KeyCode;
        var mods=(binding&Keys.Modifiers)|Modifier(binding);
        if((mods&Keys.Control)!=0)parts.Add("Ctrl");
        if((mods&Keys.Alt)!=0)parts.Add("Alt");
        if((mods&Keys.Shift)!=0)parts.Add("Shift");
        if(Modifier(key)==Keys.None){
            string label=key>=Keys.D0&&key<=Keys.D9?((int)key-(int)Keys.D0).ToString():key.ToString();
            parts.Add(label);
        }
        return String.Join(" + ",parts);
    }
}
sealed class ChooseKey:Window {
    public Keys Binding {get;private set;}
    readonly Label keyName;
    readonly Button save;
    public ChooseKey(Keys initial):base("Exile PriceCat   /   自訂查價鍵",470,228){
        Binding=initial;
        L("按下想用的鍵或組合鍵",22,14,425,32,Palette.White,18,true);
        L("可單按 Alt、F 鍵、字母，或使用 Ctrl、Shift、Alt 組合。",22,48,430,27,Palette.Dim,14);
        keyName=L(Hotkey.Name(initial),22,84,426,58,Palette.Green,22,true);
        keyName.BackColor=Palette.Panel;
        keyName.TextAlign=System.Drawing.ContentAlignment.MiddleCenter;
        B("還原 Alt",22,166,116,39,()=>SetKey(Hotkey.Default));
        B("取消",208,166,103,39,()=>DialogResult=DialogResult.Cancel);
        save=B("儲存",323,166,125,39,()=>DialogResult=DialogResult.OK,true);
    }
    void SetKey(Keys key){
        Binding=key;
        save.Enabled=true;
        keyName.Text=Hotkey.Name(key);
    }
    protected override bool ProcessCmdKey(ref Message m,Keys keyData){
        if(keyData==Keys.Escape){DialogResult=DialogResult.Cancel;return true;}
        if(keyData==(Keys.Alt|Keys.F4)||keyData==Keys.Enter||keyData==Keys.Tab)
            return base.ProcessCmdKey(ref m,keyData);
        var key=keyData&Keys.KeyCode;
        if(Hotkey.Modifier(key)!=Keys.None)keyData=key;
        if(Hotkey.Valid(keyData))SetKey(keyData);
        else {save.Enabled=false;keyName.Text="請換一個按鍵";}
        return true;
    }
    protected override bool ProcessKeyPreview(ref Message m){
        // Printable keys and Space may be routed as ordinary key input by the focused button.
        if(m.Msg==0x100||m.Msg==0x104){
            var key=(Keys)m.WParam.ToInt32()|ModifierKeys;
            if(ProcessCmdKey(ref m,key))return true;
        }
        return base.ProcessKeyPreview(ref m);
    }
}
}
