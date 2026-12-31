using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Yuanjian {
 public sealed partial class InboxView {
    int section=-1;
    int Bucket(Entry entry) {
        if(!LetterRules.Sealed(entry))return 2;
        return Revisit.DueAt(entry,host.Clock.Now)?0:1;
    }
    void Mailbox(List<Entry> letters) {
        var actions=host as ILetterHost;
        if(actions==null)return;
        var groups=letters.ToLookup(Bucket);
        if(section<0)section=groups[0].Any()?0:groups[1].Any()?1:groups[2].Any()?2:0;
        var content=new StackPanel();
        var top=new DockPanel { Margin=new Thickness(0,0,0,12) };
        var write=Command("composeLetter","写给未来的自己",actions.WriteLetter);
        write.Background=Ui.Tint;write.Foreground=Ui.Green;
        write.Margin=new Thickness(0);write.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(write,Dock.Right);top.Children.Add(write);
        var heading=Ui.Title("时光信箱");heading.FontSize=22;heading.VerticalAlignment=VerticalAlignment.Center;heading.Margin=new Thickness(0);
        top.Children.Add(heading);content.Children.Add(top);
        string[] labels={"待开启","已寄出","已读"};
        string[] ids={"mailDue","mailSent","mailRead"};
        var tabs=Ui.Row();
        for(int i=0;i<3;i++) {
            int index=i;
            var b=Command(ids[i],labels[i]+"   "+groups[i].Count(),delegate {
                section=index;signature=null;RefreshQueue();
            });
            b.Style=Ui.Style("GhostButton");
            b.Margin=new Thickness(0,0,8,0);
            if(section==i) {b.Background=Ui.Tint;b.Foreground=Ui.Green;b.FontWeight=FontWeights.SemiBold;}
            tabs.Children.Add(b);
        }
        content.Children.Add(tabs);
        if(!groups[section].Any()) {
            var empty=Ui.Label(section==0?"暂无待开启的信":
                section==1?"还没有在路上的信。":"暂无已读的信");
            empty.Margin=new Thickness(3,18,0,6);
            content.Children.Add(empty);
        }
        var rows=section==2?groups[section].OrderByDescending(x=>x.Created):groups[section].OrderBy(x=>x.Plan.Date);
        foreach(var letter in rows) {
            string id=letter.Id;
            var row=new DockPanel {Margin=new Thickness(0,12,0,2)};
            var open=Command(section==1?"earlyLetter":section==0?"dueLetter":"readLetter",
                section==1?"提前拆信":section==0?"打开这封信":"重读",()=>actions.OpenLetter(id),section==0);
            open.Foreground=section==1?Ui.Muted:Ui.Green;
            open.VerticalAlignment=VerticalAlignment.Center;
            open.Margin=new Thickness(0);
            DockPanel.SetDock(open,Dock.Right);
            row.Children.Add(open);
            var icon=Ui.Icon("inbox",23,section==0?Ui.Accent:Ui.Muted);
            icon.Margin=new Thickness(3,0,14,0);icon.VerticalAlignment=VerticalAlignment.Center;
            row.Children.Add(icon);
            var dates=new StackPanel();
            var title=Ui.Label(letter.Plan.Date+"  ·  "+(section==2?"已拆阅":section==1?"约定开启":"等你拆开"));
            title.Foreground=Ui.Ink;title.FontSize=16;title.FontWeight=FontWeights.Medium;
            title.Margin=new Thickness(0,2,0,3);
            dates.Children.Add(title);
            var sub=Ui.Label(Revisit.Written(letter)+"  写下");
            sub.FontSize=13;sub.Margin=new Thickness(0);
            dates.Children.Add(sub);row.Children.Add(dates);
            content.Children.Add(new Border {BorderThickness=new Thickness(0,1,0,0),BorderBrush=Ui.Line,Child=row,Margin=new Thickness(0,10,0,0)});
        }
        list.Children.Add(new Border { Child=content,BorderBrush=Ui.Line,BorderThickness=new Thickness(0,0,0,1),
            Padding=new Thickness(0,0,0,20) });
    }
 }
}
