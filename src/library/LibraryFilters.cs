using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Yuanjian
{
    public sealed partial class LibraryView
    {
        private Button all, favorites, calendarToggle;
        private MonthShelf calendar;

        private static FrameworkElement StarIcon(bool filled)
        {
            var drawing=new Canvas { Width=24,Height=24 };
            drawing.Children.Add(new Path {
                Data=Geometry.Parse("M12,2.4 L15,8.4 21.7,9.4 16.85,14.1 18,20.8 12,17.65 6,20.8 7.15,14.1 2.3,9.4 9,8.4 Z"),
                Stroke=filled?Ui.Accent:Ui.Muted, StrokeThickness=1.7, StrokeLineJoin=PenLineJoin.Round,
                Fill=filled?Ui.Accent:Brushes.Transparent
            });
            return new Viewbox { Child=drawing, Width=18, Height=18, IsHitTestVisible=false, VerticalAlignment=VerticalAlignment.Center };
        }

        private static FrameworkElement Caption(FrameworkElement glyph,string text)
        {
            var panel=new StackPanel { Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center };
            panel.Children.Add(glyph);
            panel.Children.Add(new TextBlock { Text=text,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,0,0) });
            return panel;
        }

        private static Button FilterButton(string id,string text,Action action)
        {
            var button=Ui.Button(text,action);
            button.Style=Ui.Style("GhostButton");
            Ui.Polish(button,14);button.VerticalAlignment=VerticalAlignment.Center;
            button.Padding=new Thickness(14,6,14,6);
            AutomationProperties.SetAutomationId(button,id);
            AutomationProperties.SetName(button,text);
            return button;
        }

        private UIElement FilterBar(FrameworkElement heading)
        {
            var header=new DockPanel();
            searchToggle=FilterButton("searchToggle","搜索",()=>ShowSearch(!state.SearchOpen,true));
            searchToggle.Content=Ui.Icon("search",18);
            searchToggle.Padding=new Thickness(9,7,9,7);
            searchToggle.Margin=new Thickness(0,0,6,0);
            var choices=new StackPanel { Orientation=Orientation.Horizontal };
            all=FilterButton("filterAll","全部",()=>SetFilter(false));
            favorites=FilterButton("filterStarred","收藏",()=>SetFilter(true));
            choices.Children.Add(all);
            choices.Children.Add(favorites);
            calendarToggle=FilterButton("calendarToggle","日历",delegate {
                state.CalendarOpen=!state.CalendarOpen;
                Search();
            });
            calendarToggle.Content=Caption(Ui.Icon("calendar",17),"日历");
            calendarToggle.Margin=new Thickness(12,0,0,0);
            calendarToggle.ToolTip="按原写作日期查看";
            DockPanel.SetDock(calendarToggle,Dock.Right);
            header.Children.Add(calendarToggle);
            DockPanel.SetDock(choices,Dock.Right);
            header.Children.Add(choices);
            var tagBar=TagBar();
            DockPanel.SetDock(tagBar,Dock.Right);
            header.Children.Add(tagBar);
            DockPanel.SetDock(searchToggle,Dock.Right);
            header.Children.Add(searchToggle);
            tagFilter.Width=118;
            calendarToggle.Padding=all.Padding=favorites.Padding=new Thickness(8,6,8,6);
            calendarToggle.Margin=new Thickness(4,0,0,0);
            header.Children.Add(heading);
            return header;
        }

        private void SetFilter(bool starred)
        {
            state.StarredOnly=starred;
            Search();
        }

        private static void Select(Button button,bool active)
        {
            button.Background=active?Ui.Tint:Brushes.Transparent;
            button.Foreground=active?Ui.Green:Ui.Muted;
            button.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
            AutomationProperties.SetItemStatus(button,active?"已选中":"未选中");
        }

        private void UpdateFilters()
        {
            Select(all,!state.StarredOnly);
            Select(favorites,state.StarredOnly);
            Select(calendarToggle,state.CalendarOpen);
            favorites.Content=Caption(StarIcon(state.StarredOnly),"收藏");
            calendar.Visibility=state.CalendarOpen?Visibility.Visible:Visibility.Collapsed;
        }

        private DateTime MonthOf(string value)
        {
            DateTime first;
            if(!DateTime.TryParseExact(value,new[]{"yyyy-MM-dd","yyyy-MM","yyyy"},CultureInfo.InvariantCulture,
                DateTimeStyles.None,out first)) first=host.Clock.Now.Date;
            return new DateTime(first.Year,first.Month,1);
        }

        private void AddCalendar(DockPanel layout)
        {
            if(state.Month==default(DateTime) && state.Date.Length==0)state.Month=MonthOf("");
            calendar=new MonthShelf(host.Clock,delegate(string filter) {
                if(filter=="")state.CalendarOpen=false;
                date.Text=filter;
                Search();
                if(filter=="")calendarToggle.Focus();
            });
            DockPanel.SetDock(calendar,Dock.Right);
            layout.Children.Add(calendar);
            SizeChanged+=(s,e)=>calendar.Width=e.NewSize.Width<690?264:304;
        }

        // Tab keeps advancing through the text rows. Ctrl+D toggles the current row;
        // arrow keys also allow moving onto the star button and back for Enter/Space.
        private UIElement WithStar(Button row,Entry entry,int index)
        {
            var container=new DockPanel();
            var star=Star(entry,delegate {
                if(!state.StarredOnly)return;
                double before=scroll.VerticalOffset;
                Refresh();
                if(rows.Count==0) { favorites.Focus(); return; }
                rows[Math.Min(index,rows.Count-1)].Focus();
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                    if(IsLoaded)scroll.ScrollToVerticalOffset(before);
                }));
            });
            star.IsTabStop=false;
            // Keep the hit target and keyboard navigation fixed as the icon fades in.
            Action showStar=delegate {
                star.Opacity=container.IsMouseOver || container.IsKeyboardFocusWithin ||
                    AutomationProperties.GetItemStatus(star)=="已收藏" || SystemParameters.HighContrast ? 1 : 0;
            };
            container.MouseEnter+=delegate {showStar();};
            container.MouseLeave+=delegate {showStar();};
            container.IsKeyboardFocusWithinChanged+=delegate {showStar();};
            star.Click+=delegate {showStar();};
            showStar();
            DockPanel.SetDock(star,Dock.Right);
            container.Children.Add(star);
            container.Children.Add(row);
            AutomationProperties.SetHelpText(row,"按 Ctrl+D 切换收藏，按向右键聚焦星标");
            row.KeyDown+=(s,e)=> {
                if(e.Key==Key.Right) { e.Handled=true;star.Focus(); }
                else if(e.Key==Key.D && Keyboard.Modifiers==ModifierKeys.Control) {
                    e.Handled=true;
                    if(!e.IsRepeat)star.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            };
            star.KeyDown+=(s,e)=> {
                if(e.Key==Key.Left) { e.Handled=true;row.Focus(); }
            };
            return container;
        }

        private Button Star(Entry entry,Action after)
        {
            bool detail=after==null;
            var button=new Button { Style=Ui.Style("GhostButton"),Tag=entry.Id, Padding=new Thickness(7),
                VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0) };
            Ui.Polish(button);AutomationProperties.SetAutomationId(button,detail?"detailStar":"entryStar");
            bool active=entry.Starred;
            Action render=delegate {
                string label=active?"取消收藏":"收藏";
                button.Content=StarIcon(active);
                button.ToolTip=label+(detail?"":"  Ctrl+D");
                AutomationProperties.SetName(button,label);
                AutomationProperties.SetItemStatus(button,active?"已收藏":"未收藏");
            };
            render();
            button.Click+=delegate {
                try { host.Store.SetStarred(entry.Id,!active); }
                catch(Exception ex) {
                    Diagnostics.Record(ex);
                    host.Notice("收藏状态未保存，请重试。");
                    return;
                }
                active=!active;
                render();
                host.Notice(active?"已收藏":"已取消收藏");
                if(after!=null)after();
            };
            return button;
        }
    }
}
