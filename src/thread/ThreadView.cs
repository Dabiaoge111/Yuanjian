using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Yuanjian
{
    public sealed class ThreadView : UserControl, IFlush
    {
        readonly IHost host;
        readonly Entry entry;
        readonly StackPanel panel = new StackPanel();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        Draft draft;
        JournalBox editor;
        bool dirty, committed;
        Action beginReply;
        public void BeginReply() { if(beginReply!=null)beginReply(); }
        string Key { get { return "reply:" + entry.Id; } }
        DateTime Today { get { return Revisit.Today(host.Clock.Now, host.Clock.Zone); } }

        public ThreadView(IHost host, string entryId)
        {
            this.host = host;
            entry = host.Store.Get(entryId);
            if (entry == null || LetterRules.Sealed(entry)) return;
            Content = panel;
            if(entry.Private)return;
            draft = host.Store.LoadDraft(Key);
            timer.Tick += delegate
            {
                try { Flush(); }
                catch { host.Notice("回信草稿写入失败。请保持窗口打开，检查磁盘后重试。"); }
            };
            Unloaded += delegate { timer.Stop(); };
            AddHistory();
            AddReply();
        }

        static Button ActionButton(string id, string title, Action action, bool primary = false)
        {
            var button = Ui.Quiet(Ui.Button(title,action),primary);
            AutomationProperties.SetAutomationId(button, id);
            return button;
        }

        void AddSection(UIElement content)
        {
            panel.Children.Add(new Border { Child=content, BorderThickness=new Thickness(0,1,0,0),
                BorderBrush=Ui.Line, Padding=new Thickness(0,16,8,16) });
        }

        void AddReply()
        {
            var block = new StackPanel();
            var actions = new WrapPanel();
            var write = new StackPanel { Visibility = Visibility.Collapsed };
            beginReply=delegate
            {
                actions.Visibility = Visibility.Collapsed;
                write.Visibility = Visibility.Visible;
                editor.Focus();
                editor.CaretIndex = editor.Text.Length;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(write.BringIntoView));
            };
            var start = ActionButton("startReply", draft == null ? "写下后续…" : "继续写回信", beginReply);
            start.Style=Ui.Style("LinkButton");start.Padding=new Thickness(2,7,12,7);
            actions.Children.Add(start);
            if (Revisit.DueAt(entry, host.Clock.Now))
            {
                actions.Children.Add(ActionButton("readLetter", "标为已读", () => Change(null, "read", "已读")));
                actions.Children.Add(ActionButton("laterLetter", "明天再看", () => Change(Today.AddDays(1), "later", "明天再看")));
                actions.Children.Add(CancelButton());
            }
            block.Children.Add(actions);
            editor = new JournalBox
            {
                Text = draft == null ? "" : draft.Text,
                MinHeight = 88, MaxHeight = 225, FontSize = 16,
                Padding = new Thickness(0), BorderBrush = Ui.Line,BorderThickness=new Thickness(0),
                Margin = new Thickness(0, 5, 0, 7)
            };
            Ui.WritingStyle(editor);
            AutomationProperties.SetAutomationId(editor, "replyEditor");
            AutomationProperties.SetName(editor, "我的回信");
            editor.Submit += Send;
            editor.TextChanged += delegate
            {
                dirty = true;
                timer.Stop();
                timer.Start();
            };
            write.Children.Add(editor);
            var send = ActionButton("sendReply", "保存回信", Send, true);
            send.ToolTip = "Ctrl + Enter";
            var later=Ui.Quiet(Ui.Button("稍后再写", delegate
            {
                try { Flush(); }
                catch { host.Notice("草稿未能保存，请重试。"); return; }
                start.Content = draft == null ? "写下后续…" : "继续写回信";
                write.Visibility = Visibility.Collapsed;
                actions.Visibility = Visibility.Visible;
                start.Focus();
            }));
            var discard=Ui.Quiet(Ui.Button("丢弃草稿",Discard));discard.Foreground=Ui.Red;
            var replyTools=Ui.Row(discard,later,send);
            replyTools.HorizontalAlignment=HorizontalAlignment.Right;
            write.Children.Add(replyTools);
            send.Content="保存回信  ↵";
            block.Children.Add(write);
            AddSection(block);
        }

        Draft CurrentDraft()
        {
            if (draft == null) draft = new Draft { ParentId = entry.Id };
            draft.Zone = host.Clock.Zone;
            draft.Text = editor.Text;
            return draft;
        }

        public void Flush()
        {
            timer.Stop();
            if (!dirty || committed) return;
            var current = editor.Text.Length == 0 ? null : CurrentDraft();
            host.Store.PutDraft(Key, current);
            draft = current;
            dirty = false;
        }

        void Send()
        {
            if (committed) return;
            if (String.IsNullOrWhiteSpace(editor.Text))
            {
                host.Notice("请先写下回信。");
                editor.Focus();
                return;
            }
            Entry saved;
            timer.Stop();
            try { saved = host.Store.Save(CurrentDraft()); }
            catch
            {
                dirty = true;
                timer.Start();
                host.Notice("回信未保存，文字还在。请检查磁盘后重试。");
                return;
            }
            committed = true;
            dirty = false;
            editor.IsReadOnly = true;
            host.Detail(saved.Id);
            host.Notice("回信已保存，可返回原文。");
        }

        void Discard()
        {
            if (committed || MessageBox.Show(host.Shell, "永久丢弃这封未提交的回信？", "丢弃草稿",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try { host.Store.PutDraft(Key, null); }
            catch { host.Notice("无法丢弃草稿，请重试。"); return; }
            timer.Stop();
            dirty = false;
            host.Detail(entry.Id);
        }

        static string Excerpt(Entry item) {
            var text=item.Text.Replace("\r"," ").Replace("\n"," ");
            if(text.Length==0)return item.Photos.Count+" 张图片";
            return text.Length<=18?text:text.Substring(0,Char.IsHighSurrogate(text[17])?17:18)+"…";
        }

        void AddHistory()
        {
            var block = new StackPanel();
            var parent = String.IsNullOrEmpty(entry.ParentId) ? null : host.Store.Get(entry.ParentId);
            if (parent != null && !parent.Private && !LetterRules.Sealed(parent))
            {
                block.Children.Add(Ui.Row(ActionButton("parentEntry", "返回原文", () => Follow(parent.Id)),
                    Ui.Label(Excerpt(parent))));
            }
            var children = host.Store.Find("", "").Where(e => e.ParentId == entry.Id && !e.Private && !LetterRules.Sealed(e))
                .OrderBy(e => e.Created, StringComparer.Ordinal).ToList();
            if (children.Count > 0)
            {
                block.Children.Add(Ui.Label("我的回信  ·  " + children.Count));
                foreach (var child in children)
                {
                    string id = child.Id;
                    block.Children.Add(Ui.Row(ActionButton("childEntry", Revisit.Written(child) + "  "+Excerpt(child), () => Follow(id))));
                }
            }
            if (block.Children.Count > 0) AddSection(block);
        }

        void Follow(string id)
        {
            var linked = host.Store.Get(id);
            if (linked != null && !linked.Private && !LetterRules.Sealed(linked)) host.Detail(id);
            else host.Notice("关联已失效。");
        }

        Button CancelButton()
        {
            return ActionButton("cancelLetter", "不再提醒", () => Change(null, "cancelled", "已取消本次重读"));
        }

        void Change(DateTime? day, string state, string notice)
        {
            try
            {
                Flush();
                host.Store.Schedule(entry.Id, day.HasValue ? Revisit.Day(day.Value) : null,
                    day.HasValue ? host.Clock.Zone : null, state);
            }
            catch { host.Notice("未能更新预约，请检查草稿和存储后重试。"); return; }
            if (state != "pending" && Revisit.DueAt(entry, host.Clock.Now)) host.Inbox();
            else host.Detail(entry.Id);
            host.Notice(notice);
        }
    }
}
