using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LootTW {
// A layered window receives a finished frame before it becomes visible.
// Windows retains the image between updates, including during repaints.
sealed class Glass : NativeWindow, IDisposable {
    const int Popup=unchecked((int)0x80000000);
    const int Layered=0x80000, NoActivate=0x8000000, Transparent=0x20, ToolWindow=0x80, Topmost=8;
    const int Hide=0, ShowNoActivate=4;
    const uint Alpha=2;
    Rectangle bounds;
    Book prices;
    List<Hit> current;
    string info;
    List<Rectangle> reserved;

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapHeader {
        public uint Size;
        public int Width, Height;
        public ushort Planes, Bits;
        public uint Compression, ImageSize;
        public int XPixelsPerMeter, YPixelsPerMeter;
        public uint Colors, Important;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Blend {
        public byte Operation, Flags, Opacity, Format;
    }
    [DllImport("gdi32.dll",SetLastError=true)]
    static extern IntPtr CreateCompatibleDC(IntPtr source);
    [DllImport("gdi32.dll",SetLastError=true)]
    static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapHeader header,uint usage,out IntPtr pixels,IntPtr section,uint offset);
    [DllImport("gdi32.dll",SetLastError=true)]
    static extern IntPtr SelectObject(IntPtr dc,IntPtr bitmap);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr bitmap);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool UpdateLayeredWindow(IntPtr window,IntPtr display,ref Point position,ref Size size,
        IntPtr source,ref Point origin,uint key,ref Blend blend,uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);

    public int Dashes {get;private set;}
    public bool Visible {get{return Handle!=IntPtr.Zero && IsWindowVisible(Handle);}}
    public void Dismiss(){
        if(Visible)ShowWindow(Handle,Hide);
        Dashes=0;
        prices=null;
        current=null;
        info=null;
        reserved=null;
    }
    public void RefreshPrices(){
        if(Visible && current!=null)Display(bounds,prices,current,info,reserved);
    }
    public void Dispose(){
        if(Handle!=IntPtr.Zero)DestroyHandle();
    }
    protected override void WndProc(ref Message message){
        if(message.Msg==0x14){ // WM_ERASEBKGND
            message.Result=(IntPtr)1;
            return;
        }
        base.WndProc(ref message);
    }

    public int Display(Rectangle rect,Book book,List<Hit> hits,string note,List<Rectangle> obstacles,
        Action<Bitmap> inspect=null){
        if(Handle==IntPtr.Zero){
            CreateHandle(new CreateParams{
                Style=Popup, ExStyle=Layered|NoActivate|Transparent|ToolWindow|Topmost,
                X=rect.X,Y=rect.Y,Width=rect.Width,Height=rect.Height
            });
        }
        var dc=CreateCompatibleDC(IntPtr.Zero);
        if(dc==IntPtr.Zero)throw new Win32Exception();
        IntPtr bitmap=IntPtr.Zero,previous=IntPtr.Zero;
        try{
            var header=new BitmapHeader{
                Size=(uint)Marshal.SizeOf(typeof(BitmapHeader)),Width=rect.Width,
                Height=-rect.Height,Planes=1,Bits=32
            };
            IntPtr pixels;
            bitmap=CreateDIBSection(dc,ref header,0,out pixels,IntPtr.Zero,0);
            if(bitmap==IntPtr.Zero||pixels==IntPtr.Zero)throw new Win32Exception();
            int count;
            using(var image=new Bitmap(rect.Width,rect.Height,rect.Width*4,PixelFormat.Format32bppPArgb,pixels)){
                using(var graphics=Graphics.FromImage(image)){
                    graphics.Clear(Color.FromArgb(0,0,0,0));
                    Dashes=0;
                    count=PaintLabels.Render(graphics,rect.Size,book,hits,note,true,obstacles,onDash:(hit,tag)=>Dashes++);
                }
                if(inspect!=null)inspect(image);
            }
            previous=SelectObject(dc,bitmap);
            if(previous==IntPtr.Zero)throw new Win32Exception();
            var position=rect.Location;
            var size=rect.Size;
            var origin=Point.Empty;
            var blend=new Blend{Opacity=255,Format=1};
            if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref position,ref size,dc,ref origin,0,ref blend,Alpha))
                throw new Win32Exception();
            if(!Visible)ShowWindow(Handle,ShowNoActivate);
            bounds=rect;
            prices=book;
            current=hits;
            info=note;
            reserved=obstacles;
            return count;
        }catch{
            Dismiss();
            throw;
        }finally{
            if(previous!=IntPtr.Zero)SelectObject(dc,previous);
            if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }
}
}
