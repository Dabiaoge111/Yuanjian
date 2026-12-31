using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Yuanjian
{
    // No letter body is rendered in the queue, including in accessibility names.
    public sealed partial class InboxView : UserControl, IFlush
    {
        readonly IHost host;
        readonly StackPanel list = new StackPanel();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        string signature;

        public InboxView(IHost host)
        {
            this.host = host;
            scroll.MaxWidth=720;
            list.Margin=new Thickness(4,14,12,0);
            var page=new StackPanel();
            page.Children.Add(list);
            var welcome=new DockPanel {Margin=new Thickness(0,14,0,10)};
            openRandom=Command("openRandom","翻开一页",Draw);
            openRandom.Style=Ui.Style("LinkButton");
            DockPanel.SetDock(openRandom,Dock.Right);
            welcome.Children.Add(openRandom);
            var caption=Ui.Title("随机重逢");
            caption.FontSize=17;caption.FontWeight=FontWeights.Medium;
            caption.Margin=new Thickness(0);
            caption.VerticalAlignment=VerticalAlignment.Center;
            welcome.Children.Add(caption);
            var sectionHeader=new Border { BorderBrush=Ui.Line,BorderThickness=new Thickness(0,1,0,0),
                Margin=new Thickness(4,20,12,0),Child=welcome };
            page.Children.Add(sectionHeader);
            page.Children.Add(randomBody);
            scroll.Content=page;
            Content=MediaPanel.Wrap(scroll);
            RefreshQueue();
            timer.Tick += delegate { RefreshQueue(); };
            Loaded += delegate { timer.Start(); };
            Unloaded += delegate { timer.Stop(); };
        }

        void RefreshQueue()
        {

            try
            {
                var entries=host.Store.Find("","");
                var due=entries.Where(e=>!e.IsLetter && Revisit.DueAt(e,host.Clock.Now)).OrderBy(e=>e.Plan.Date).ThenBy(e=>e.Created).ToList();
                var letters=entries.Where(e=>e.IsLetter && !e.Private && e.Plan!=null).ToList();
                string key = String.Join(",", due.Select(e => e.Id + "/" + e.Plan.Id + "/" + e.Plan.Date))+
                    "|"+String.Join(",",letters.Select(e=>e.Id+"/"+Bucket(e)));
                if (key == signature) return;
                list.Children.Clear();
                Mailbox(letters);
                var reminders=Ui.Title("以后再读");reminders.FontSize=17;reminders.FontWeight=FontWeights.Medium;reminders.Margin=new Thickness(0,20,0,10);
                list.Children.Add(reminders);
                if (due.Count == 0)
                {
                    var empty = new DockPanel();
                    var browse=Ui.Button("翻看原文", host.Library);
                    Ui.Quiet(browse);browse.Style=Ui.Style("LinkButton");browse.Margin=new Thickness(0);
                    DockPanel.SetDock(browse,Dock.Right);
                    empty.Children.Add(browse);
                    var note=Ui.Label("暂无到期的笔记");note.VerticalAlignment=VerticalAlignment.Center;empty.Children.Add(note);
                    list.Children.Add(empty);
                }
                else
                {
                    reminders.Text+="   ·   "+due.Count;
                    foreach (var entry in due)
                    {
                        string id = entry.Id;
                        var row = new DockPanel { Margin=new Thickness(0,10,0,6) };
                        var open = Ui.Button("重读原文", delegate { Open(id); });
                        Ui.Quiet(open,true);
                        open.VerticalAlignment=VerticalAlignment.Center;
                        AutomationProperties.SetAutomationId(open, "openLetter");
                        DockPanel.SetDock(open, Dock.Right);
                        row.Children.Add(open);
                        var column = new StackPanel();
                        var heading = Ui.Label(entry.Plan.Date + "  ·  约定重读");
                        heading.Foreground = Ui.Ink;
                        heading.FontSize = 16;
                        heading.FontWeight = FontWeights.Medium;
                        column.Children.Add(heading);
                        column.Children.Add(Ui.Label(Revisit.Written(entry) + " 写下"+
                            (entry.Photos.Count>0?"   ·   "+entry.Photos.Count+" 张图片":"")));
                        row.Children.Add(column);
                        list.Children.Add(row);
                    }
                }
                signature = key;
            }
            catch
            {
                signature = null;
                list.Children.Clear();
                list.Children.Add(Ui.Label("暂时无法读取到期记录。"));
                list.Children.Add(Ui.Row(Ui.Button("重试", RefreshQueue)));
            }
        }

        void Open(string id)
        {
            if (Revisit.DueAt(host.Store.Get(id), host.Clock.Now)) host.Detail(id);
            else RefreshQueue();
        }

        public void Flush() { if(reply!=null)reply.Flush(); }
    }
}
