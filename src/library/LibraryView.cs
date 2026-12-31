using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Yuanjian
{
    // Navigation keeps a cursor, not a stale copy of the user's entries.
    public sealed class LibraryState
    {
        internal string Query = "", Date = "", Tag = "", SelectedId;
        internal int Loaded, SelectedIndex;
        internal double Offset;
        internal bool StarredOnly, CalendarOpen, SearchOpen;
        internal DateTime Month;
        internal readonly HashSet<string> Expanded = new HashSet<string>(StringComparer.Ordinal);
    }

    public sealed partial class LibraryView : UserControl, IFlush
    {
        const int Batch = 40;
        private readonly IHost host;
        private readonly LibraryState state;
        private readonly StackPanel page = new StackPanel();
        private readonly ScrollViewer scroll = new ScrollViewer {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false
        };
        private ThreadView thread;
        private Func<bool> unfinished;
        private DateStrip plan;
        public bool HasEdit {get{return unfinished!=null && unfinished();}}
        private readonly TextBox keyword = new TextBox();
        private readonly DockPanel fields = new DockPanel { Margin=new Thickness(0,8,0,0) };
        private Button searchToggle;
        private readonly TextBox date = new TextBox { MaxLength = 10 };
        private readonly TextBlock count = Ui.Label("");
        private readonly Button clear = new Button { Content="清空", Background=Brushes.Transparent,
            Style=Ui.Style("LinkButton"), Margin=new Thickness(4,0,0,0) };
        private readonly List<Button> rows = new List<Button>();
        private List<Entry> entries;
        private Dictionary<string, int> counts;
        private string currentDay;
        private StackPanel currentBlock;

        public LibraryView(IHost host, string detailId) : this(host, detailId, new LibraryState()) { }

        public LibraryView(IHost host, string detailId, LibraryState state)
        {
            this.host = host;
            this.state = state;
            MaxWidth=String.IsNullOrEmpty(detailId)?840:640;
            scroll.Content = page;
            AutomationProperties.SetAutomationId(scroll,String.IsNullOrEmpty(detailId)?"libraryScroll":"detailScroll");
            if (String.IsNullOrEmpty(detailId)) ShowLibrary();
            else
            {
                var back = new Button {
                    Content = Ui.Row(Ui.Icon("back", 16, Ui.Green), new TextBlock { Text="返回原笺簿", Margin=new Thickness(8,0,0,0) }),
                    Style = Ui.Style("LinkButton"), HorizontalAlignment=HorizontalAlignment.Left,
                    Margin = new Thickness(0,0,0,12)
                };
                AutomationProperties.SetAutomationId(back,"backToLibrary");
                AutomationProperties.SetName(back,"返回原笺簿");
                back.Click += delegate { host.Library(); };
                page.Children.Add(back);
                var entry = host.Store.Get(detailId);
                if (LetterRules.Sealed(entry)) page.Children.Add(Envelope(entry,0));
                else if (entry != null) {page.Children.Remove(back);ShowDetail(entry,back);}
                else page.Children.Add(Ui.Label("这条原文已不存在。"));
                var frame=new DockPanel {Margin=new Thickness(4,22,4,0)};
                if(plan!=null) {
                    DockPanel.SetDock(plan,Dock.Bottom);
                    frame.Children.Add(plan);
                    plan.FloatCalendar(delegate{});
                    SizeChanged+=delegate {plan.Limit(ActualHeight-125);};
                    plan.Limit(140);
                }
                frame.Children.Add(scroll);
                Content=MediaPanel.Wrap(frame);
            }
        }

        public void Flush()
        {
            if(HasEdit)throw new InvalidOperationException("请保存或取消正文修改");
            if (thread != null) thread.Flush();
        }

        private void ShowLibrary()
        {
            var layout = new DockPanel();
            var toolbar = new StackPanel { Margin = new Thickness(0,14,0,17) };
            var heading = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center };
            var title = Ui.Title("原笺簿");
            title.FontSize=22;title.Margin = new Thickness(0,0,12,0);
            count.Margin = new Thickness(0,0,10,0);
            count.FontSize=13;
            count.VerticalAlignment = VerticalAlignment.Center;
            count.TextWrapping = TextWrapping.NoWrap;
            AutomationProperties.SetAutomationId(count,"resultCount");
            heading.Children.Add(title);
            heading.Children.Add(count);
            toolbar.Children.Add(FilterBar(heading));

            keyword.Text = state.Query;
            date.Text = state.Date;
            date.ToolTip = "可填年份、年月或日期，如 2022、2022-05 或 2022-05-03";
            AutomationProperties.SetAutomationId(keyword, "keyword");
            AutomationProperties.SetAutomationId(date, "datePrefix");
            AutomationProperties.SetName(keyword, "搜索笔记");
            AutomationProperties.SetName(date, "写作日期");
            AutomationProperties.SetHelpText(date,(string)date.ToolTip);
            keyword.KeyDown += SearchKey;
            date.KeyDown += SearchKey;
            var search = Ui.Button("搜索", Search);
            Ui.Quiet(search,true);
            search.Margin = new Thickness(0);
            search.Height = 38;
            AutomationProperties.SetAutomationId(search, "search");
            AutomationProperties.SetAutomationId(clear, "clearSearch");
            clear.Click += delegate { ClearFilters(); };
            keyword.TextChanged += delegate { UpdateClear(); ShowSearch(true,false); };
            date.TextChanged += delegate { UpdateClear(); ShowSearch(true,false); };
            var dateBox = WithHint(date,"写作日期","calendar");
            dateBox.Width = 143;
            var queryBox = WithHint(keyword,"搜索笔记","search");
            keyword.ToolTip="搜索笔记  Ctrl+F";
            // Focus can still be on the shell's navigation button after entering
            // the library. Scope Find to this window only while the list is loaded.
            var find=new CommandBinding(ApplicationCommands.Find,(s,e)=>{
                e.Handled=true;
                ShowSearch(true,true);
            });
            Window owner=null;
            Loaded+=delegate {
                if(owner!=null)return;
                owner=Window.GetWindow(this);
                if(owner!=null)owner.CommandBindings.Add(find);
            };
            Unloaded+=delegate {
                if(owner!=null)owner.CommandBindings.Remove(find);
                owner=null;
            };
            foreach (var control in new FrameworkElement[]{clear, search, dateBox}) {
                DockPanel.SetDock(control, Dock.Right);
                fields.Children.Add(control);
            }
            fields.Children.Add(queryBox);
            keyword.TabIndex=0; date.TabIndex=1; search.TabIndex=2; clear.TabIndex=3;
            KeyboardNavigation.SetTabNavigation(fields,KeyboardNavigationMode.Local);
            toolbar.Children.Add(fields);
            DockPanel.SetDock(toolbar, Dock.Top);
            layout.Children.Add(toolbar);
            AddCalendar(layout);
            layout.Children.Add(scroll);
            Content = layout;
            ShowSearch(state.SearchOpen || (state.SelectedId==null &&
                state.Query.Length+state.Date.Length>0),false);
            Refresh();
            if (state.SelectedId != null) Loaded += RestorePosition;
        }

        private void RestorePosition(object sender, RoutedEventArgs e)
        {
            Loaded -= RestorePosition;
            if (rows.Count==0) { if(state.SearchOpen)keyword.Focus();else searchToggle.Focus(); return; }
            var selected=rows.FirstOrDefault(b=>(string)b.Tag==state.SelectedId);
            var focus = selected ?? rows[Math.Min(state.SelectedIndex,rows.Count-1)];
            focus.Focus();
            // WPF scrolls a focused item into view automatically. Restore the reader's exact offset last.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                if (!IsLoaded) return;
                if (selected!=null) scroll.ScrollToVerticalOffset(state.Offset);
                else focus.BringIntoView();
            }));
        }

        private static Grid WithHint(TextBox box, string text, string glyph)
        {
            var frame = new Grid { Margin = new Thickness(0,0,8,0), Height=38 };
            box.Padding = new Thickness(36,0,8,0);
            box.VerticalContentAlignment = VerticalAlignment.Center;
            var icon=Ui.Icon(glyph,16,Ui.Muted);
            icon.Margin=new Thickness(12,0,0,0);
            icon.HorizontalAlignment=HorizontalAlignment.Left;
            icon.VerticalAlignment=VerticalAlignment.Center;
            icon.IsHitTestVisible=false;
            var hint = Ui.Label(text);
            hint.Margin = new Thickness(38, 0, 8, 0);
            hint.TextWrapping = TextWrapping.NoWrap;
            hint.TextTrimming = TextTrimming.CharacterEllipsis;
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.IsHitTestVisible = false;
            Action update = delegate { hint.Visibility = box.Text.Length==0 ? Visibility.Visible : Visibility.Collapsed; };
            box.TextChanged += delegate { update(); };
            update();
            frame.Children.Add(box);
            frame.Children.Add(icon);
            frame.Children.Add(hint);
            return frame;
        }

        private void SearchKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Return) return;
            e.Handled=true;
            Search();
        }

        private void Search()
        {
            if (date.Text.Trim()!=state.Date) state.Month=MonthOf(date.Text.Trim());
            state.Query=keyword.Text;
            state.Date=date.Text.Trim();
            state.Loaded=0;
            state.Offset=0;
            state.SelectedId=null;
            Refresh();
            scroll.ScrollToHome();
        }

        private void ShowSearch(bool open,bool focus)
        {
            state.SearchOpen=open;
            fields.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            Select(searchToggle,open);
            searchToggle.ToolTip=open?"收起搜索":"搜索笔记  Ctrl+F";
            if(!open && (keyword.Text.Length+date.Text.Length+state.Query.Length+state.Date.Length)>0) {
                searchToggle.Background=Ui.Tint;
                searchToggle.ToolTip="查看搜索条件  Ctrl+F";
            }
            if(open && focus) {
                keyword.Focus();
                keyword.SelectAll();
            }
        }

        private void UpdateClear()
        {
            clear.IsEnabled = keyword.Text.Length + date.Text.Length + state.Query.Length + state.Date.Length + state.Tag.Length > 0;
            clear.Visibility=clear.IsEnabled?Visibility.Visible:Visibility.Collapsed;
        }

        private void ClearFilters()
        {
            state.Tag="";
            keyword.Clear();
            date.Clear();
            Search();
            keyword.Focus();
        }

        private static string Day(Entry e)
        {
            return e.Written.Substring(0, e.Precision=="year"?4:e.Precision=="month"?7:10);
        }

        // The encoded local date and wall time belong to the original place of writing.
        private static long WritingTime(Entry e)
        {
            return e.Precision=="instant" ? DateTimeOffset.Parse(e.Written, CultureInfo.InvariantCulture).TimeOfDay.Ticks : long.MaxValue;
        }

        // A search or date filter can return a reply without its ancestors.
        // Resolve missing parents only for those threads and cache within this refresh.
        private IEnumerable<Entry> NotesOnly(List<Entry> matches)
        {
            var known=matches.ToDictionary(e=>e.Id);
            var isMail=new Dictionary<string,bool>();
            foreach(var entry in matches) {
                if(entry.ParentId==null) {
                    if(!entry.IsLetter)yield return entry;
                    continue;
                }
                var path=new HashSet<string>();
                var current=entry;
                bool mail=false;
                while(current!=null) {
                    if(isMail.TryGetValue(current.Id,out mail))break;
                    if(!path.Add(current.Id) || current.IsLetter) {mail=true;break;}
                    var parent=current.ParentId;
                    if(parent==null)break;
                    if(!known.TryGetValue(parent,out current))known[parent]=current=host.Store.Get(parent);
                }
                foreach(var id in path)isMail[id]=mail;
                if(!mail)yield return entry;
            }
        }

        private void Refresh()
        {
            UpdateClear();
            // One snapshot for the list and the month. Partial dates count only at their known precision.
            IEnumerable<Entry> result=NotesOnly(host.Store.Find(state.Query,state.CalendarOpen?"":state.Date));
            if(state.StarredOnly) result=result.Where(e=>e.Starred);
            var snapshot=result.ToList();
            UpdateTags(snapshot.Where(e=>Day(e).StartsWith(state.Date,StringComparison.Ordinal)));
            result=snapshot;
            if(state.Tag.Length!=0)result=result.Where(e=>e.Tags.Contains(state.Tag,StringComparer.OrdinalIgnoreCase));
            if(state.CalendarOpen) {
                var filtered=result.ToList();
                calendar.Update(state.Month,state.Date,filtered.Select(Day));
                result=filtered.Where(e=>Day(e).StartsWith(state.Date,StringComparison.Ordinal));
            }
            UpdateFilters();
            entries=result.OrderByDescending(Day,StringComparer.Ordinal)
                .ThenBy(WritingTime)
                .ThenBy(e=>DateTimeOffset.Parse(e.Created,CultureInfo.InvariantCulture))
                .ThenBy(e=>e.Id,StringComparer.Ordinal).ToList();
            counts=entries.GroupBy(Day).ToDictionary(g=>g.Key,g=>g.Count());
            page.Children.Clear();
            rows.Clear();
            currentDay=null;
            count.Text=entries.Count+" 条";
            if (entries.Count == 0)
            {
                bool filtered = state.Query.Length > 0 || state.Date.Length > 0 || state.Tag.Length>0;
                var empty = new StackPanel { Margin = new Thickness(8, 24, 8, 24), HorizontalAlignment=HorizontalAlignment.Center };
                var glyph=Ui.Icon(filtered?"search":"book",28,Ui.Green);
                glyph.Margin=new Thickness(0,0,0,12);
                empty.Children.Add(glyph);
                DateTime day;
                bool exact=DateTime.TryParseExact(state.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out day);
                var title=Ui.Title(state.StarredOnly?"暂无收藏":filtered?"没有匹配的原笺":"这里还没有原笺");
                title.HorizontalAlignment=HorizontalAlignment.Center;
                title.FontSize=18;
                title.Margin=new Thickness(0,0,0,4);
                empty.Children.Add(title);
                var message=Ui.Label(state.StarredOnly?"点亮星标，把想重读的句子留在这里":exact?day.ToString("yyyy 年 M 月 d 日")+" 未找到记录。":
                    filtered?"试试更短的字词，或只输入年份。":"随手写下一个念头。");
                message.TextAlignment=TextAlignment.Center;
                empty.Children.Add(message);
                var next=Ui.Button(filtered?"清空筛选":state.StarredOnly?"查看全部":"随手记",delegate {
                    if(filtered)ClearFilters();
                    else if(state.StarredOnly)SetFilter(false);
                    else host.Capture();
                }, true);
                Ui.Quiet(next,true);next.HorizontalAlignment=HorizontalAlignment.Center;
                next.Margin=new Thickness(0,12,0,0);
                empty.Children.Add(next);
                page.Children.Add(empty);
                return;
            }
            Append(Math.Max(Batch,state.Loaded));
        }

        private void Append(int end)
        {
            for (int i=rows.Count;i<Math.Min(entries.Count,end);i++)
            {
                var entry=entries[i];
                string day=Day(entry);
                if (day!=currentDay)
                {
                    currentDay=day;
                    currentBlock=DayCard(day);
                }
                Button toggle=null;
                var row=EntryRow(entry,i,out toggle);
                currentBlock.Children.Add(WithStar(row,entry,i));
                if(toggle!=null)currentBlock.Children.Add(toggle);
                rows.Add(row);
            }
            state.Loaded=rows.Count;
            if (entries.Count==rows.Count) return;
            var more=new Button { Content="继续翻看" };
            AutomationProperties.SetAutomationId(more,"loadMore");
            more.Margin=new Thickness(0,0,0,12);
            more.HorizontalAlignment=HorizontalAlignment.Center;
            more.Click+=delegate {
                int first=rows.Count;
                bool focused=more.IsKeyboardFocused;
                page.Children.Remove(more);
                Append(first+Batch);
                if(focused && first<rows.Count)rows[first].Focus();
            };
            page.Children.Add(more);
        }

        private StackPanel DayCard(string day)
        {
            var block=new StackPanel();
            var card=new Border { Child=block,Padding=new Thickness(0,8,4,10) };
            card.Tag=day;
            card.Margin=new Thickness(0,0,0,12);
            AutomationProperties.SetAutomationId(card,"dayGroup");
            var header=new DockPanel { Margin=new Thickness(2,2,8,6) };
            var total=Ui.Label(counts[day]+" 条");
            total.Margin=new Thickness(0);
            total.FontSize=13;
            total.VerticalAlignment=VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(total,"dayCount");
            DockPanel.SetDock(total,Dock.Right);
            header.Children.Add(total);
            var label=new TextBlock { Foreground=Ui.Ink, FontSize=17, FontWeight=FontWeights.Medium, TextWrapping=TextWrapping.Wrap };
            AutomationProperties.SetAutomationId(label,"dayHeading");
            var today=host.Clock.Now.Date;
            var d=DateTime.ParseExact(day,new[]{"yyyy-MM-dd","yyyy-MM","yyyy"},CultureInfo.InvariantCulture,DateTimeStyles.None);
            string note;
            if(day.Length==10) {
                string prefix=d==today?"今天":d==today.AddDays(-1)?"昨天":"";
                if(prefix!="") {
                    label.Inlines.Add(new Run(prefix) { FontWeight=FontWeights.SemiBold });
                    label.Inlines.Add(new Run("  ·  ") { Foreground=Ui.Muted });
                }
                note="周"+"日一二三四五六"[(int)d.DayOfWeek];
            } else {
                note=day.Length==7?"· 日期未详":"· 月日未详";
            }
            if (day.Length<10 || d.Year!=today.Year) DatePart(label,d.Year,"年");
            if (day.Length>=7) DatePart(label,d.Month,"月");
            if (day.Length==10) DatePart(label,d.Day,"日");
            label.Inlines.Add(new Run("   "+note) { FontWeight=FontWeights.Normal, Foreground=Ui.Muted, FontSize=13 });
            header.Children.Add(label);
            block.Children.Add(new Border { Child=header,BorderThickness=new Thickness(0,0,0,1),
                BorderBrush=Ui.Line,Padding=new Thickness(0,0,0,4),Margin=new Thickness(0,0,0,4) });
            page.Children.Add(card);
            return block;
        }

        private static void DatePart(TextBlock label,int value,string unit)
        {
            label.Inlines.Add(new Run(value.ToString(CultureInfo.InvariantCulture)) {
                FontFamily=new FontFamily("Times New Roman"),FontStyle=FontStyles.Italic,FontSize=22,FontWeight=FontWeights.Normal });
            label.Inlines.Add(new Run(" "+unit+" ") { FontWeight=FontWeights.Normal });
        }

        Button Envelope(Entry entry,int index)
        {
            var label="写给未来的自己";
            if(entry.Plan!=null)label+="    ·    "+entry.Plan.Date+"  开启";
            var row=new Button { Style=Ui.Style("RowButton"),Tag=entry.Id,Padding=new Thickness(2,8,8,8) };
            var envelope=new DockPanel();
            envelope.Children.Add(Ui.Icon("inbox",18,Ui.Green));
            envelope.Children.Add(new TextBlock {Text=label,Margin=new Thickness(10,0,0,0),TextWrapping=TextWrapping.Wrap});
            row.Content=envelope;
            row.Foreground=Ui.Green;
            AutomationProperties.SetName(row,Day(entry)+"  "+label);
            AutomationProperties.SetAutomationId(row,"entryOpen");
            row.Click+=delegate {
                state.Offset=scroll.VerticalOffset;
                state.SelectedId=entry.Id;
                state.SelectedIndex=index;
                var mailbox=host as ILetterHost;
                if(mailbox!=null)mailbox.OpenLetter(entry.Id);
                else host.Inbox();
            };
            return row;
        }

        private Button EntryRow(Entry entry, int index,out Button toggle)
        {
            string time=entry.Precision=="instant"?entry.Written.Substring(11,5):"时间未记";
            string preview=entry.Text.TrimEnd('\r','\n');
            string badges=entry.Source=="reply"?"回信":"";
            preview=ListText.Display(preview);
            var body=new DockPanel();
            var clock=new TextBlock { Text=time, FontFamily=Ui.BodyFace,
                FontSize=time.Length==5?14:13, Width=68, Foreground=Ui.Muted, Margin=new Thickness(0,4,0,0) };
            AutomationProperties.SetAutomationId(clock,"rowTime");
            var stamp=new StackPanel {Orientation=Orientation.Horizontal,Width=69};
            clock.Width=time.Length==5?48:64;stamp.Children.Add(clock);
            if(entry.Source=="reply") {
                var mark=Ui.Label("↩");mark.ToolTip="这条是回信";mark.FontSize=13;
                mark.Margin=new Thickness(0,4,0,0);AutomationProperties.SetAutomationId(mark,"replyMark");
                stamp.Children.Add(mark);
            }
            body.Children.Add(stamp);
            if(entry.Photos.Count>0) {
                var thumb=MediaPanel.Thumb(host,entry,0,46);
                thumb.Margin=new Thickness(0,1,10,1);
                body.Children.Add(thumb);
                if(preview.Length==0)preview=entry.Photos.Count+" 张图片";
            }
            var text=new EntryPreview(preview,state.Query,state.Expanded.Contains(entry.Id));
            string accessible=text.Accessible;
            toggle=text.Toggle;
            if(entry.Photos.Count>0)toggle.Margin=new Thickness(122,0,0,6);
            if(entry.Tags.Count>0) {
                var stack=new StackPanel();
                stack.Children.Add(text);
                var tags=Ui.Label("#"+String.Join("   #",entry.Tags));
                tags.TextWrapping=TextWrapping.NoWrap;
                tags.TextTrimming=TextTrimming.CharacterEllipsis;
                tags.Foreground=Ui.ColorOf("#64699B");
                tags.FontSize=13; tags.Margin=new Thickness(0,3,0,0);
                stack.Children.Add(tags);
                body.Children.Add(stack);
            } else body.Children.Add(text);
            var open=new Button { Content=body, Tag=entry.Id, Style=Ui.Style("RowButton"), Margin=new Thickness(0),
                Padding=new Thickness(2,8,8,8), HorizontalContentAlignment=HorizontalAlignment.Stretch };
            Ui.Polish(open);AutomationProperties.SetAutomationId(open,"entryOpen");
            text.Toggle.Click+=delegate {
                // If the start of a long entry is above the viewport when the
                // reader collapses it, keep that entry visible, not one below.
                double offset=scroll.VerticalOffset+Math.Min(0,open.TranslatePoint(new Point(),scroll).Y);
                text.SetExpanded(!text.Expanded);
                if(text.Expanded)state.Expanded.Add(entry.Id);
                else state.Expanded.Remove(entry.Id);
                scroll.ScrollToVerticalOffset(offset);
            };
            if(accessible.Length>96)
                accessible=accessible.Substring(0,char.IsHighSurrogate(accessible[95])?95:96)+"…";
            AutomationProperties.SetName(open,Day(entry)+" "+time+" "+badges+" "+accessible);
            open.Click+=delegate {
                state.Offset=scroll.VerticalOffset;
                state.SelectedId=entry.Id;
                state.SelectedIndex=index;
                host.Detail(entry.Id);
            };
            return open;
        }
        private static string Stamp(string date)
        {
            return date.Substring(0, Math.Min(date.Length, 16)).Replace("T", " ");
        }

        private static TextBlock Heading(Entry entry)
        {
            var stamp = entry.Precision == "year" ? entry.Written.Substring(0, 4) + " 年" :
                entry.Precision == "month" ? entry.Written.Substring(0, 7) :
                entry.Precision == "day" ? Revisit.Written(entry) : Stamp(entry.Written);
            var label=Ui.Label(stamp);
            label.Foreground = Ui.Muted;
            return label;
        }

        private static TextBox ReadOnlyText()
        {
            return new TextBox {
                IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true,
                FontSize = 17, BorderThickness = new Thickness(0), Foreground = Ui.Ink, Background = Brushes.Transparent,
                Padding = new Thickness(0), Margin = new Thickness(0, 8, 0, 8)
            };
        }

        // Keep literal list markers available for ordinary selection and copying.
        internal static void AddReading(Panel panel,TextBox reader,string original)
        {
            string formatted=ListText.Display(original);
            Ui.WritingStyle(reader);
            reader.Text=formatted;
            panel.Children.Add(reader);
            if(formatted==original)return;
            var toggle=new Button { Content="查看原始文本",Style=Ui.Style("LinkButton"),
                HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,8),Padding=new Thickness(0,3,6,3),FontSize=13 };
            AutomationProperties.SetAutomationId(toggle,"literalText");
            bool literal=false;
            toggle.Click+=delegate {
                literal=!literal;
                reader.Text=literal?original:formatted;
                toggle.Content=literal?"恢复列表排版":"查看原始文本";
            };
            panel.Children.Add(toggle);
        }

        static Button Tool(string id,string label,Action action,string icon=null) {
            var b=Ui.Quiet(Ui.Button(label,action),id=="saveEdit");
            b.Padding=new Thickness(9,7,9,7);b.ToolTip=label;
            AutomationProperties.SetAutomationId(b,id);AutomationProperties.SetName(b,label);
            if(icon!=null)b.Content=Ui.Icon(icon,18,Ui.Muted);
            return b;
        }

        private void ShowDetail(Entry entry,Button back) {
            var heading=new DockPanel {Margin=new Thickness(0,0,0,14)};
            back.Content=Ui.Icon("back",18,Ui.Green);back.ToolTip="返回原笺簿";
            back.Margin=new Thickness(0,0,10,0);Ui.Polish(back);
            heading.Children.Add(back);
            var commands=new StackPanel{Orientation=Orientation.Horizontal};
            DockPanel.SetDock(commands,Dock.Right);heading.Children.Add(commands);
            var dateLabel=Heading(entry);dateLabel.FontSize=15;dateLabel.Margin=new Thickness(0);dateLabel.VerticalAlignment=VerticalAlignment.Center;
            heading.Children.Add(dateLabel);page.Children.Add(heading);
            var more=new WrapPanel {Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Right,
                Margin=new Thickness(0,0,0,10)};
            page.Children.Add(more);
            var reading=new StackPanel();
            var body=ReadOnlyText();
            AutomationProperties.SetAutomationId(body,"original");
            AddReading(reading,body,entry.Text);
            if(String.IsNullOrWhiteSpace(entry.Text))body.Visibility=Visibility.Collapsed;
            page.Children.Add(reading);
            var edit=new StackPanel {Visibility=Visibility.Collapsed};
            var box=new JournalBox{FontSize=17,MinHeight=88,MaxHeight=230,Padding=new Thickness(9),BorderBrush=Ui.Line};
            Ui.WritingStyle(box);box.BorderThickness=new Thickness(0);box.Padding=new Thickness(0);box.Margin=new Thickness(0,8,0,12);
            AutomationProperties.SetAutomationId(box,"bodyEditor");
            edit.Children.Add(box);page.Children.Add(edit);
            var pencil=Tool("editBody","编辑正文",delegate{
                if(edit.Visibility==Visibility.Visible){box.Focus();return;}
                more.Visibility=Visibility.Collapsed;if(plan!=null)plan.Close();
                reading.Visibility=Visibility.Collapsed;edit.Visibility=Visibility.Visible;
                box.Text=entry.Text;box.Focus();box.CaretIndex=box.Text.Length;
            },"pen");
            unfinished=()=>edit.Visibility==Visibility.Visible && box.Text!=entry.Text;
            Action cancel=delegate {
                if(HasEdit && MessageBox.Show(host.Shell,"放弃尚未保存的正文修改？","取消修改",
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                edit.Visibility=Visibility.Collapsed;reading.Visibility=Visibility.Visible;pencil.Focus();
            };
            Action save=delegate {
                if(edit.Visibility!=Visibility.Visible)return;
                if(entry.Photos.Count==0 && String.IsNullOrWhiteSpace(box.Text)){host.Notice("正文不能为空");return;}
                try {
                    thread.Flush();
                    host.Store.EditBody(entry.Id,entry.Hash,box.Text);
                } catch {host.Notice("正文未保存，输入已保留，请重试。");box.Focus();return;}
                edit.Visibility=Visibility.Collapsed;
                host.Detail(entry.Id);host.Notice("正文已保存");
            };
            box.Submit+=save;
            var editActions=Ui.Row(Tool("cancelEdit","取消",cancel),Tool("saveEdit","保存  ↵",save));
            ((Button)editActions.Children[1]).ToolTip="保存  Ctrl + Enter";
            editActions.HorizontalAlignment=HorizontalAlignment.Right;
            edit.Children.Add(editActions);
            commands.Children.Add(Star(entry,null));commands.Children.Add(pencil);
            commands.Children.Add(Tool("detailMore","•••",delegate {
                if(HasEdit){host.Notice("请先保存或取消正文修改");return;}
                more.Visibility=more.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            }));
            if(entry.Photos.Count>0)page.Children.Add(MediaPanel.Strip(host,entry));
            page.Children.Add(EditTags(entry));
            thread=new ThreadView(host,entry.Id);
            if(entry.Private) {
                page.Children.Add(Tool("convertLegacy","此记录沿用旧版限制 · 转为普通笔记",delegate {
                    if(HasEdit)return;
                    if(MessageBox.Show(host.Shell,"转为普通笔记后，将恢复关联展示并允许参与重读。继续吗？","解除旧版限制",
                        MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    host.Store.SetPrivate(entry.Id,false);host.Detail(entry.Id);
                }));
            } else if(!entry.IsLetter) {
                DateTime? selected=Revisit.Active(entry)?DateTime.ParseExact(entry.Plan.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture):(DateTime?)null;
                plan=new DateStrip(host.Clock,false,selected,d=>{
                    if(HasEdit){host.Notice("请先保存正文");return false;}
                    if(!d.HasValue && !selected.HasValue)return true;
                    try {
                        thread.Flush();
                        host.Store.Schedule(entry.Id,d.HasValue?Revisit.Day(d.Value):null,d.HasValue?host.Clock.Zone:null,d.HasValue?"pending":"cancelled");
                    } catch {host.Notice("预约未保存，请重试。");return false;}
                    host.Detail(entry.Id);host.Notice(d.HasValue?"已预约重读":"已取消预约");return true;
                });
                more.Children.Add(Tool("managePlan",selected.HasValue?"修改预约":"预约重读",delegate {
                    more.Visibility=Visibility.Collapsed;plan.Open();
                },"clock"));
                var manage=(Button)more.Children[0];
                manage.Content=Ui.Row(Ui.Icon("clock",16,Ui.Green),new TextBlock{Text=selected.HasValue?"  修改预约":"  预约重读"});
            }
            var delete=Tool("deleteEntry","删除此条",()=>Remove(entry,false));delete.Foreground=Ui.Red;more.Children.Add(delete);
            if(entry.ParentId!=null || host.Store.Find("","").Any(e=>e.ParentId==entry.Id)) {
                var all=Tool("deleteThread","删除整串",()=>Remove(entry,true));all.Foreground=Ui.Red;more.Children.Add(all);
            }
            page.Children.Add(thread);
            PreviewKeyDown+=(sender,e)=>{
                if(e.Key!=Key.Escape || box.IsComposing())return;
                if(plan!=null && plan.Editing)plan.Close();
                else if(more.Visibility==Visibility.Visible)more.Visibility=Visibility.Collapsed;
                else if(edit.Visibility==Visibility.Visible)cancel();
                else return;
                e.Handled=true;
            };
        }

        private void Remove(Entry entry, bool entire)
        {
            var entries = host.Store.Find("", "");
            int replies = entries.Count(e => e.ParentId == entry.Id);
            string warning = "此条有 " + replies + " 封直接回信。";
            if (entire)
            {
                var parents = entries.ToDictionary(e => e.Id);
                var first = entry;
                while (first.ParentId != null && parents.ContainsKey(first.ParentId))
                    first = parents[first.ParentId];
                var queue = new Queue<Entry>();
                var children = entries.ToLookup(e => e.ParentId);
                queue.Enqueue(first);
                int count = 0;
                while (queue.Count > 0)
                {
                    count++;
                    foreach (var child in children[queue.Dequeue().Id]) queue.Enqueue(child);
                }
                warning += "确定永久删除整串共 " + count + " 条原文和回信？其他分支和旧版受限记录也会删除。";
            }
            else warning += "确定永久删除这 1 条记录？独立回信将保留，与这条原文解除关联。";
            warning += "\n\n相关图片、标签、修订、草稿和预约也会删除。外部导出和备份不受影响。此操作无法撤销。";
            if (MessageBox.Show(host.Shell, warning, entire ? "确认删除整串" : "确认删除此条",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            Flush();
            host.Store.Remove(entry.Id, entire);
            host.Library();
        }
    }
}
