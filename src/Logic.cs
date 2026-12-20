using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;

namespace Garden {
    internal class Guard : Exception {
        public Guard(string message) : base(message) {}
        public static void Require(bool ok, string message) { if (!ok) throw new Guard(message); }
    }

    internal static class Rules {
        public static int Header(string text) {
            var m=Regex.Match(text??"", @"^(?:公众号(?:、服务号)?|服务号、公众号)\s*[(（]?([0-9]{1,5})[）)]?$");
            return m.Success ? Int32.Parse(m.Groups[1].Value) : -1;
        }
        // All comparisons that authorize an action are exact. Only exclusions use folding.
        public static string Key(string s) {
            return Regex.Replace((s??"").Normalize(NormalizationForm.FormKC),@"[\s\p{Cf}]+","").ToUpperInvariant();
        }
        public static HashSet<string> Keys(IEnumerable<string> names) {
            return new HashSet<string>(names.Select(Key).Where(k=>k.Length>0));
        }
        public static bool Protected(HashSet<string> keys, params string[] ids) {
            return ids.Any(s=>!String.IsNullOrWhiteSpace(s) && keys.Contains(Key(s)));
        }
        public static bool Unavailable(string name) {
            string n=Key(name);
            return n.Length==0 || n=="该账号已注销" || n=="该帐号已注销" || n=="已注销的公众号" ||
                n=="该账号已封禁" || n=="该帐号已封禁";
        }
        public static List<string> Plan(IList<string> inventory, IEnumerable<string> selected, HashSet<string> keep, int limit) {
            Guard.Require(limit>0 && limit<=9999,"每批数量应为 1 到 9999。");
            var requested=new HashSet<string>(selected);
            var counts=inventory.GroupBy(Key).ToDictionary(g=>g.Key,g=>g.Count());
            return inventory.Where(s=>requested.Contains(s) && !Unavailable(s) && counts[Key(s)]==1 && !Protected(keep,s))
                .Take(limit).ToList();
        }
        public static void Authorize(string expected, string actual, HashSet<string> keep, params string[] ids) {
            Guard.Require(!String.IsNullOrWhiteSpace(expected) && actual==expected, "账号名称不一致，已停止。");
            Guard.Require(!Protected(keep,expected) && !Protected(keep,ids),"命中白名单，已停止。");
        }
        public static bool Confirmation(string text, string name) {
            if (String.IsNullOrWhiteSpace(name) || String.IsNullOrEmpty(text)) return false;
            string quoted=Regex.Escape(name);
            string wrapped="(?:“"+quoted+"”|「"+quoted+"」|\""+quoted+"\"|‘"+quoted+"’|『"+quoted+"』)";
            string target=@"(?:(?:公众号|服务号)?\s*"+wrapped+@"\s*|"+quoted+")";
            return Regex.IsMatch(text.Trim(),@"^(?:确定要?|是否|确认要?|你确定要?|将|即将)?(?:不再关注|取消关注)\s*"
                +target+@"(?=$|[？?。！!]|[，,](?:你|您|将|以后|不|该)|后(?:你|[，,]))");
        }
        public static bool IsUnfollow(string label) {
            return label=="不再关注" || label=="取消关注";
        }
        static readonly HashSet<string> keepLabels=new HashSet<string>(StringComparer.Ordinal) {
            "仍要关注","仍然关注","继续关注","保留关注","取消","我再想想","暂不"
        };
        public static bool MatchesDialog(string name,IEnumerable<string> texts,IEnumerable<string> buttons) {
            var labels=buttons.ToArray();
            return labels.Count(IsUnfollow)==1 && labels.Count(keepLabels.Contains)==1 &&
                   texts.Count(t=>Confirmation(t,name))==1;
        }
    }

    internal sealed class WebIdentity {
        public readonly string Id;
        public readonly bool Starred;
        const string Prefix="weixin://resourceid/SubscriptionProfile/profile.html?";
        WebIdentity(string id,bool starred) { Id=id; Starred=starred; }
        public static WebIdentity Parse(string url,string docName,string expected,bool checkingResult=false) {
            if (String.IsNullOrEmpty(url) || !url.StartsWith(Prefix,StringComparison.Ordinal) || docName!=expected) return null;
            var p=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(string item in url.Substring(Prefix.Length).Split('&')) {
                int i=item.IndexOf('=');
                if (i<1) continue;
                string key=item.Substring(0,i);
                if (p.ContainsKey(key)) return null;
                p.Add(key,Uri.UnescapeDataString(item.Substring(i+1).Replace("+"," ")));
            }
            if (!p.ContainsKey("userName") || String.IsNullOrWhiteSpace(p["userName"]) ||
                !p.ContainsKey("showName") || p["showName"]!=expected ||
                !p.ContainsKey("subscribed") || (p["subscribed"]!="1" && !(checkingResult && p["subscribed"]=="0")) ||
                !p.ContainsKey("isStar") || (p["isStar"]!="0" && p["isStar"]!="1")) return null;
            return new WebIdentity(p["userName"],p["isStar"]=="1");
        }
    }

    internal sealed class Book {
        public readonly List<string> Names=new List<string>();
        public readonly int Expected;
        public Book(int expected) { Expected=expected; }
        public int Append(IList<string> page) {
            if (page.Count==0) return 0;
            int overlap=Math.Min(page.Count,Names.Count);
            while (overlap>0 && !Names.Skip(Names.Count-overlap).SequenceEqual(page.Take(overlap))) overlap--;
            Guard.Require(Names.Count==0 || overlap>0,"两屏之间出现跳行。请把微信窗口拉高，保持鼠标静止并重新扫描。");
            Names.AddRange(page.Skip(overlap));
            Guard.Require(Names.Count<=Expected,"列表顺序或数量发生变化，请重新扫描。");
            return page.Count-overlap;
        }
        public void Check() {
            Guard.Require(Names.Count==Expected,"只核对到 "+Names.Count+" / "+Expected+" 个账号，请展开「公众号、服务号」后重新扫描。");
        }
    }

    internal sealed class RunControl {
        public volatile bool Paused=false;
        public volatile bool Stopped;
        public void Check() {
            while(Paused && !Stopped) Thread.Sleep(35);
            if (Stopped) throw new OperationCanceledException();
        }
        public void BeforeInput(IntPtr foreground) {
            Check();
            Guard.Require(Desktop.GetForegroundWindow()==foreground,"前台窗口已变化，已停止。");
        }
        public void Wait(int ms) {
            while(ms>0) { Check(); int n=Math.Min(ms,35); Thread.Sleep(n); ms-=n; }
            Check();
        }
        public T Until<T>(Func<T> check,int ms,string fail) where T:class {
            var watch=Stopwatch.StartNew();
            while(true) {
                watch.Stop(); Check(); watch.Start();
                var value=check();
                if (value!=null) return value;
                if(watch.ElapsedMilliseconds>=ms) throw new Guard(fail);
                Thread.Sleep(120);
            }
        }
    }

    internal static class Store {
        public static readonly string PathName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WeixinGarden","白名单.txt");
        public static List<string> Read(string file) {
            if (!File.Exists(file)) return new List<string>();
            return File.ReadAllLines(file,new UTF8Encoding(false,true)).Select(n=>n.Trim()).Where(n=>n.Length!=0).Distinct().ToList();
        }
        public static void Save(string file,IEnumerable<string> items) {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllLines(temp,items.OrderBy(x=>x).ToArray(),new UTF8Encoding(true));
                if(File.Exists(file)) File.Replace(temp,file,null); else File.Move(temp,file);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }
}
