using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;
using AE=System.Windows.Automation.AutomationElement;
using D=Garden.Desktop;

// Local diagnostic. Only reports control structure, never account or message text.
class Inspect : Form {
    TextBox body=new TextBox {Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical};
    Button refresh=new Button {Text="检查界面结构",Dock=DockStyle.Top,Height=36};
    Button scan=new Button {Text="只读试扫",Dock=DockStyle.Top,Height=36};
    Button dry=new Button {Text="只读检查前两个资料页",Dock=DockStyle.Top,Height=36,Enabled=false};
    Garden.Contacts client;
    System.Collections.Generic.List<string> names;
    Inspect() {
        Text="公众号助手 · 只读检查";
        Width=680; Height=600;
        Controls.Add(body); Controls.Add(refresh); Controls.Add(scan); Controls.Add(dry);
        dry.Click+=async (s,e)=>{
            scan.Enabled=refresh.Enabled=dry.Enabled=false;
            body.Text="核对中…";
            try {
                var g=new Garden.RunControl();
                FormClosing+=(sender,ev)=>g.Stopped=true;
                var result=new StringBuilder();
                await Task.Run(()=>{
                    var book=new Garden.Contacts(g,m=>{},client.Session);
                    var batch=new Garden.Batch(names,names,Garden.Rules.Keys(new string[0]),2,1,true);
                    batch.Run(book,g,false,(n,step)=>result.AppendLine(step.ToString()));
                });
                body.Text=result.ToString()+" 核对完成";
            } catch(Exception ex) {body.Text=ex.ToString();}
            scan.Enabled=refresh.Enabled=dry.Enabled=true;
            Activate();
        };
        scan.Click+=async (s,e)=>{
            scan.Enabled=refresh.Enabled=dry.Enabled=false;
            body.Text="正在连接…";
            var p=new Progress<string>(m=>body.Text=m);
            var g=new Garden.RunControl();
            FormClosing+=(sender,ev)=>g.Stopped=true;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            try {
                names=await Task.Run(()=>{client=new Garden.Contacts(g,((IProgress<string>)p).Report);return client.Scan();});
                int n=names.Count;
                dry.Enabled=true;
                body.Text="完成 "+n+" 个，用时 "+timer.Elapsed.TotalSeconds.ToString("F1")+" 秒";
            } catch(Exception ex){ body.Text+="  "+ex.ToString(); }
            scan.Enabled=refresh.Enabled=true;
            Activate();
        };
        refresh.Click+=(s,e)=>Read();
        Shown+=(s,e)=>Read();
    }
    static string Detail(AE x) {
        if(x==null) return "none";
        var c=x.Current;
        return c.ClassName+" ("+c.BoundingRectangle+") "+String.Join(",",x.GetSupportedPatterns().Select(p=>p.ProgrammaticName.Replace("PatternIdentifiers.Pattern","")));
    }
    async void Read() {
        refresh.Enabled=false;
        body.Text="检查中…";
        body.Text=await Task.Run(()=> {
            StringBuilder b=new StringBuilder();
            try {
                foreach(var h in D.Windows("Weixin","WeChatAppEx")) {
                    var root=AE.FromHandle(h);
                    b.AppendLine(D.Image(h)+" "+Detail(root));
                    var bar=D.ById(root,"MainView.main_tabbar");
                    if(bar!=null) {
                        b.AppendLine("bar "+Detail(bar));
                        var l=D.ById(root,D.ContactId);
                        b.AppendLine("list "+Detail(l));
                        foreach(var r in D.All(l,ControlType.ListItem,null,TreeScope.Children)) {
                            var n=r.Current.Name;
                            b.AppendLine((String.IsNullOrEmpty(n)?"-":n.StartsWith("公众号")?"HEADER":"item")+" "+Detail(r));
                        }
                        b.AppendLine("profile "+Detail(D.ById(root,D.BrandId))+" "+Detail(D.ById(root,D.DisplayId)));
                        b.AppendLine("history "+Detail(D.All(root,ControlType.Button,"查看历史消息").FirstOrDefault()));
                    }
                    if(D.Image(h)=="WeChatAppEx") foreach(var doc in D.All(root,ControlType.Document)) {
                        b.AppendLine("document "+Detail(doc)+" id="+doc.Current.AutomationId);
                        object vp;
                        if(doc.TryGetCurrentPattern(ValuePattern.Pattern,out vp))
                            b.AppendLine("profile url "+((ValuePattern)vp).Current.Value.StartsWith("weixin://resourceid/SubscriptionProfile/profile.html?"));
                        b.AppendLine("button "+Detail(D.All(doc,ControlType.Button,"已关注").FirstOrDefault()));
                        var confirm=Garden.AccountPage.FindConfirmButton(doc,true,doc.Current.Name);
                        var mismatch=Garden.AccountPage.FindConfirmButton(doc,true,doc.Current.Name+"_mismatch");
                        b.Insert(0,"Matched unfollow dialog: "+(confirm!=null && confirm.Current.Name=="不再关注")+
                            " | rejected mismatch: "+(mismatch==null)+" | button: "+Detail(confirm)+Environment.NewLine);
                    }
                }
                if(b.Length==0) b.AppendLine("没有微信窗口");
            } catch(Exception ex) { b.AppendLine(ex.ToString()); }
            return b.ToString();
        });
        refresh.Enabled=true;
    }
    [STAThread] static void Main() { Application.EnableVisualStyles(); Application.Run(new Inspect()); }
}
