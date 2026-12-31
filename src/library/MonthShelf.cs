using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Yuanjian
{
    // An inline month view belongs to the journal window, including its lock/preview protection.
    internal sealed class MonthShelf : ScrollViewer
    {
        private readonly IClock clock;
        private readonly Action<string> select;
        private readonly Button prev,next;
        private readonly TextBox year;
        private readonly ComboBox month;
        private readonly UniformGrid days=new UniformGrid { Columns=7 };
        private DateTime first;
        private bool updating;

        private static Button Link(string id,string title,Action click)
        {
            var button=Ui.Button(title,click);
            button.Style=Ui.Style("LinkButton");
            button.Padding=new Thickness(5);
            AutomationProperties.SetAutomationId(button,id);
            AutomationProperties.SetName(button,title);
            return button;
        }

        public MonthShelf(IClock clock,Action<string> select)
        {
            this.clock=clock;
            this.select=select;
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
            Focusable=false;
            Width=304;
            Margin=new Thickness(12,0,0,0);
            var body=new StackPanel();
            var card=new Border {Child=body,Background=Ui.Paper,BorderThickness=new Thickness(1),BorderBrush=Ui.Line,CornerRadius=new CornerRadius(16)};
            card.Padding=new Thickness(12);
            card.VerticalAlignment=VerticalAlignment.Top;
            Content=card;

            var controls=new DockPanel();
            prev=Link("calPrev","上月",()=>ShowMonth(first.AddMonths(-1)));
            next=Link("calNext","下月",()=>ShowMonth(first.AddMonths(1)));
            var left=Ui.Icon("arrow",16);
            left.RenderTransformOrigin=new Point(.5,.5);
            left.RenderTransform=new RotateTransform(180);
            prev.Content=left;next.Content=Ui.Icon("arrow",16);
            prev.ToolTip="上一个月";next.ToolTip="下一个月";
            DockPanel.SetDock(next,Dock.Right);
            controls.Children.Add(prev);
            controls.Children.Add(next);
            var picker=new StackPanel { Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Center };
            year=new TextBox { Width=56,Height=32,Padding=new Thickness(2),MaxLength=4,
                VerticalContentAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center,
                ToolTip="输入年份后按 Enter，或用上下键切换年份" };
            AutomationProperties.SetAutomationId(year,"calYear");
            AutomationProperties.SetName(year,"年份");
            year.KeyDown+=(s,e)=> {
                if(e.Key!=Key.Return && e.Key!=Key.Up && e.Key!=Key.Down)return;
                e.Handled=true;
                int y=ReadYear();
                if(e.Key!=Key.Return)y=Math.Max(1,Math.Min(9999,y+(e.Key==Key.Up?1:-1)));
                ShowMonth(new DateTime(y,first.Month,1));
                year.SelectAll();
            };
            var unit=Ui.Label("年");
            unit.Margin=new Thickness(4,0,6,0);
            unit.VerticalAlignment=VerticalAlignment.Center;
            month=new ComboBox { Width=70, Height=32, Padding=new Thickness(6,0,23,0),
                ItemsSource=Enumerable.Range(1,12).Select(n=>n+" 月").ToArray() };
            AutomationProperties.SetAutomationId(month,"calMonth");
            AutomationProperties.SetName(month,"月份");
            month.SelectionChanged+=delegate {
                if(!updating && month.SelectedIndex>=0)ShowMonth(new DateTime(ReadYear(),month.SelectedIndex+1,1));
            };
            picker.Children.Add(year);picker.Children.Add(unit);picker.Children.Add(month);
            controls.Children.Add(picker);
            body.Children.Add(controls);

            var week=new UniformGrid { Columns=7, Margin=new Thickness(0,14,0,6) };
            foreach(char c in "一二三四五六日")
                week.Children.Add(new TextBlock { Text=c.ToString(),FontSize=12,Foreground=c=='六'||c=='日'?Ui.Accent:Ui.Muted,TextAlignment=TextAlignment.Center });
            body.Children.Add(week);
            body.Children.Add(days);
            var line=new Border { Height=1,Background=Ui.Line,Margin=new Thickness(4,10,4,6) };
            body.Children.Add(line);
            var bottom=new DockPanel();
            var all=Link("calAll","查看全部日期",()=>select(""));
            all.HorizontalAlignment=HorizontalAlignment.Right;
            var today=Link("calToday","今天",()=>ShowDay(clock.Now.Date));
            bottom.Children.Add(today);
            bottom.Children.Add(all);
            body.Children.Add(bottom);
            SizeChanged+=(s,e)=> {
                bool small=e.NewSize.Height<320;
                card.Padding=small?new Thickness(10,5,10,5):new Thickness(12);
                card.Margin=new Thickness(0);
                line.Margin=small?new Thickness(4,2,4,1):new Thickness(4,10,4,6);
                week.Margin=small?new Thickness(0,2,0,1):new Thickness(0,14,0,6);
                year.Height=month.Height=small?27:32;
                prev.Padding=next.Padding=all.Padding=today.Padding=small?new Thickness(5,1,5,1):new Thickness(5);
                FitDays();
            };
        }

        private void FitDays()
        {
            if(ActualHeight<=0 || days.Children.Count==0)return;
            int rows=(days.Children.Count+6)/7;
            bool small=ActualHeight<320;
            double rowHeight=Math.Floor(Math.Max(39,Math.Min(46,(ActualHeight-(small?85:141))/rows)));
            foreach(var cell in days.Children.OfType<Button>()) {
                cell.Margin=small?new Thickness(1,0,1,0):new Thickness(1);
                cell.Height=rowHeight-(small?0:2);
                cell.FontSize=small?12:14;
            }
        }

        private int ReadYear()
        {
            int y;
            return int.TryParse(year.Text,NumberStyles.None,CultureInfo.InvariantCulture,out y) && y>=1 && y<=9999?y:first.Year;
        }

        private void ShowMonth(DateTime value) { select(value.ToString("yyyy-MM",CultureInfo.InvariantCulture)); }
        private void ShowDay(DateTime value) { select(value.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)); }

        public void Update(DateTime value,string selected,IEnumerable<string> written)
        {
            first=value;
            updating=true;
            year.Text=value.ToString("yyyy",CultureInfo.InvariantCulture);
            month.SelectedIndex=value.Month-1;
            updating=false;
            prev.IsEnabled=value.Year!=1 || value.Month!=1;
            next.IsEnabled=value.Year!=9999 || value.Month!=12;
            // Never assign a year-only or month-only record to day 1.
            var counts=written.Where(d=>d.Length==10).GroupBy(d=>d).ToDictionary(g=>g.Key,g=>g.Count());
            bool refocus=days.IsKeyboardFocusWithin;
            days.Children.Clear();
            int lead=((int)value.DayOfWeek+6)%7;
            for(int i=0;i<lead;i++)days.Children.Add(new Border());
            int length=DateTime.DaysInMonth(value.Year,value.Month);
            for(int i=0;i<length;i++) {
                DateTime day=value.AddDays(i);
                string key=day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
                int count;
                counts.TryGetValue(key,out count);
                var cell=Cell(day,key,count,key==selected);
                days.Children.Add(cell);
                if(refocus && key==selected)cell.Focus();
            }
            FitDays();
        }

        private Button Cell(DateTime day,string key,int count,bool active)
        {
            bool today=day==clock.Now.Date;
            string holiday=CalendarKit.Holiday(day);
            bool weekend=day.DayOfWeek==DayOfWeek.Saturday || day.DayOfWeek==DayOfWeek.Sunday;
            string label=key+" · "+count+" 条";
            var cell=Link("calDay-"+key,label+(holiday==""?"":" · "+holiday),()=>ShowDay(day));
            cell.Tag=key;
            cell.ToolTip=label;
            cell.Height=40;
            cell.Margin=new Thickness(1);
            cell.Padding=new Thickness(0);
            cell.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            cell.VerticalContentAlignment=VerticalAlignment.Stretch;
            cell.Background=active?Ui.Green:today?Ui.Tint:Brushes.Transparent;
            cell.Foreground=active?Brushes.White:today?Ui.Green:weekend?Ui.Accent:Ui.Ink;
            AutomationProperties.SetItemStatus(cell,active?"已选中":"未选中");
            var face=new Grid();
            face.RowDefinitions.Add(new RowDefinition());
            face.RowDefinitions.Add(new RowDefinition {Height=new GridLength(13)});
            face.RowDefinitions.Add(new RowDefinition {Height=new GridLength(4)});
            face.Children.Add(new TextBlock { Text=day.Day.ToString(),HorizontalAlignment=HorizontalAlignment.Center,
                FontWeight=today||active?FontWeights.SemiBold:FontWeights.Normal,
                FontFamily=new FontFamily("Segoe UI"), VerticalAlignment=VerticalAlignment.Bottom });
            if(holiday!="") {
                var caption=new TextBlock { Text=holiday,FontSize=10.5, Foreground=active?Brushes.White:Ui.Accent };
                AutomationProperties.SetAutomationId(caption,"calHoliday");
                var labelBox=new Viewbox { Child=caption, StretchDirection=StretchDirection.DownOnly };
                Grid.SetRow(labelBox,1);
                face.Children.Add(labelBox);
            }
            if(count>0) {
                var dot=new Ellipse { Width=4,Height=4,Margin=new Thickness(0),
                    VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,
                    Fill=active?Brushes.White:Ui.Green };
                AutomationProperties.SetAutomationId(dot,"calDot");
                Grid.SetRow(dot,2);
                face.Children.Add(dot);
            }
            if(!active)Ui.Polish(cell,10);
            cell.Content=face;
            return cell;
        }
    }
}
