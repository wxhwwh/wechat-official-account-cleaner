using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using AE = System.Windows.Automation.AutomationElement;

namespace Garden {
    internal static class Desktop {
        private delegate bool EnumProc(IntPtr hwnd, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder b, int len);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr h, int how);
        [DllImport("user32.dll")] internal static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out System.Drawing.Point point);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(System.Drawing.Point pt);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr h,int flag);
        [DllImport("user32.dll")] internal static extern void mouse_event(uint flags,int dx,int dy,int data,UIntPtr extra);
        [DllImport("user32.dll")] internal static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h,int id);
        public static int Pid(IntPtr h) { int id; GetWindowThreadProcessId(h,out id); return id; }

        public static string Title(IntPtr h) {
            var s = new StringBuilder(256);
            GetWindowText(h, s, 256);
            return s.ToString();
        }
        public static string Image(IntPtr h) {
            int pid;
            if (GetWindowThreadProcessId(h, out pid)==0) return "";
            try { using (var p=Process.GetProcessById(pid)) return p.ProcessName; }
            catch (Exception) { return ""; }
        }
        public static List<IntPtr> Windows(params string[] images) {
            var handles = new List<IntPtr>();
            EnumWindows(delegate(IntPtr h, IntPtr data) {
                if (IsWindowVisible(h) && images.Contains(Image(h), StringComparer.OrdinalIgnoreCase)) handles.Add(h);
                return true;
            }, IntPtr.Zero);
            return handles;
        }
        public static IntPtr MainWindow() {
            var windows = Windows("Weixin").Where(h=>Title(h)=="微信" || Title(h)=="Weixin")
                .Where(h=>AE.FromHandle(h).Current.ClassName=="mmui::MainWindow").ToList();
            if (windows.Count!=1) throw new InvalidOperationException(windows.Count==0
                ? "未找到可识别的微信主窗口。请登录电脑版微信，显示主窗口并打开通讯录。"
                : "检测到多个微信主窗口，请只保留需要整理的一个。");
            return windows[0];
        }
        public static AE ById(AE parent, string id) {
            return parent == null ? null : parent.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AE.AutomationIdProperty,id));
        }
        public static AE[] All(AE parent, ControlType type, string name=null, TreeScope scope=TreeScope.Descendants) {
            if (parent==null) return new AE[0];
            Condition c=new PropertyCondition(AE.ControlTypeProperty,type);
            if (name!=null) c=new AndCondition(c, new PropertyCondition(AE.NameProperty, name));
            return parent.FindAll(scope,c).Cast<AE>().ToArray();
        }
        public const string ContactId="primary_table_.contact_list";
        public const string DisplayId="right_v_view.nickname_button_view.display_name_text";
        public const string AliasId="right_v_view.user_info_center_view.basic_line_view.ProfileTextView";
        public const string BrandId="content_v_view.ProfileResizeVBoxView.detail_content_host.detail_center_v_view.detail_derived_content_view.section_shell.brand_view";
        public static void Invoke(AE el) {
            object pattern;
            if(el==null || !el.Current.IsEnabled || el.Current.IsOffscreen ||
                !el.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))
                throw new InvalidOperationException("微信控件不可用，请检查窗口。");
            ((InvokePattern)pattern).Invoke();
        }
    }
}
