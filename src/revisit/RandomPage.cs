using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Yuanjian
{
    public sealed partial class InboxView
    {
        readonly ScrollViewer scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        ThreadView reply;
        readonly Button openRandom;
        readonly StackPanel randomBody=new StackPanel{Margin=new Thickness(4,0,12,0)};
        string undoHidden;

        static Button Command(string id,string caption,Action click,bool primary=false)
        {
            var button=Ui.Quiet(Ui.Button(caption,click),primary);
            AutomationProperties.SetAutomationId(button,id);
            return button;
        }

        bool CanLeave()
        {
            try {Flush();return true;}
            catch {host.Notice("回信草稿未写入，请重试。");return false;}
        }

        void Draw()
        {
            if(!CanLeave())return;
            int count;
            var entry=Revisit.Draw(host.Store,host.Clock,out count);
            reply=null;
            randomBody.Children.Clear();
            openRandom.Content=count>1?"换一篇":"翻开一页";
            if(undoHidden!=null)randomBody.Children.Add(Command("undoHidden","已隐藏这条 · 撤销",delegate {
                if(!CanLeave())return;
                try {host.Store.SetNoRandom(undoHidden,false);undoHidden=null;Draw();}
                catch {host.Notice("撤销失败，请重试。");}
            }));
            if(entry==null) {
                var empty=Ui.Label("等有了过去的记录，再来翻一页");
                empty.HorizontalAlignment=HorizontalAlignment.Center;
                empty.Margin=new Thickness(0,36,0,36);
                AutomationProperties.SetAutomationId(empty,"randomEmpty");
                randomBody.Children.Add(empty);
                return;
            }

            var fold=Command("randomBack","收起",delegate {
                if(!CanLeave())return;
                reply=null;
                randomBody.Children.Clear();
                openRandom.Content="翻开一页";
                openRandom.Focus();
            });
            fold.Style=Ui.Style("LinkButton");
            var block=new StackPanel();
            var stamp=Ui.Label(Revisit.Interval(entry,host.Clock));
            stamp.Foreground=Ui.Muted;
            stamp.FontWeight=FontWeights.Normal;
            AutomationProperties.SetAutomationId(stamp,"randomDate");
            var heading=new DockPanel();
            DockPanel.SetDock(fold,Dock.Right);heading.Children.Add(fold);
            stamp.VerticalAlignment=VerticalAlignment.Center;
            heading.Children.Add(stamp);block.Children.Add(heading);
            if(!String.IsNullOrWhiteSpace(entry.Text)) {
                var text=new TextBox{TextWrapping=TextWrapping.Wrap,IsReadOnly=true,
                    Foreground=Ui.Ink,BorderThickness=new Thickness(0),Background=Brushes.Transparent,
                    FontSize=18,Margin=new Thickness(0,10,0,12),Padding=new Thickness(0)};
                AutomationProperties.SetAutomationId(text,"randomOriginal");
                LibraryView.AddReading(block,text,entry.Text);
            }
            if(entry.Photos.Count>0)block.Children.Add(MediaPanel.Strip(host,entry));
            if(entry.Tags.Count>0){var tags=Ui.Label("#"+String.Join("   #",entry.Tags));tags.Foreground=Ui.Green;tags.FontSize=13;block.Children.Add(tags);}
            var actions=new WrapPanel {Margin=new Thickness(0,14,0,4)};
            var respond=Command("randomReply","回一句",delegate {
                if(!Revisit.Eligible(host.Store.Get(entry.Id),host.Clock)){Draw();return;}
                if(reply==null) {
                    reply=new ThreadView(host,entry.Id);
                    randomBody.Children.Add(reply);
                }
                reply.BeginReply();
            },true);
            actions.Children.Add(respond);
            bool starred=entry.Starred;
            var star=Ui.Quiet(new Button {Content=starred?"已收藏":"收藏"});
            AutomationProperties.SetAutomationId(star,"randomStar");
            star.Click+=delegate {
                if(!Revisit.Eligible(host.Store.Get(entry.Id),host.Clock)){Draw();return;}
                try {host.Store.SetStarred(entry.Id,!starred);}
                catch {host.Notice("收藏状态未保存，请重试。");return;}
                starred=!starred;
                star.Content=starred?"已收藏":"收藏";
            };
            actions.Children.Add(star);
            actions.Children.Add(Command("hideRandom","隐藏这条",delegate {
                if(!CanLeave())return;
                try {host.Store.SetNoRandom(entry.Id,true);undoHidden=entry.Id;Draw();}
                catch {host.Notice("隐藏失败，请重试。");}
            }));
            actions.Children.Add(Command("randomDetail","查看原文",delegate {
                if(Revisit.Eligible(host.Store.Get(entry.Id),host.Clock))host.Detail(entry.Id);
                else Draw();
            }));
            block.Children.Add(actions);
            if(count==1)block.Children.Add(Ui.Label("目前只有这一篇可重逢的原笺。"));
            block.Margin=new Thickness(0,12,0,20);
            randomBody.Children.Add(block);
            if(IsLoaded)Dispatcher.BeginInvoke(new Action(delegate {
                if(stamp.IsLoaded)block.BringIntoView(new Rect(0,0,1,Math.Min(170,block.ActualHeight)));
            }));
        }
    }
}
