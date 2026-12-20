using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
namespace Garden {
    internal class Account : INotifyPropertyChanged {
        public event PropertyChangedEventHandler PropertyChanged;
        public Action OnSelect;
        public string Name {get;private set;}
        public string Initial {get;private set;}
        public string Shade {get;private set;}
        public string Ink {get;private set;}
        public bool Duplicate;
        public bool Locked;
        public Step? Outcome;
        bool selected;
        public bool Selected {
            get {return selected;}
            set {
                bool next=Enabled && value;
                if(selected==next) return;
                selected=next; Refresh();
                if(OnSelect!=null) OnSelect();
            }
        }
        public bool Skip {get{return Duplicate || Rules.Unavailable(Name) || Outcome==Step.Removed || Outcome==Step.Unknown;}}
        public bool Enabled { get{return !Skip && !Locked && Outcome!=Step.Kept;} }
        public string Status {get{
            if(Outcome==Step.Unknown) return "待核实";
            if(Outcome==Step.Removed) return "已取关";
            if(Rules.Unavailable(Name)) return "账号不可用";
            if(Duplicate) return "重名，已跳过";
            if(Locked) return "";
            if(Outcome==Step.Kept) return "命中白名单";
            if(Outcome==Step.Star) return "已跳过星标";
            if(Outcome==Step.Previewed) return "试运行通过";
            if(Outcome==Step.Opening) return "核对中";
            return "";
        }}
        public string StatusColor { get{return Outcome==Step.Unknown?"#BF3832": Outcome==Step.Previewed?"#087F69":"#6E8189";} }
        public string Action {get{return Locked?"已保护  ✓":"加白名单";}}
        public string ActionColor {get{return Locked?"#087F69":"#697E83";}}
        public Visibility CanProtect {get{return Skip?Visibility.Hidden:Visibility.Visible;}}
        public Account(string name,bool duplicate) {
            Name=name; Duplicate=duplicate;
            Initial=new StringInfo(Name).SubstringByTextElements(0,1).ToUpperInvariant();
            var ix=(int)(((uint)Name.GetHashCode())%5);
            Shade=new[]{"#E6F4EC","#F2EDFC","#EAF0FC","#FFF1E3","#E4F4F5"}[ix];
            Ink=new[]{"#237453","#7952A3","#4768A5","#B56822","#227580"}[ix];
        }
        public void Refresh() {
            if(!Enabled) selected=false;
            if(PropertyChanged!=null) PropertyChanged(this,new PropertyChangedEventArgs(""));
        }
        public override string ToString(){return Name;}
    }
}
