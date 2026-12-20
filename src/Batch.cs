using System;
using System.Collections.Generic;
using System.Linq;

namespace Garden {
    internal enum Step { Opening, Previewed, Removed, Star, Kept, Unknown }
    internal interface IPage {
        bool IsProtected {get;}
        bool IsStarred {get;}
        void Unfollow(bool protectStars);
        void Close();
    }
    internal class Batch {
        public readonly string[] Targets;
        public readonly int Seconds;
        public readonly bool Stars;
        public readonly HashSet<string> Keep;
        public readonly List<string> Inventory;
        public Batch(IEnumerable<string> inventory,IEnumerable<string> selected,HashSet<string> keep,int limit,int seconds,bool stars) {
            Guard.Require(seconds>=1 && seconds<=600,"间隔应为 1 到 600 秒。");
            Seconds=seconds; Stars=stars; Keep=new HashSet<string>(keep); Inventory=inventory.ToList();
            Targets=Rules.Plan(Inventory,selected,Keep,limit).ToArray();
            Guard.Require(Targets.Length>0,"请先勾选可以处理的账号。");
        }
        public void Run(Contacts client,RunControl gate,bool live,Action<string,Step> report) {
            client.Begin(Inventory);
            Execute(gate,live,report,name=>{
                string alias=client.Open(name,Inventory);
                if(Rules.Protected(Keep,name,alias)) return null;
                return AccountPage.Load(gate,client,name,alias,Keep);
            });
        }
        public void Execute(RunControl gate,bool live,Action<string,Step> report,Func<string,IPage> open) {
            for(int i=0;i<Targets.Length;i++) {
                gate.Check();
                string name=Targets[i];
                Rules.Authorize(name,name,Keep);
                report(name,Step.Opening);
                var page=open(name);
                gate.Check();
                if(page==null || page.IsProtected) report(name,Step.Kept);
                else if(Stars && page.IsStarred) report(name,Step.Star);
                else if(!live) report(name,Step.Previewed);
                else {
                    gate.Check();
                    try { page.Unfollow(Stars); }
                    catch { report(name,Step.Unknown); throw; }
                    report(name,Step.Removed);
                }
                gate.Check();
                if(page!=null) page.Close();
                if(i+1<Targets.Length) gate.Wait(1000*Seconds);
            }
        }
    }
}
