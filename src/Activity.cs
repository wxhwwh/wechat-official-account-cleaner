using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace Garden {
    // A non-activating monitor keeps Weixin in focus while exposing pause and stop.
    internal sealed class Activity : IDisposable {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd,int index,int value);
        readonly Window monitor;
        readonly TextBlock label;
        readonly Button toggle;
        readonly RunControl gate;
        readonly HwndSource source;
        readonly IntPtr handle;
        readonly bool pauseKey,stopKey;
        string current;
        public Activity(Window parent,RunControl control,string start) {
            gate=control;
            label=new TextBlock {Text=start,FontSize=13,Foreground=Brushes.White,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,0,10)};
            current=start;
            handle=new WindowInteropHelper(parent).Handle;
            source=HwndSource.FromHwnd(handle);
            source.AddHook(Keys);
            pauseKey=Desktop.RegisterHotKey(handle,18,0x4000,0x77);
            stopKey=Desktop.RegisterHotKey(handle,19,0x4000,0x78);
            Rect area=SystemParameters.WorkArea;
            monitor=new Window{Width=302,Height=102,Left=area.Right-320,Top=area.Bottom-122,Topmost=true,ShowInTaskbar=false,
                ShowActivated=false,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,FontFamily=parent.FontFamily,
                Background=Brushes.Transparent,AllowsTransparency=true,Title="微信取关助手 · 运行进度"};
            monitor.SourceInitialized+=(s,e)=>{
                var m=new WindowInteropHelper(monitor).Handle;
                SetWindowLong(m,-20,GetWindowLong(m,-20)|0x08000000|0x80);
            };
            var stack=new StackPanel();stack.Children.Add(label);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal};
            var style=(Style)parent.FindResource(typeof(Button));
            toggle=new Button{Content=pauseKey?"暂停  F8":"暂停",Width=125,Height=32,Style=style,Padding=new Thickness(5),Focusable=false};
            var stop=new Button{Content=stopKey?"停止  F9":"停止",Width=125,Height=32,Style=style,Padding=new Thickness(5),Margin=new Thickness(12,0,0,0),Foreground=Brushes.Firebrick,Focusable=false};
            toggle.Click+=(s,e)=>Pause();
            stop.Click+=(s,e)=>Stop();
            buttons.Children.Add(toggle);buttons.Children.Add(stop);stack.Children.Add(buttons);
            monitor.Content=new Border{Background=new SolidColorBrush(Color.FromRgb(22,56,57)),CornerRadius=new CornerRadius(12),Padding=new Thickness(20,16,20,14),Child=stack};
            monitor.Closing+=(s,e)=>gate.Stopped=true;
            monitor.Show();
        }
        IntPtr Keys(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled) {
            if(msg==0x312 && wp.ToInt32()==18) {Pause();handled=true;}
            if(msg==0x312 && wp.ToInt32()==19) {Stop();handled=true;}
            return IntPtr.Zero;
        }
        void Pause() {
            if(gate.Stopped) return;
            gate.Paused=!gate.Paused;
            toggle.Content=(gate.Paused?"继续":"暂停")+(pauseKey?"  F8":"");
            Set(current);
        }
        void Stop() {gate.Stopped=true;Set(current);toggle.IsEnabled=false;}
        public void Set(string s) {
            current=s;
            label.Text=gate.Stopped?"正在停止，不再发出新操作…":gate.Paused?"已暂停，继续前请保持微信界面不变":s;
        }
        public void Dispose() {
            if(pauseKey) Desktop.UnregisterHotKey(handle,18);
            if(stopKey) Desktop.UnregisterHotKey(handle,19);
            source.RemoveHook(Keys);
            monitor.Close();
        }
    }
}
