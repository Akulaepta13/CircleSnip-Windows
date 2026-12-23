using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class FixtureFocus {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern void mouse_event(int f,int x,int y,int d,IntPtr e);
    internal static void Activate(IntPtr window,Point? target=null){
        if(GetForegroundWindow()==window)return;
        var old=Cursor.Position;
        var point=target??new Point(750,360);
        if(WindowFromPoint(point)!=window || Control.MouseButtons!=MouseButtons.None)return;
        Cursor.Position=point;
        if(WindowFromPoint(Cursor.Position)==window){
            mouse_event(2,0,0,0,IntPtr.Zero);mouse_event(4,0,0,0,IntPtr.Zero);
        }
        Cursor.Position=old;
    }
}
