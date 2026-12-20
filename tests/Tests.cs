using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Garden {
    internal class Tests {
        static int checkedCount;
        static void Test(bool ok,string label) {
            if(!ok) throw new Exception("FAIL: "+label);
            checkedCount++;
            Console.WriteLine("OK  "+label);
        }
        static bool Reject(Action action) {
            try {action();return false;} catch(Guard){return true;}
        }
        internal sealed class Fake : IPage {
            internal int Writes,Closes;
            internal bool Fail;
            public bool IsProtected{get;set;}
            public bool IsStarred{get;set;}
            public void Close(){Closes++;}
            public void Unfollow(bool stars){Writes++;if(Fail) throw new Guard("changed");}
        }
        [STAThread]
        public static int Main() {
            try {
                Test(Rules.Header("公众号、服务号123")==123,"combined count");
                Test(Rules.Header("公众号 (30)")==30,"alternate header");
                Test(Rules.Header("群聊123")==-1 && Rules.Header("公众号消息")==-1,"exclude unrelated categories");
                var book=new Book(6);
                book.Append(new[]{"A","B","C"});
                Test(book.Append(new[]{"A","B","C"})==0,"unchanged screen");
                Test(book.Append(new[]{"B","C","D"})==1,"stitch overlap");
                Test(Reject(()=>book.Append(new[]{"F"})),"reject skipped page");
                Test(Reject(book.Check),"reject short list");
                book.Append(new[]{"C","D","D","F"}); book.Check();
                Test(String.Join("",book.Names)=="ABCDDF","duplicates preserve counts");
                Test(Reject(()=>book.Append(new[]{"F","G"})),"reject over-count");
                var keys=Rules.Keys(new[]{"银行","LogIN","ＷＸ１"});
                Test(Rules.Protected(keys,"银 行") && Rules.Protected(keys,"login","alias") && Rules.Protected(keys,"wx1"),"protected key normalization");
                var inv=new[]{"甲","银行","Aa","ＡＡ","该账号已注销","乙","丙"};
                Test(Rules.Plan(inv,inv.Reverse(),keys,2).SequenceEqual(new[]{"甲","乙"}),"ordered limit after name exclusions");
                Test(!Rules.Plan(inv,new[]{"银行","Aa","未知","该账号已注销"},keys,10).Any(),"unavailable / ambiguous / missing");
                Test(Reject(()=>Rules.Authorize("甲","甲二",keys)),"name mismatch");
                Test(Reject(()=>Rules.Authorize("甲","甲",keys,"Login")),"protected alias");
                Test(Reject(()=>Rules.Authorize("甲","甲",keys,"alias","wx1")),"protected profile id");
                Test(Rules.Confirmation("不再关注“示例A”，你将不再收到其下发的消息","示例A"),"native exact name");
                Test(Rules.Confirmation("确定要取消关注「A+B(3)」？","A+B(3)"),"escaped punctuation");
                Test(!Rules.Confirmation("不再关注“示例A”，你将不再收到消息","示例"),"prefix rejection");
                Test(!Rules.Confirmation("不再关注示例 2？","示例") && !Rules.Confirmation("不再关注公众号示例？","示例"),"unquoted prefix rejection");
                Test(!Rules.Confirmation("确定吗？","甲") && !Rules.Confirmation("确认删除“甲”？","甲"),"no generic approval");
                var prompt=new[]{"不再关注“示例服务”，你将不再收到其下发的消息"};
                var pair=new[]{"仍要关注","不再关注"};
                Test(Rules.MatchesDialog("示例服务",prompt,pair),"Weixin 4.2.1.57 keep-following label");
                Test(Rules.MatchesDialog("示例服务",prompt,new[]{"不再关注","仍然关注"}),"older label in reversed order");
                Test(!Rules.MatchesDialog("示例",prompt,pair),"reject different dialog target");
                Test(!Rules.MatchesDialog("示例服务",prompt,new[]{"取消","确定"}),"no generic dialog");
                Test(!Rules.MatchesDialog("示例服务",prompt,new[]{"不再关注"}),"no action without keep button");
                Test(!Rules.MatchesDialog("示例服务",prompt,pair.Concat(new[]{"取消关注"})),"reject ambiguous actions");
                Test(!Rules.MatchesDialog("示例服务",new string[0],pair),"no action without message");
                Test(!Rules.MatchesDialog("示例服务",prompt.Concat(prompt),pair),"reject duplicate confirmation text");
                string url="weixin://resourceid/SubscriptionProfile/profile.html?isStar=1&subscribed=1&showName="+Uri.EscapeDataString("甲乙")+"&userName=gh_sample";
                Func<string,WebIdentity> parse=u=>WebIdentity.Parse(u,"甲乙","甲乙");
                Test(parse(url).Starred && parse(url).Id=="gh_sample","verified profile");
                Test(parse(url.Replace("weixin:","https:"))==null && parse(url.Replace("SubscriptionProfile","Preview"))==null,"reject other documents");
                Test(parse(url.Replace("subscribed=1","subscribed=0"))==null && parse(url+"&userName=x")==null,"verify subscribed and unique identity");
                Test(WebIdentity.Parse(url.Replace("subscribed=1","subscribed=0"),"甲乙","甲乙",true).Id=="gh_sample","updated flag only valid for result checks");
                Test(WebIdentity.Parse(url.Replace("subscribed=1","subscribed=unknown"),"甲乙","甲乙",true)==null,"unexpected result flag blocked");
                Test(WebIdentity.Parse(url,"甲","甲乙")==null && WebIdentity.Parse(url,"其他","其他")==null,"document + query name agree");
                var gate=new RunControl();
                Action<string,Step> report=(n,s)=>{};
                Test(Reject(()=>new Batch(inv,inv,keys,0,5,true)) && Reject(()=>new Batch(inv,inv,keys,1,0,true)), "reject invalid input");
                var one=new Batch(inv,inv,keys,1,1,true);
                var f=new Fake();
                one.Execute(gate,false,report,n=>f);
                Test(f.Closes==1 && f.Writes==0,"dry run never writes");
                f.IsStarred=true;
                one.Execute(gate,true,report,n=>f);
                Test(f.Writes==0 && f.Closes==2,"star excluded");
                f.IsStarred=false;f.IsProtected=true;
                one.Execute(gate,true,report,n=>f);
                Test(f.Writes==0 && f.Closes==3,"whitelist after opening");
                f.IsProtected=false;
                one.Execute(gate,true,report,n=>f);
                Test(f.Writes==1 && f.Closes==4,"single approved action");
                var many=new Batch(inv,inv,keys,2,1,true);
                f.Fail=true;
                var steps=new List<Step>();
                Test(Reject(()=>many.Execute(gate,true,(n,s)=>steps.Add(s),n=>f)) && f.Writes==2 &&
                     steps.SequenceEqual(new[]{Step.Opening,Step.Unknown}),"no retries or next target on uncertainty");
                var interrupted=new RunControl();
                try { one.Execute(interrupted,true,report,n=>{interrupted.Stopped=true;return f;}); } catch(OperationCanceledException) {}
                Test(f.Writes==2,"stopped between open and action");
                var paused=new RunControl {Paused=true};
                var task=Task.Run(()=>paused.Check());
                Test(!task.Wait(120),"pause blocks");
                paused.Paused=false;
                Test(task.Wait(800),"resume");
                paused.Paused=true;
                var cancel=Task.Run(()=>{try{paused.Check();return false;}catch(OperationCanceledException){return true;}});
                paused.Stopped=true;
                Test(cancel.Wait(800) && cancel.Result,"stop during pause");
                string file=Path.GetFullPath(Path.Combine("build","test-"+Guid.NewGuid().ToString("N")+".txt"));
                try {
                    Store.Save(file,new[]{"甲","乙"});
                    Test(Store.Read(file).Count==2,"save exclusions");
                    Store.Save(file,new[]{"测试"});
                    Test(Store.Read(file).Single()=="测试","replace exclusions");
                } finally { if(File.Exists(file)) File.Delete(file); }
                var item=new Account("保护对象",false){Selected=true};item.Locked=true;item.Refresh();
                Test(!item.Selected && !item.Enabled,"lock deselects");
                Test(new Account("重复",true).Skip && new Account("该帐号已注销",false).Skip,"unavailable rows disabled");
                Console.WriteLine("PASS "+checkedCount);
                return 0;
            } catch(Exception e){ Console.WriteLine(e);return 1; }
        }
    }
}
