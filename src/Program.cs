using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Reflection;
using System.IO;
using System.Windows.Automation;

namespace Garden {
    internal sealed class Program {
        [STAThread]
        static void Main() {
            bool unique;
            using(var singleton=new Mutex(true,@"Local\WeixinGarden.Desktop.1",out unique)) {
                if(!unique) { MessageBox.Show("微信取关助手已在运行，请切换到已有窗口。","微信取关助手");return; }
                try {
                    var app=new Application {ShutdownMode=ShutdownMode.OnMainWindowClose};
                    var ui=new Program();
                    app.DispatcherUnhandledException+=(s,e)=>{
                        if(ui.control!=null) ui.control.Stopped=true;
                        MessageBox.Show("操作中断。请检查微信，并重新打开工具。\n"+e.Exception.GetBaseException().Message,"微信取关助手");
                        e.Handled=true;app.Shutdown(1);
                    };
                    app.Run(ui.w);
                } catch(Exception e) {
                    MessageBox.Show(e.GetBaseException().Message,"微信取关助手 · 启动失败");
                }
            }
        }

        readonly Window w;
        readonly List<Account> rows=new List<Account>();
        List<Account> shown=new List<Account>();
        List<string> white=new List<string>();
        HashSet<string> keys=Rules.Keys(new string[0]);
        Session session;
        RunControl control;
        Activity progress;
        Batch pending;
        bool editing,groupChange,busy,stale;
        T Get<T>(string name) where T:class {return (T)w.FindName(name);}
        Button B(string id){return Get<Button>(id);}
        TextBlock T(string id){return Get<TextBlock>(id);}
        TextBox X(string id){return Get<TextBox>(id);}
        CheckBox C(string id){return Get<CheckBox>(id);}
        bool Filter(string id){return Get<RadioButton>(id).IsChecked==true;}
        static Visibility V(bool b){return b?Visibility.Visible:Visibility.Collapsed;}
        static SolidColorBrush Brush(string color){return (SolidColorBrush)new BrushConverter().ConvertFromString(color);}
        bool Modal {get{return Get<Grid>("Shade").Visibility==Visibility.Visible;}}
        int Number(string id,int max) {int n;return int.TryParse(X(id).Text,out n) && n>0 && n<=max?n:0;}
        void Nudge(string id,int change,int max) {
            X(id).Text=Math.Max(1,Math.Min(max,Number(id,max)+change)).ToString();
        }
        public Program() {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml")) w=(Window)XamlReader.Load(stream);
            var area=SystemParameters.WorkArea;
            w.Height=Math.Min(area.Height-12,w.Height);w.Width=Math.Min(area.Width-12,w.Width);
            white=Store.Read(Store.PathName);
            keys=Rules.Keys(white);
            B("Scan").Click+=(s,e)=>Run(null,false);
            B("Preview").Click+=(s,e)=>Plan(false);
            B("Start").Click+=(s,e)=>Plan(true);
            B("White").Click+=(s,e)=>OpenOverlay(null);
            B("Back").Click+=(s,e)=>Dismiss();
            B("Submit").Click+=(s,e)=>Submit();
            C("Acknowledge").Checked+=(s,e)=>B("Submit").IsEnabled=true;
            C("Acknowledge").Unchecked+=(s,e)=>B("Submit").IsEnabled=editing;
            foreach(string key in new[]{"All","Protected","Chosen"}) Get<RadioButton>(key).Checked+=(s,e)=>Display();
            X("Search").TextChanged+=(s,e)=>Display();
            X("Limit").TextChanged+=(s,e)=>Totals();
            X("Interval").TextChanged+=(s,e)=>Totals();
            B("Less").Click+=(s,e)=>Nudge("Limit",-1,9999);
            B("More").Click+=(s,e)=>Nudge("Limit",1,9999);
            B("Faster").Click+=(s,e)=>Nudge("Interval",-1,600);
            B("Slower").Click+=(s,e)=>Nudge("Interval",1,600);
            B("Select").Click+=(s,e)=>SetMany(true);
            B("Clear").Click+=(s,e)=>SetMany(false);
            Get<ListBox>("Accounts").AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>{
                var b=e.OriginalSource as Button;
                if(b==null || b.Tag as string!="protect") return;
                Account item=b.DataContext as Account;
                if(item==null || item.Skip) return;
                var updated=white.Where(n=>Rules.Key(n)!=Rules.Key(item.Name)).ToList();
                if(!item.Locked) updated.Add(item.Name);
                if(SaveList(updated)) Tell(item.Locked?"已加入白名单，后续批次将跳过。":"已从白名单中移除。");
            }));
            w.PreviewKeyDown+=(s,e)=>{
                if(Modal && e.Key==System.Windows.Input.Key.Escape) {Dismiss(); e.Handled=true;}
            };
            w.Closing+=(s,e)=>{ if(control!=null) control.Stopped=true; };
#if PREVIEW
            Populate(new List<string>{"春日读书社","城市散步笔记","创意周刊","山林观察站","设计札记","有趣的实验室","夜航日志","早安咖啡","周末书房"});
            rows[0].Selected=rows[2].Selected=true;
            rows[3].Locked=true;rows[3].Refresh();
            B("Scan").IsEnabled=false;
            Tell("界面预览 · 全部为示例数据");
#endif
            Display();
        }
        void Tell(string text,bool error=false) {
            T("Notice").Text=text;
            T("Notice").ToolTip=text;
            T("Notice").Foreground=Brush(error?"#AF432B":"#496368");
            Get<System.Windows.Shapes.Ellipse>("Dot").Fill=Brush(error?"#D35D41":"#129275");
            if(progress!=null) progress.Set(text);
        }
        void Populate(List<string> names) {
            rows.Clear();
            var counts=names.GroupBy(Rules.Key).ToDictionary(g=>g.Key,g=>g.Count());
            foreach(var n in names) rows.Add(new Account(n,counts[Rules.Key(n)]!=1) {
                Locked=Rules.Protected(keys,n),OnSelect=SelectionChanged
            });
            X("Search").Clear();Get<RadioButton>("All").IsChecked=true;
            stale=false;
            Display();
        }
        void SelectionChanged() {
            if(groupChange) return;
            Totals();
            if(Filter("Chosen")) w.Dispatcher.BeginInvoke(new Action(Display),DispatcherPriority.Background);
        }
        void SetMany(bool value) {
            groupChange=true;
            foreach(var item in value?shown:rows) item.Selected=value;
            groupChange=false;
            Display();
        }
        void Display() {
            string s=X("Search").Text.Trim();
            T("Placeholder").Visibility=V(s.Length==0);
            shown=rows.Where(a=>a.Name.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0 &&
                (Filter("All") || Filter("Protected") && (a.Locked || a.Outcome==Step.Star || a.Outcome==Step.Kept) || Filter("Chosen") && a.Selected)).ToList();
            Get<ListBox>("Accounts").ItemsSource=shown;
            Get<StackPanel>("Empty").Visibility=V(shown.Count==0);
            bool empty=rows.Count==0;
            T("EmptyTitle").Text=empty?"从微信读取账号":"没有符合条件的账号";
            T("EmptyBody").Text=empty?"打开电脑版微信的「通讯录」，展开「公众号、服务号」\n点击右上角「扫描微信」，读取列表不会取关。":"请更换搜索词或切换至「全部」。";
            T("ScanLabel").Text=empty?"扫描微信":"重新扫描";
            T("WhiteLabel").Text=keys.Count==0?"白名单":"白名单  "+keys.Count;
            T("Total").Text=empty?"":rows.Count+" 个";
            T("Summary").Text=empty?"扫描后可搜索、勾选或加入白名单":"显示 "+shown.Count+" 个   ·   白名单命中 "+rows.Count(r=>r.Locked || r.Outcome==Step.Kept)+" 个   ·   重名或不可用 "+rows.Count(r=>r.Duplicate || Rules.Unavailable(r.Name))+" 个";
            Totals();
        }
        void Totals() {
            int count=rows.Count(a=>a.Selected), limit=Number("Limit",9999), delay=Number("Interval",600);
            T("Planned").Text=Math.Min(count,limit).ToString();
            T("PlanText").Text=limit==0?"每批上限请输入 1 至 9999":delay==0?"间隔请输入 1 至 600 秒":
                stale?"需要重新扫描以核对结果":count==0?"请先在左侧勾选账号":"已勾选 "+count+" 个，"+(count>limit?"按顺序取前 "+limit+" 个":"按清单顺序处理");
            B("Preview").IsEnabled=B("Start").IsEnabled=!stale && count>0 && limit>0 && delay>0 && !busy;
            B("Select").IsEnabled=shown.Any(r=>r.Enabled && !r.Selected);
            B("Clear").IsEnabled=count>0;
        }
        bool SaveList(List<string> names) {
            try {
                Store.Save(Store.PathName,names);
                white=names;keys=Rules.Keys(white);
                foreach(var r in rows) {
                    r.Locked=Rules.Protected(keys,r.Name);
                    if(r.Outcome==Step.Kept) r.Outcome=null;
                    r.Refresh();
                }
                Display();return true;
            } catch(Exception ex) {MessageBox.Show(w,ex.Message,"白名单保存失败");return false;}
        }
        void Plan(bool live) {
            if(stale || busy || Modal) return;
            var plan=new Batch(rows.Where(a=>a.Outcome!=Step.Removed).Select(a=>a.Name),rows.Where(a=>a.Selected).Select(a=>a.Name),
                keys,Number("Limit",9999),Number("Interval",600),C("Stars").IsChecked==true);
            if(live) OpenOverlay(plan); else Run(plan,false);
        }
        void OpenOverlay(Batch batch) {
            pending=batch;editing=batch==null;
            T("Caption").Text=editing?"编辑白名单":"确认取消关注 "+batch.Targets.Length+" 个账号？";
            T("Detail").Text=editing?"每行填写一个完整名称或微信号。名称在列表中锁定，微信号在打开资料页时核对。白名单仅保存在本机。":
                "间隔 "+batch.Seconds+" 秒，"+(batch.Stars?"跳过星标账号。":"包含星标账号。")+"取关后将停止接收推送，消息记录可能被清除。请确认以下清单，运行中请勿操作微信。";
            X("Editor").Visibility=V(editing);
            X("Editor").Text=editing?String.Join(Environment.NewLine,white):"";
            Get<ListBox>("Review").Visibility=V(!editing);
            Get<ListBox>("Review").ItemsSource=editing?null:batch.Targets.Select((name,i)=>(i+1)+".  "+name).ToArray();
            C("Acknowledge").Visibility=V(!editing);
            C("Acknowledge").IsChecked=false;
            B("Submit").IsEnabled=editing;
            B("Submit").Content=editing?"保存白名单":"确认取关";
            B("Submit").Background=B("Submit").BorderBrush=Brush(editing?"#087F69":"#BA4336");
            Get<Grid>("Surface").IsEnabled=false;
            Get<Grid>("Shade").Visibility=Visibility.Visible;
            if(editing) X("Editor").Focus();else B("Back").Focus();
        }
        void Dismiss() {
            pending=null;
            Get<Grid>("Shade").Visibility=Visibility.Collapsed;
            Get<Grid>("Surface").IsEnabled=true;
        }
        void Submit() {
            if(!Modal || busy) return;
            if(editing) {
                var names=X("Editor").Text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
                    .Select(t=>t.Trim()).Where(t=>t.Length!=0).GroupBy(Rules.Key).Select(g=>g.First()).ToList();
                if(SaveList(names)) {Dismiss();Tell("已保存 "+keys.Count+" 条白名单规则。");}
            } else if(pending!=null && C("Acknowledge").IsChecked==true) {
                var plan=pending;Dismiss();Run(plan,true);
            }
        }

        async void Run(Batch plan,bool live) {
#if PREVIEW
            await Task.Yield();
            Tell("界面预览不操作微信。");return;
#else
            if(busy || Modal) return;
            var gate=new RunControl();
            control=gate;busy=true;
            string kind=plan==null?"扫描":live?"取关":"试运行";
            int done=0,skipped=0;
            bool error=false;
            string result="";
            Get<Grid>("Surface").IsEnabled=false;
            Tell("正在连接微信，请勿操作鼠标和键盘…");
            try {
                progress=new Activity(w,gate,T("Notice").Text);
                var notifications=new Progress<string>(m=>{if(gate==control) Tell(m);});
                var send=new Action<string>(((IProgress<string>)notifications).Report);
                await Task.Delay(220);
                if(plan==null) {
                    Session next=null;
                    List<string> list=await Task.Run(()=>{
                        var client=new Contacts(gate,send);
                        next=client.Session;
                        return client.Scan();
                    });
                    session=next;
                    Populate(list);
                    result="扫描完成，共 "+list.Count+" 个账号。先勾选 1 个账号试运行。";
                } else {
                    Action<string,Step> report=(name,state)=>w.Dispatcher.Invoke(new Action(()=>{
                        var row=rows.Single(a=>a.Name==name);
                        row.Outcome=state;
                        if(state==Step.Opening) Tell(kind+"  "+(done+skipped+1)+" / "+plan.Targets.Length+"  ·  "+name);
                        if(state==Step.Previewed || state==Step.Removed) done++;
                        if(state==Step.Star || state==Step.Kept) {skipped++;row.Selected=false;}
                        if(state==Step.Unknown) stale=true;
                        row.Refresh();
                    }));
                    await Task.Run(()=>{
                        var book=new Contacts(gate,send,session);
                        plan.Run(book,gate,live,report);
                    });
                    result=kind+"完成  ·  "+(live?"已核实取关 ":"核对通过 ")+done+" 个，跳过 "+skipped+" 个。"+(live?"":"未更改关注状态。");
                }
            } catch(OperationCanceledException) {
                result="已停止。请检查微信中尚未关闭的页面。";error=true;
            } catch(Exception e) {
                error=true;
                result=e is ElementNotAvailableException?"微信界面已变化，请关闭资料页后重新扫描。":e.GetBaseException().Message;
            } finally {
                if(progress!=null) {progress.Dispose();progress=null;}
                control=null;busy=false;
                if(w.IsLoaded) {
                    foreach(var row in rows.Where(r=>r.Outcome==Step.Opening)) { row.Outcome=null;row.Refresh(); }
                    Get<Grid>("Surface").IsEnabled=true;
                    Display();
                    if(error && plan!=null) result=(live?"已核实取关 ":"试运行通过 ")+done+" 个。"+result;
                    if(stale) result="结果待核实，请检查微信后重新扫描。"+result;
                    Tell(result,error);
                    if(w.WindowState==WindowState.Minimized) w.WindowState=WindowState.Normal;
                    w.Topmost=true;w.Activate();w.Topmost=false;
                    if(error && (stale || result.Length>42)) MessageBox.Show(w,result,"微信取关助手",MessageBoxButton.OK,MessageBoxImage.Information);
                }
            }
#endif
        }
    }
}
