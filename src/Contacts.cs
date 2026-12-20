using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using AE=System.Windows.Automation.AutomationElement;
using D=Garden.Desktop;

namespace Garden {
    internal class Session {
        public readonly IntPtr Window;
        public readonly int Pid;
        public readonly string Owner;
        public Session(IntPtr h,string owner) { Window=h; Pid=D.Pid(h); Owner=owner; }
        public void Check(IntPtr h,string owner) {
            Guard.Require(Window==h && Pid==D.Pid(h) && Owner==owner,"微信窗口或登录身份已变更，请重新扫描。");
        }
    }

    internal sealed class Contacts {
        internal class Row {
            public AE El;
            public Rect Rect;
            public string Name, Type;
            public Row(AE el) {
                El=el; Rect=el.Cached.BoundingRectangle;
                Type=el.Cached.ClassName; Name=el.Cached.Name ?? "";
            }
            public bool Item { get { return Type=="mmui::ContactsCellItemView"; } }
            public bool Group { get { return Type=="mmui::ContactsCellGroupView"; } }
        }

        internal class Page {
            public Row Header;
            public int Count=-1;
            public bool End, Collapsed;
            public readonly List<Row> Rows=new List<Row>();
            public List<string> Names { get {return Rows.Select(x=>x.Name).ToList();} }
        }

