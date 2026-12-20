using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Automation;
using AE=System.Windows.Automation.AutomationElement;
using D=Garden.Desktop;

namespace Garden {
    // Only handles a newly opened, single-document WeChatAppEx window.
    internal class AccountPage : IPage {
        readonly RunControl gate;
        readonly Contacts contacts;
        readonly string name,alias;
        readonly HashSet<string> keep;
        readonly IntPtr h;
        readonly int pid;
        readonly string id;
        public readonly bool Star;
        public readonly bool Listed;
        public bool IsStarred {get { return Star; }}
        public bool IsProtected {get { return Listed; }}
        public static AccountPage Load(RunControl gate, Contacts contacts,string name,string alias,HashSet<string> keep) {
            var before=D.Windows("WeChatAppEx");
            contacts.History(name,alias);
            return gate.Until(delegate {
                IntPtr w=D.GetForegroundWindow();
                if(w==IntPtr.Zero || before.Contains(w) || D.Image(w)!="WeChatAppEx") return null;
                try {
                    var doc=Document(w);
                    var profile=Identify(doc,name);
                    if(profile==null || Button(doc,"已关注")==null) return null;
                    return new AccountPage(gate,contacts,w,name,alias,keep,profile);
                } catch(ElementNotAvailableException) {return null;}
            },11000,"未能核对新打开的公众号页。请关闭微信内置浏览器窗口后重试，并检查账号是否仍可访问。");
        }
        AccountPage(RunControl control,Contacts book,IntPtr hwnd,string target,string wxid,HashSet<string> blocked,WebIdentity identity) {
            gate=control; contacts=book; name=target; alias=wxid; keep=blocked;
            h=hwnd; pid=D.Pid(h); id=identity.Id;
            Star=identity.Starred; Listed=Rules.Protected(keep,name,alias,id);
        }
        static AE Document(IntPtr w) {
            if(D.Image(w)!="WeChatAppEx") return null;
            var docs=D.All(AE.FromHandle(w),ControlType.Document)
                .Where(e=>e.Current.AutomationId=="RootWebArea" && !e.Current.IsOffscreen).ToArray();
            return docs.Length==1?docs[0]:null;
        }
        static WebIdentity Identify(AE doc,string target,bool checkingResult=false) {
            object p;
            if(doc==null || !doc.TryGetCurrentPattern(ValuePattern.Pattern,out p)) return null;
            return WebIdentity.Parse(((ValuePattern)p).Current.Value,doc.Current.Name,target,checkingResult);
        }
        static AE Button(AE doc,string label) {
            var buttons=D.All(doc,ControlType.Button,label).Where(b=>b.Current.IsEnabled && !b.Current.IsOffscreen &&
                b.Current.ClassName.Contains("profile_details__extend__button")).ToArray();
            return buttons.Length==1?buttons[0]:null;
        }
        AE CheckedDoc() {
            Guard.Require(D.Pid(h)==pid,"公众号窗口已变化。");
            var doc=Document(h);
            var identity=Identify(doc,name);
            Guard.Require(identity!=null && identity.Id==id && identity.Starred==Star,"公众号页面身份或星标状态发生变化。");
            return doc;
        }
        public void Close() {
            gate.Check();
            if(D.Pid(h)!=pid || pid==0) return;
            Guard.Require(D.GetForegroundWindow()==h,"公众号窗口已失去焦点。请手动关闭资料页。");
            var doc=Document(h);
            Guard.Require(doc!=null && doc.Current.Name==name,"资料页已变化，请手动关闭窗口。");
            var window=AE.FromHandle(h);
            var buttons=D.All(window,ControlType.Button,"关闭").Where(e=>!e.Current.IsOffscreen).ToArray();
            // The outer frame and page both expose a close control. Close only the page.
            var inner=buttons.Where(b=>b.Current.BoundingRectangle.Top>window.Current.BoundingRectangle.Top+20 &&
                b.Current.BoundingRectangle.Top < doc.Current.BoundingRectangle.Top).OrderByDescending(b=>b.Current.BoundingRectangle.Top).FirstOrDefault();
            gate.BeforeInput(h);
            if(inner!=null) D.Invoke(inner);
            else {
                object pattern;
                if(!window.TryGetCurrentPattern(WindowPattern.Pattern,out pattern)) throw new Guard("请手动关闭公众号窗口。");
                ((WindowPattern)pattern).Close();
            }
            gate.Until(()=>D.Pid(h)!=pid || !D.Windows("WeChatAppEx").Contains(h) ? "ok":null,3000,
                "资料页仍在打开。请关闭微信内置浏览器后再继续。");
            contacts.Focus();
        }
        void CheckOwner() {
            contacts.Verify();
            Guard.Require(contacts.Profile(name)==alias,"通讯录所选账号已变化。");
            Rules.Authorize(name,CheckedDoc().Current.Name,keep,alias,id);
        }
        sealed class Prompt {
            public IntPtr Window;
            public AE Yes;
        }
        Prompt FindPrompt(HashSet<IntPtr> previous) {
            var front=D.GetForegroundWindow();
            bool embedded=front==h;
            if (!embedded && (previous.Contains(front) ||
                (D.Pid(front)!=pid && D.Pid(front)!=contacts.Session.Pid))) return null;
            var root=embedded ? Document(h) : AE.FromHandle(front);
            var yes=FindConfirmButton(root,embedded,name);
            return yes==null ? null : new Prompt { Window=front, Yes=yes };
        }
        // This matcher is shared by execution and the read-only inspector. It never invokes controls.
        internal static AE FindConfirmButton(AE root,bool embedded,string expected) {
            if(root==null || String.IsNullOrWhiteSpace(expected)) return null;
            if(embedded && Identify(root,expected)==null) return null;
            var matches=D.All(root,ControlType.Button)
                .Where(b=>Rules.IsUnfollow(b.Current.Name) && b.Current.IsEnabled && !b.Current.IsOffscreen).ToArray();
            if(matches.Length!=1) return null;
            var yes=matches[0];
            // Both choices and the exact target must belong to the same dialog.
            var group=embedded ? TreeWalker.ControlViewWalker.GetParent(yes) : root;
            for(int depth=0;group!=null && depth<5;depth++) {
                if(embedded && (group.Current.ControlType==ControlType.Document || group.Current.AutomationId=="app")) break;
                var labels=D.All(group,ControlType.Button).Where(b=>b.Current.IsEnabled && !b.Current.IsOffscreen).Select(b=>b.Current.Name);
                var texts=D.All(group,ControlType.Text).Where(t=>!t.Current.IsOffscreen).Select(t=>t.Current.Name);
                if(Rules.MatchesDialog(expected,texts,labels)) return yes;
                if(!embedded) break;
                group=TreeWalker.ControlViewWalker.GetParent(group);
            }
            return null;
        }
        bool Changed() {
            if(D.Pid(h)!=pid || D.GetForegroundWindow()!=h) return false;
            var doc=Document(h);
            // The address may keep the original subscription flag after the page updates.
            // Check the same account and an actual profile action, never an article title.
            var profile=Identify(doc,name,true);
            if(profile==null || profile.Id!=id) return false;
            return D.All(doc,ControlType.Button,"关注").Count(b=>!b.Current.IsOffscreen && b.Current.IsEnabled &&
                b.Current.ClassName.Contains("profile_details__"))==1 &&
                !D.All(doc,ControlType.Button,"已关注").Any(b=>!b.Current.IsOffscreen);
        }
        // The only write path in the application. Never retry either invocation.
        public void Unfollow(bool protectStars) {
            gate.Check();
            Guard.Require(!Listed && !(protectStars && Star),"受保护的账号不会执行取关。");
            var previous=new HashSet<IntPtr>(D.Windows("Weixin","WeChatAppEx"));
            CheckOwner();
            AE button=Button(CheckedDoc(),"已关注");
            Guard.Require(button!=null && D.GetForegroundWindow()==h,"未找到目标页的「已关注」按钮。");
            gate.BeforeInput(h);
            CheckOwner();
            button=Button(CheckedDoc(),"已关注");
            Guard.Require(button!=null && !gate.Paused && !gate.Stopped && D.GetForegroundWindow()==h,"操作已中断，请核实当前账号。");
            D.Invoke(button);
            gate.Wait(420);
            string message="助手未点击「"+name+"」的最终确认。请检查微信弹窗，若仍在询问，可选「仍要关注」退出后重扫。";
            var next=gate.Until<object>(()=>Changed() ? (object)"done" : FindPrompt(previous),8500,message);
            if(next is Prompt) {
                gate.Check();
                CheckOwner();
                var prompt=FindPrompt(previous);
                Guard.Require(prompt!=null && ((Prompt)next).Window==prompt.Window &&
                    D.GetForegroundWindow()==prompt.Window,message);
                gate.BeforeInput(prompt.Window);
                CheckOwner();
                prompt=FindPrompt(previous);
                Guard.Require(prompt!=null && ((Prompt)next).Window==prompt.Window && !gate.Paused && !gate.Stopped &&
                    D.GetForegroundWindow()==prompt.Window,message);
                D.Invoke(prompt.Yes);
                gate.Wait(500);
                gate.Until(()=>Changed()?"ok":null,12000,"已向微信提交「"+name+"」的取关确认，但未能核实结果。请在微信检查关注状态，工具不会重复提交。");
            }
        }
    }
}
