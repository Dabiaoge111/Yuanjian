using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Yuanjian
{
    public sealed partial class CaptureView : UserControl, IFlush
    {
        private readonly IHost host;
        private readonly JournalBox editor;
        private readonly Draft draft;
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(280) };

        private readonly DateStrip schedule;
        private bool oldDate;
        internal int SelectionStart {get{return editor.SelectionStart;}}
        internal int SelectionLength {get{return editor.SelectionLength;}}
        internal void RestoreSelection(int start,int length) {
            initialFocus=true;editor.Select(Math.Min(start,editor.Text.Length),length);
        }
        private readonly Button save;
        private readonly TextBlock saveLabel = new TextBlock { Text="记下", VerticalAlignment=VerticalAlignment.Center };
        private readonly DockPanel head;
        private readonly string draftKey;
        public bool IsLetter { get { return draft.IsLetter; } }
        private readonly DockPanel actions;
        private readonly Border capsule,toolDivider;
        private readonly Border toolSurface;
        private bool mini,heightQueued;
        private double lastHeight;
        // Client height in DIPs. Only the desktop adapter knows the native frame size.
        public event Action<double> MiniHeightRequested;
        private bool dirty, finished, saving;
        public bool Finished { get { return finished; } }
        private static string Iso(DateTime value) { return value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        private static Border Surface(double radius)
        {
            // Cast the shadow on the empty layer so WPF keeps the text sharp.
            return new Border { Background=Brushes.White, CornerRadius=new CornerRadius(radius),
                IsHitTestVisible=false, Effect=new System.Windows.Media.Effects.DropShadowEffect {
                    Color=Color.FromRgb(40,45,76), Opacity=.105, BlurRadius=22, Direction=270, ShadowDepth=4 } };
        }

        private void SetDateHeading(TextBlock header)
        {
            var time=host.Clock.Now;
            header.Inlines.Clear();
            header.Inlines.Add(new Run(time.Month.ToString(CultureInfo.InvariantCulture)));
            header.Inlines.Add(new Run(" / ") { Foreground=Ui.DateSlash, FontSize=35,FontStyle=FontStyles.Normal,FontFamily=Ui.BodyFace });
            header.Inlines.Add(new Run(time.Day.ToString(CultureInfo.InvariantCulture)));
            header.Inlines.Add(new Run("    "+time.ToString("dddd  ·  HH:mm",CultureInfo.GetCultureInfo("zh-CN"))) {
                FontFamily=Ui.BodyFace,FontStyle=FontStyles.Normal,FontSize=14, Foreground=Ui.Muted });
            header.ToolTip=time.ToString("yyyy 年 M 月 d 日",CultureInfo.InvariantCulture);
        }

        public CaptureView(IHost host, bool letter=false)
        {
            this.host = host;
            draftKey=letter?"letter":"capture";
            var restored = host.Store.LoadDraft(draftKey);
            draft = restored ?? new Draft { IsLetter=letter };
            if(draft.IsLetter!=letter)throw new InvalidOperationException("草稿类型不符");
            MaxWidth=Ui.TextWidth;
            var panel = new DockPanel();
            var now = host.Clock.Now.Date;
            head=new DockPanel { Margin=new Thickness(0,16,0,22) };
            var header=Ui.Title("");
            header.FontWeight=FontWeights.Normal;
            header.Margin=new Thickness(2,0,0,0);
            header.VerticalAlignment=VerticalAlignment.Center;
            if(letter) {header.Text="写给未来的自己";header.FontSize=22;header.FontWeight=FontWeights.Medium;}
            else {
                header.FontSize=Ui.DateSize;
                string face=Diagnostics.TestId==null?null:Environment.GetEnvironmentVariable("YUANJIAN_DATE_FACE");
                if(String.IsNullOrEmpty(face))face="C";
                header.FontFamily=face=="C"?new FontFamily("Times New Roman"):Ui.DateFace;
                header.FontStyle=face=="A"?FontStyles.Normal:FontStyles.Italic;
                header.Margin=new Thickness(0);
                header.LineHeight=50;
                header.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
                AutomationProperties.SetAutomationId(header,"todayStamp");
                SetDateHeading(header);
                // Re-read local time on reveal and at minute boundaries; never modify the draft.
                var tick=new DispatcherTimer();
                Action update=delegate {
                    SetDateHeading(header);
                    tick.Interval=TimeSpan.FromSeconds(60-host.Clock.Now.Second);
                };
                tick.Tick+=delegate {update();};
                IsVisibleChanged+=delegate {if(IsVisible){update();tick.Start();}else tick.Stop();};
                Unloaded+=delegate {tick.Stop();};
            }

            oldDate=restored!=null && restored.Written!=null;
            if(letter) {
                var back=Small("backToCapture","返回随手记",Ui.Icon("back",18,Ui.Green),host.Capture);
                back.Margin=new Thickness(0,0,8,0);back.Width=36;back.Height=36;Ui.Polish(back);
                head.Children.Add(back);
                saveLabel.Text="寄给未来的我";
                if(restored==null)draft.Due=Iso(now.AddYears(1));
            }
            DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);
            DateTime? current=draft.Due==null?(DateTime?)null:DateTime.ParseExact(draft.Due,"yyyy-MM-dd",CultureInfo.InvariantCulture);
            if(letter && current<=now){current=null;draft.Due=null;}
            schedule=new DateStrip(host.Clock,letter,current,day=>{
                draft.Due=day.HasValue?Iso(day.Value):null;
                draft.Zone=host.Clock.Zone;
                Changed();return true;
            });
            if(letter) {
                DockPanel.SetDock(schedule.HeadingDate,Dock.Right);
                head.Children.Add(schedule.HeadingDate);
                AutomationProperties.SetAutomationId(header,"letterHeading");
            }
            head.Children.Add(header);
            PreviewKeyDown+=(sender,args)=>{
                if(args.Key==Key.Escape && schedule.Editing) {
                    schedule.Close();args.Handled=true;FocusEditor();
                }
            };
            var sheet = new DockPanel();
            actions=new DockPanel {LastChildFill=false,Background=Brushes.Transparent};
            save=Ui.Button("保存",Save);
            save.Style=Ui.Style("LinkButton");
            save.ToolTip=(letter?"寄给未来的我":"记下")+"   Ctrl + Enter";
            ToolTipService.SetShowOnDisabled(save,true);
            var arrow=new System.Windows.Shapes.Path {
                Data=Geometry.Parse("M1,9 H13 V2 M5,5 L1,9 5,13"), Stroke=Ui.Green, StrokeThickness=1.4,
                Margin=new Thickness(6,0,0,0),Width=15,Height=15,VerticalAlignment=VerticalAlignment.Center };
            save.Content=Ui.Row(saveLabel,arrow);
            save.Padding=new Thickness(9,4,9,4);
            save.Height=36;
            save.Foreground=Ui.Green;
            save.Background=Ui.Tint;
            save.IsEnabledChanged+=delegate {
                save.Foreground=arrow.Stroke=save.IsEnabled?Ui.Green:Ui.Muted;
                save.Background=save.IsEnabled?Ui.Tint:Ui.Paper;
            };
            AutomationProperties.SetAutomationId(save,"save");
            AutomationProperties.SetName(save,(letter?saveLabel.Text:"保存")+"   Ctrl + Enter");
            var strip=new Grid();
            toolSurface=Surface(28);strip.Children.Add(toolSurface);
            strip.Children.Add(actions);
            capsule=new Border { Child=strip,Margin=new Thickness(0,12,0,8),HorizontalAlignment=HorizontalAlignment.Center };
            actions.Margin=new Thickness(8,4,8,4);
            DockPanel.SetDock(capsule,Dock.Bottom);
            sheet.Children.Add(capsule);
            schedule.FloatCalendar(QueueHeight);
            DockPanel.SetDock(schedule,Dock.Bottom);
            sheet.Children.Add(schedule);
            schedule.SizeChanged+=delegate {Adapt();QueueHeight();};
            SizeChanged+=delegate { Adapt(); QueueHeight(); };
            var paper = new Grid();
            editor = new JournalBox {
                FontSize = 17, Text = draft.Text, Padding = new Thickness(0), Foreground = Ui.Ink,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), CaretBrush = Ui.Green
            };
            Ui.WritingStyle(editor);
            AutomationProperties.SetAutomationId(editor, "editor");
            var prompt=letter?"想对未来的自己说点什么？":"此刻，你在想什么？";
            AutomationProperties.SetName(editor, prompt);
            var placeholder = Ui.Label(prompt);
            placeholder.SetBinding(TextBlock.FontSizeProperty,new System.Windows.Data.Binding("FontSize"){Source=editor});
            placeholder.Foreground=Ui.Placeholder;
            placeholder.FontFamily=Ui.BodyFace;
            placeholder.VerticalAlignment=VerticalAlignment.Top;
            placeholder.Margin=new Thickness(2,0,0,0);
            placeholder.IsHitTestVisible = false;
            paper.Children.Add(editor);
            {
                // Keep the last page of a long note on whole lines, even at the minimum window height.
                editor.VerticalAlignment=VerticalAlignment.Top;
                paper.SizeChanged+=delegate {
                    var height=paper.ActualHeight;
                    editor.Height=mini || height<Ui.BodyLine*3?height:Math.Floor(height/Ui.BodyLine)*Ui.BodyLine;
                };
            }
            paper.Children.Add(placeholder);
            BuildMedia(sheet);
            if(letter)actions.Children.Add(schedule.LetterDate);
            else {
                var send=Small("writeLetter","写给未来的自己",Ui.Icon("inbox",20,Ui.Muted),delegate {
                    var target=host as ILetterHost;
                    if(target!=null)target.WriteLetter();
                });
                send.Width=34;send.Height=34;actions.Children.Add(send);
            }
            var menu=new ContextMenu();
            foreach(var cmd in new[]{ApplicationCommands.Undo,ApplicationCommands.Redo,ApplicationCommands.Cut,ApplicationCommands.Copy,ApplicationCommands.Paste,ApplicationCommands.SelectAll})
                menu.Items.Add(new MenuItem {Command=cmd,CommandTarget=editor});
            menu.Items.Add(new Separator());
            var discard=new MenuItem {Header="丢弃草稿",Foreground=Ui.Red};
            AutomationProperties.SetAutomationId(discard,"discardDraft");
            discard.Click+=delegate {Discard();};
            menu.Items.Add(discard);editor.ContextMenu=menu;
            editor.PreviewKeyDown+=(sender,e)=>{
                if((e.Key==Key.F10 || e.SystemKey==Key.F10) && Keyboard.Modifiers==ModifierKeys.Shift) {
                    menu.PlacementTarget=editor;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
                    menu.IsOpen=true;e.Handled=true;
                }
            };
            toolDivider=new Border { Width=1, Height=21, Background=Ui.Line, Margin=new Thickness(6,0,6,0) };
            actions.Children.Add(toolDivider);
            actions.Children.Add(save);
            foreach(var child in actions.Children) {
                var button=child as Button;
                if(button!=null)Ui.Polish(button,button==save?20:9);
            }
            AutomationProperties.SetAutomationId(capsule,"captureTools");
            SizeToolbar();
            sheet.Children.Add(paper);
            panel.Children.Add(sheet);
            Content = WithTagFlyout(panel);

            Action refresh = delegate {
                placeholder.Visibility = editor.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                save.IsEnabled = !String.IsNullOrWhiteSpace(editor.Text) || draft.Photos.Count!=0;
            };
            editor.TextChanged += delegate { draft.Text = editor.Text; Changed(); refresh(); QueueHeight(); };
            editor.Submit += Save;
            editor.GotKeyboardFocus += delegate { Diagnostics.Trace("EDITOR_FOCUS"); };
            editor.LostKeyboardFocus += delegate { Diagnostics.Trace("EDITOR_BLUR"); };
            editor.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(delegate(object sender,ScrollChangedEventArgs args) {
                if(args.ExtentHeightChange!=0) QueueHeight();
            }));
            timer.Tick += delegate {
                try { Flush(); }
                catch { host.Notice("草稿未写入，请检查存储空间后重试。"); }
            };
            Unloaded += delegate { timer.Stop();CloseTags(false); };
            Loaded += delegate { FocusEditor(); QueueHeight(); };
            refresh();
            if (restored != null) UpdateStatus("已恢复本机草稿");
        }

        private double ReminderHeight {get{return schedule.ActualHeight;}}
        private void SizeToolbar() {
            toolSurface.Visibility=toolDivider.Visibility=mini?Visibility.Collapsed:Visibility.Visible;
            capsule.HorizontalAlignment=mini?HorizontalAlignment.Stretch:HorizontalAlignment.Center;
            capsule.BorderThickness=mini?new Thickness(0,1,0,0):new Thickness(0);
            capsule.BorderBrush=Ui.Line;
            DockPanel.SetDock(save,mini?Dock.Right:Dock.Left);
            capsule.Margin=mini?new Thickness(0,4,0,4):new Thickness(0,12,0,36);
            actions.Margin=mini?new Thickness(3,1,3,1):new Thickness(12,7,8,7);
            save.Height=mini?36:38;
            save.Width=mini?78:IsLetter?164:94;
            save.FontSize=mini?14:15;
            save.VerticalAlignment=VerticalAlignment.Center;
            foreach(var item in actions.Children) {
                var button=item as Button;
                if(button!=null && button!=save) {
                    button.Width=button.Height=mini?36:42;
                    button.Margin=new Thickness(mini?0:3,0,mini?0:3,0);
                }
            }
            save.Padding=mini?new Thickness(5,3,5,3):new Thickness(15,4,15,4);
        }
        private void Adapt() {
            if(IsLetter) {
                var inset=Math.Min(80,Math.Max(6,(ActualHeight-385)*.26));
                head.Margin=new Thickness(0,inset,0,Math.Min(42,Math.Max(12,(ActualHeight-305)*.18)));
                schedule.Limit(ActualHeight-inset-240);
            }
            else {
                schedule.Limit(ActualHeight-(mini?158:194));
                // Reserve clearance above a six-week overlay even before it opens.
                double available=ActualHeight-ReminderHeight;
                if(!mini && ReminderHeight>0)available-=64;
                double top=Math.Min(Math.Max(0,(available-300)*.32),Math.Max(0,(available+56)*.24-68));
                head.Margin=new Thickness(0,top,0,Math.Min(42,Math.Max(12,(available-305)*.18)));
            }
            SizeMedia();
        }

        // Keep this editor and its native selection, undo stack, reminder and source date.
        public void SetMini(bool value)
        {
            if(IsLetter || mini==value) return;
            CloseTags(false);
            mini=value;
            head.Visibility=mini ? Visibility.Collapsed : Visibility.Visible;
            SizeToolbar();
            editor.FontSize=mini?17:Ui.BodySize;
            TextBlock.SetLineHeight(editor,mini?26:Ui.BodyLine);
            lastHeight=0;
            Adapt();
            QueueHeight();
        }

        private void QueueHeight()
        {
            if(!mini || heightQueued || finished || MiniHeightRequested==null) return;
            heightQueued=true;
            // Read the wrapped document extent after layout, coalescing changes from a single edit.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                heightQueued=false;
                if(!mini || finished || MiniHeightRequested==null || !IsLoaded) return;
                var shell=host.Shell;
                if(shell==null || !shell.IsVisible) return;
                var content=shell.Content as FrameworkElement;
                if(content==null || content.ActualHeight<=0)return;
                double trim=content.ActualHeight-editor.ActualHeight+Math.Max(0,mediaScroll.ExtentHeight-mediaScroll.ViewportHeight);
                double desired=Math.Ceiling(trim+Math.Max(53,editor.ExtentHeight)+3);
                if(mediaScroll.ExtentHeight>0)desired=Math.Max(desired,Math.Ceiling(content.ActualHeight-ActualHeight+mediaScroll.ExtentHeight+122+ReminderHeight));
                if(schedule.CalendarVisible)desired=Math.Max(desired,content.ActualHeight-ActualHeight+492);
                if(Math.Abs(lastHeight-desired)<2) return;
                lastHeight=desired;
                MiniHeightRequested(desired);
            }));
        }

        public void FocusEditor()
        {
            // Keep logical focus if the user32 foreground transition is not complete yet.
            if (host.Shell != null) FocusManager.SetFocusedElement(host.Shell, editor);
            editor.Focus();
            if (!initialFocus) {
                initialFocus=true;
                editor.CaretIndex = editor.Text.Length;
                editor.ScrollToEnd();
            }
        }

        private bool initialFocus;

        private void UpdateStatus(string message)
        {
            host.Notice(IsLetter || draft.Due==null?message:message+" · "+draft.Due+" 重读");
        }

        private void Changed()
        {
            if (finished || saving) return;
            dirty = true;
            timer.Stop();
            timer.Start();
            UpdateStatus("正在编辑");
        }

        private bool Collect() {
            if(String.IsNullOrEmpty(draft.Zone))draft.Zone=host.Clock.Zone;
            return !IsLetter || (schedule.Value.HasValue && schedule.Value.Value>host.Clock.Now.Date);
        }

        public void Flush()
        {
            timer.Stop();
            if (finished) return;
            // An immediate Esc or session switch can precede delayed input notifications.
            if (!String.Equals(editor.Text, draft.Text, StringComparison.Ordinal))
            {
                draft.Text = editor.Text;
                dirty = true;
            }
            if (!dirty) return;
            bool valid = Collect();
            host.Store.PutDraft(draftKey, draft);
            dirty = false;
            if (valid) UpdateStatus("草稿已保存到本机");
            else host.Notice("草稿已保存到本机，请补全缺失的日期。");
        }

        private void Save()
        {
            if (finished || saving || (String.IsNullOrWhiteSpace(editor.Text) && draft.Photos.Count==0)) return;
            if(tagFlyout.Visibility==Visibility.Visible && !AcceptTag())return;
            draft.Text=editor.Text;
            timer.Stop();
            saving = true;
            Entry saved;
            try
            {
                if (!Collect())
                {
                    saving = false;
                    host.Notice(IsLetter?"请选择明天或之后的开启日期。":"请补全日期再保存。");
                    return;
                }
                if(oldDate) {
                    if(MessageBox.Show(host.Shell,"这份旧草稿将按当前时间记下。继续吗？","保存旧草稿",MessageBoxButton.YesNo,
                        MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) {
                        saving=false;if(dirty)timer.Start();return;
                    }
                    oldDate=false;draft.Written=null;draft.Precision=null;
                }
                saved = host.Store.Save(draft);
                finished = true;
                dirty = false;
            }
            catch
            {
                saving = false;
                dirty = true;
                saveLabel.Text="重试";
                AutomationProperties.SetName(save,"重试保存   Ctrl + Enter");
                host.Notice("未保存，原稿已保留。请检查日期和可用空间后重试。");
                editor.Focus();
                return;
            }
            host.Saved(saved.Id);
        }

        private void Discard()
        {
            if (finished || MessageBox.Show(host.Shell, "确定丢弃这份草稿？此操作无法撤销。", "丢弃草稿",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            timer.Stop();
            try {host.Store.PutDraft(draftKey,null);}
            catch {host.Notice("未能丢弃草稿，请重试。");if(dirty)timer.Start();return;}
            finished = true;
            if(IsLetter)((ILetterHost)host).WriteLetter();else host.Capture();
        }
    }
}