        readonly RunControl gate;
        readonly Action<string> info;
        public readonly Session Session;
        public readonly IntPtr H;
        AE root, list;
        Rect area;
        public Contacts(RunControl control, Action<string> report, Session session=null) {
            gate=control; info=report;
            H=D.MainWindow();
            if(D.IsIconic(H)) { D.ShowWindowAsync(H,9); gate.Wait(300); }
            Focus();
            root=AE.FromHandle(H);
            string owner=Owner();
            if (session!=null) session.Check(H,owner);
            Session=session??new Session(H,owner);
            list=D.ById(root,D.ContactId);
            if(list==null) {
                var button=D.All(D.ById(root,"MainView.main_tabbar"),ControlType.Button,"通讯录").SingleOrDefault();
                Guard.Require(button!=null,"请在微信主窗口点「通讯录」后重试。");
                ClickNavigation(button,"通讯录",null);
                list=gate.Until(()=>D.ById(root,D.ContactId),3600,"请将微信切换至通讯录。");
            }
            area=list.Current.BoundingRectangle;
            Guard.Require(area.Height>=360 && area.Width>=90 && !list.Current.IsOffscreen,"请拉高微信窗口并保持通讯录可见。");
        }
        string Owner() {
            var bar=D.ById(root,"MainView.main_tabbar");
            var owner=D.All(bar,ControlType.Button,null,TreeScope.Children).FirstOrDefault();
            Guard.Require(owner!=null && !String.IsNullOrEmpty(owner.Current.Name) && owner.Current.Name!="微信",
                "无法核对微信登录身份。请确认已登录并且通讯录可见。");
            return owner.Current.Name;
        }
        public void Verify() { Session.Check(H,Owner()); }
        public void Focus() {
            gate.Check();
            if(D.GetForegroundWindow()!=H) {
                D.SetForegroundWindow(H);
                gate.Wait(280);
            }
            Active();
        }
        void Active() {
            Guard.Require(D.GetForegroundWindow()==H && !D.IsIconic(H) && D.Image(H)=="Weixin",
                "微信主窗口失去焦点，已停止。请保持微信可见，运行时不要操作其他窗口。");
        }
        void PointAt(Rect r) {
            Active();
            int x=(int)(r.X+r.Width/2), y=(int)(r.Y+r.Height/2);
            Guard.Require(!r.IsEmpty && r.Width>3 && r.Height>3 && D.SetCursorPos(x,y)
                && D.GetAncestor(D.WindowFromPoint(new System.Drawing.Point(x,y)),2)==H,
                "微信控件被遮挡，请移开遮挡窗口后重试。");
        }
        // Mouse input is restricted to non-destructive Weixin navigation.
        void ClickNavigation(AE el, string expected, Rect? clip) {
            gate.Check();
            Rect r=el.Current.BoundingRectangle;
            if(clip.HasValue) r.Intersect(clip.Value);
            PointAt(r);
            Guard.Require(el.Current.Name==expected && el.Current.IsEnabled &&
                el.Current.BoundingRectangle.Contains(new Point(r.X+r.Width/2,r.Y+r.Height/2)), "通讯录已变化，请重试。");
            Active(); gate.BeforeInput(H);
            System.Drawing.Point cursor;
            Guard.Require(D.GetCursorPos(out cursor) && r.Contains(cursor.X,cursor.Y) &&
                D.GetAncestor(D.WindowFromPoint(cursor),2)==H && el.Current.Name==expected &&
                el.Current.BoundingRectangle.Contains(cursor.X,cursor.Y),"鼠标或目标已移动，已停止。");
            D.mouse_event(2|4,0,0,0,UIntPtr.Zero);
            gate.Wait(220);
        }
        void Scroll(int steps) {
            gate.Check();
            Guard.Require(list.Current.BoundingRectangle==area,"微信窗口位置发生变化，请重新扫描。");
            PointAt(area);
            gate.BeforeInput(H);
            // This list moves one notch per event, even for a multiple of WHEEL_DELTA.
            for(int k=0;k<Math.Abs(steps);k++) {
                gate.Check();
                Active();
                System.Drawing.Point cursor;
                if(!D.GetCursorPos(out cursor) || !area.Contains(cursor.X,cursor.Y)) PointAt(area);
                D.mouse_event(0x800,0,0,Math.Sign(steps)*120,UIntPtr.Zero);
                gate.Wait(12);
            }
            gate.Wait(155);
        }
        Row[] Read() {
            Active();
            var cache=new CacheRequest();
            cache.Add(AE.NameProperty); cache.Add(AE.BoundingRectangleProperty); cache.Add(AE.ClassNameProperty);
            using(cache.Activate()) {
                return D.All(list,ControlType.ListItem,null,TreeScope.Children).Select(e=>new Row(e))
                    .Where(r=>!r.Rect.IsEmpty && r.Rect.Height>0 && r.Rect.IntersectsWith(area))
                    .OrderBy(r=>r.Rect.Top).ToArray();
            }
        }
        Page Capture(bool initial) {
            var rows=Read();
            var page=new Page();
            int i=Array.FindIndex(rows,r=>r.Group && Rules.Header(r.Name)>=0);
            if(i>=0) {
                page.Header=rows[i];
                page.Count=Rules.Header(page.Header.Name);
                i++;
                if(i<rows.Length && rows[i].Group) page.Collapsed=true;
            } else {
                if(initial) return page;
                i=0;
            }
            for(;i<rows.Length;i++) {
                Row row=rows[i];
                if(row.Group) { page.End=true; break; }
                if(row.Item && !String.IsNullOrWhiteSpace(row.Name)) page.Rows.Add(row);
            }
            return page;
        }
        Page First() {
            gate.Check(); Active();
            string prev=null;
            int repeats=0;
            for(int i=0;i<150;i++) {
                Page page=Capture(true);
                if(page.Header!=null && page.Header.Rect.Top>=area.Top && page.Header.Rect.Bottom+75<=area.Bottom) {
                    if(page.Collapsed && page.Count>0) {
                        ClickNavigation(page.Header.El,page.Header.Name,area);
                        page=Capture(true);
                    }
                    Guard.Require(page.Count>=0 && (page.Count==0 || page.Rows.Count>0),
                        "请在微信通讯录中展开「公众号、服务号」，使首个账号可见。");
                    return page;
                }
                // Scroll up until the category itself is visible, including after a previous run.
                string key=String.Join("|",Read().Select(r=>r.Name+r.Rect.Y));
                if(key==prev) repeats++; else repeats=0;
                if(repeats>=3) break;
                prev=key;
                if(i==0) {
                    info("正在返回通讯录顶部…");
                    try { list.SetFocus(); } catch(InvalidOperationException) {}
                    Active(); gate.BeforeInput(H);
                    D.keybd_event(0x24,0x47,1,UIntPtr.Zero);
                    D.keybd_event(0x24,0x47,3,UIntPtr.Zero);
                    gate.Wait(310);
                } else Scroll(16);
            }
            throw new Guard("未找到「公众号、服务号」。请在「通讯录」收起群聊等分组，将公众号分组滚动到顶部后重试。");
        }
        int Step { get { return -Math.Max(1, Math.Min(8,(int)(area.Height/105))); } }
        public List<string> Scan() {
            var page=First();
            var book=new Book(page.Count);
            int stalled=0;
            for(int i=0;i<book.Expected*2+5;i++) {
                gate.Check();
                int added=book.Append(page.Names);
                info("已识别 "+book.Names.Count+" / "+book.Expected+" 个账号");
                if(page.End || book.Names.Count>=book.Expected) break;
                stalled=added==0?stalled+1:0;
                if (stalled>2) break;
                Scroll(Step);
                page=Capture(false);
            }
            book.Check();
            var again=First();
            Guard.Require(again.Count==book.Expected && again.Names.SequenceEqual(book.Names.Take(again.Rows.Count)),
                "扫描期间列表已更新，请再扫一次。");
            Verify();
            return book.Names;
        }
        public void Begin(IList<string> inventory) {
            var first=First();
            Guard.Require(first.Count==inventory.Count && first.Names.SequenceEqual(inventory.Take(first.Rows.Count)),
                "微信里的账号列表有变化，请重新扫描。");
        }
        public string Open(string name,IList<string> inventory) {
            gate.Check(); Active(); Verify();
            var known=new HashSet<string>(inventory);
            string prev=null;
            for(int i=0;i<inventory.Count*2+4;i++) {
                var page=Capture(false);
                Guard.Require(page.Rows.All(r=>known.Contains(r.Name)),"出现了清单以外的账号。请重新扫描。");
                var rows=page.Rows.Where(r=>r.Name==name).ToArray();
                Guard.Require(rows.Length<=1,"出现重名账号，已停止。");
                if(rows.Length==1) {
                    var row=rows[0];
                    Rect safe=area;
                    if(page.Header==null) {
                        double inset=row.Rect.Height*0.75;
                        safe.Y+=inset; safe.Height-=inset;
                    }
                    Rect visible=Rect.Intersect(row.Rect,safe);
                    if(visible.Height>=Math.Min(row.Rect.Height*.5,20)) {
                        ClickNavigation(row.El,name,safe);
                        return gate.Until(()=>Profile(name),3500,"无法验证公众号资料，已在操作前停止。");
                    }
                    Scroll(row.Rect.Top<safe.Top?1:-1);
                    continue;
                }
                string key=String.Join("|",page.Names);
                if(key==prev || page.End) break;
                prev=key;
                Scroll(Step);
            }
            throw new Guard("未能在当前列表中定位「"+name+"」。请重新扫描。");
        }
        public string Profile(string name) {
            var display=D.ById(root,D.DisplayId);
            if(display==null || display.Current.Name!=name || D.ById(root,D.BrandId)==null) return null;
            var alias=D.ById(root,D.AliasId);
            return alias==null?"":alias.Current.Name??"";
        }
        public void History(string name,string alias) {
            gate.Check(); Verify(); Active();
            Guard.Require(Profile(name)==alias,"已选中的账号发生变化。");
            var button=D.All(root,ControlType.Button,"查看历史消息").SingleOrDefault();
            Guard.Require(button!=null,"没有找到「查看历史消息」，请确认该账号仍可访问。");
            ClickNavigation(button,"查看历史消息",null);
        }
    }
}
