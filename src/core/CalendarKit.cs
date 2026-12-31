using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Text.RegularExpressions;

namespace Yuanjian {
 public static class ListText {
    // Display only. Never feed this transformation to the store or clipboard.
    public static string Display(string original) {
        return Regex.Replace(original??"", @"(^|[\r\n])([ \t]*)[-*][ \t]+(?=\S)", "$1$2•  ");
    }
 }

 public static partial class CalendarKit {
    static readonly ChineseLunisolarCalendar Lunar=new ChineseLunisolarCalendar();
    static readonly string[] Terms="小寒 大寒 立春 雨水 惊蛰 春分 清明 谷雨 立夏 小满 芒种 夏至 小暑 大暑 立秋 处暑 白露 秋分 寒露 霜降 立冬 小雪 大雪 冬至".Split(' ');
    static string Traditional(DateTime d) {
        if(d<Lunar.MinSupportedDateTime || d>=Lunar.MaxSupportedDateTime.Date)return "";
        int year=Lunar.GetYear(d),m=Lunar.GetMonth(d),leap=Lunar.GetLeapMonth(year);
        if(Lunar.GetYear(d.AddDays(1))!=year)return "除夕";
        if(m==leap)return "";
        if(leap>0 && m>leap)m--;
        switch(m*100+Lunar.GetDayOfMonth(d)) {
            case 101:return "春节";case 115:return "元宵";case 505:return "端午";
            case 707:return "七夕";case 815:return "中秋";case 909:return "重阳";
            case 1208:return "腊八";default:return "";
        }
    }
    public static string SolarTerm(DateTime d) {
        if(d.Year<1901 || d.Year>2100)return "";
        string days=TermDays[d.Year-1901];
        int n=(d.Month-1)*2;
        for(int i=n;i<n+2;i++)
            if(d.Day==(days[i*2]-'0')*10+days[i*2+1]-'0')return Terms[i];
        return "";
    }
    public static string Holiday(DateTime d) {
        string lunar=Traditional(d.Date);
        if(lunar!="")return lunar;
        switch(d.Month*100+d.Day) {
            case 101:return "元旦";case 214:return "情人节";case 308:return "妇女节";
            case 501:return "劳动节";case 504:return "青年节";case 601:return "儿童节";
            case 910:return "教师节";case 1001:return "国庆";case 1225:return "圣诞";
        }
        if(d.DayOfWeek==DayOfWeek.Sunday) {
            if(d.Month==5 && d.Day>=8 && d.Day<=14)return "母亲节";
            if(d.Month==6 && d.Day>=15 && d.Day<=21)return "父亲节";
        }
        return SolarTerm(d);
    }
    public static DateTime? NextSpring(DateTime today) {
        for(int y=today.Year;y<=today.Year+1;y++) {
            if(y<1901 || y>2100)continue;
            DateTime day=Lunar.ToDateTime(y,1,1,0,0,0,0);
            if(day>today.Date)return day;
        }
        return null;
    }
    internal sealed class InlineMonth {
        readonly bool showLetterDates;
        readonly DateTime? selectedDate;
        readonly Action<DateTime> accept;
        readonly DateTime earliest;
        public readonly StackPanel Panel=new StackPanel {Width=308};
        readonly StackPanel panel;
        readonly UniformGrid sideDates;
        DateTime month,today;
        readonly bool compact;
        public InlineMonth(DateTime? selected,IClock clock,bool letter,Action<DateTime> confirm,bool compact=false) {
            this.compact=compact;
            if(compact && letter) {
                Panel.Width=388;Panel.Orientation=Orientation.Horizontal;
                sideDates=new UniformGrid {Columns=1,Width=82,VerticalAlignment=VerticalAlignment.Center};
                Panel.Children.Add(sideDates);
                Panel.Children.Add(new Border {Width=1,Background=Ui.Line,Margin=new Thickness(8,3,13,3)});
                panel=new StackPanel {Width=284};
                Panel.Children.Add(panel);
            } else {
                if(compact)Panel.Width=284;
                panel=Panel;
            }
            selectedDate=selected;accept=confirm;
            showLetterDates=letter;today=clock.Now.Date;earliest=letter?today.AddDays(1):today;
            var d=selected??earliest;
            month=new DateTime(d.Year,d.Month,1);
            Draw();
            panel.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.PageDown || e.Key==Key.PageUp) {e.Handled=true;Move(e.Key==Key.PageDown?1:-1);}
            };
        }
        void Move(int delta) {
            if((month.Year-1)*12+month.Month+delta<1 || (month.Year-1)*12+month.Month+delta>9999*12)return;
            var focused=Keyboard.FocusedElement as Button;
            string id=focused==null?null:AutomationProperties.GetAutomationId(focused);
            month=month.AddMonths(delta);Draw();
            if(compact && focused!=null) {
                var header=(DockPanel)panel.Children[0];
                var center=(StackPanel)header.Children[2];
                var target=id=="prevYear"?header.Children[0]:id=="nextYear"?header.Children[1]:center.Children[delta<0?0:2];
                target.Focus();
            }
        }
        bool Allowed(DateTime d) {
            return d>=earliest;
        }
        Button Control(string label,Action action,string id) {
            var b=Ui.Button(label,action);
            b.Style=Ui.Style("GhostButton");b.FontSize=13;b.Padding=new Thickness(3,4,3,4);
            AutomationProperties.SetAutomationId(b,id);return b;
        }
        void Select(DateTime day) {
            if(!Allowed(day))return;
            accept(day);
        }
        void Shortcut(Panel row,string text,DateTime d) {
            var b=Control(text,()=>Select(d),"quick"+text);
            if(compact){b.Height=34;b.Padding=new Thickness(2);Ui.Polish(b);}
            b.IsEnabled=Allowed(d);
            b.ToolTip=Revisit.Day(d);
            row.Children.Add(b);
        }
        void Draw() {
            panel.Children.Clear();
            var header=new DockPanel {Margin=new Thickness(0,0,0,5)};
            var prev=Control(compact?"«":"‹",()=>Move(compact?-12:-1),compact?"prevYear":"prevMonth");
            var next=Control(compact?"»":"›",()=>Move(compact?12:1),compact?"nextYear":"nextMonth");
            prev.Width=next.Width=32;prev.FontSize=next.FontSize=21;
            AutomationProperties.SetName(prev,compact?"上一年":"上个月");AutomationProperties.SetName(next,compact?"下一年":"下个月");
            DockPanel.SetDock(next,Dock.Right);header.Children.Add(prev);header.Children.Add(next);
            var mid=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            if(compact) {
                var back=Control("‹",()=>Move(-1),"prevMonth");
                var forward=Control("›",()=>Move(1),"nextMonth");
                AutomationProperties.SetName(back,"上个月");AutomationProperties.SetName(forward,"下个月");
                foreach(var arrow in new[]{back,forward,prev,next}) {
                    arrow.Width=arrow.Height=32;arrow.FontSize=19;arrow.Padding=new Thickness(0);
                    arrow.Foreground=Ui.Muted;Ui.Polish(arrow);
                }
                mid.Children.Add(back);
                mid.Children.Add(new TextBlock {Text=month.ToString("yyyy 年 M 月"),Width=113,TextAlignment=TextAlignment.Center,
                    VerticalAlignment=VerticalAlignment.Center,FontSize=15,Foreground=Ui.Ink,FontWeight=FontWeights.Medium});
                mid.Children.Add(forward);
            } else {
            var year=new TextBox {Width=59,Text=month.Year.ToString("0000"),MaxLength=4,Padding=new Thickness(4,3,4,3),TextAlignment=TextAlignment.Center};
            AutomationProperties.SetName(year,"年份");
            Action update=delegate {
                int y;
                if(int.TryParse(year.Text,out y) && y>=1 && y<=9999 && y!=month.Year) {
                    month=new DateTime(y,month.Month,1);Draw();
                } else year.Text=month.Year.ToString("0000");
            };
            year.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;update();}};
            year.LostKeyboardFocus+=delegate {if(year.IsLoaded && panel.IsVisible)update();};
            mid.Children.Add(year);mid.Children.Add(Ui.Label(" 年  "));
            var months=new ComboBox {Width=78,Padding=new Thickness(4,2,4,2)};
            for(int i=1;i<=12;i++)months.Items.Add(i+" 月");
            months.SelectedIndex=month.Month-1;
            AutomationProperties.SetName(months,"月份");
            months.SelectionChanged+=delegate {
                if(months.SelectedIndex>=0){month=new DateTime(month.Year,months.SelectedIndex+1,1);Draw();}
            };
            mid.Children.Add(months);
            }
            header.Children.Add(mid);panel.Children.Add(header);
            var days=new UniformGrid {Columns=7};
            foreach(char c in "一二三四五六日")
                days.Children.Add(new TextBlock {Text=c.ToString(),Foreground=Ui.Muted,FontSize=12,HorizontalAlignment=HorizontalAlignment.Center,Height=22});
            int first=((int)month.DayOfWeek+6)%7;
            for(int i=0;i<first;i++)days.Children.Add(new Border());
            for(int n=1;n<=DateTime.DaysInMonth(month.Year,month.Month);n++) {
                var d=month.AddDays(n-1);
                bool selected=selectedDate==d,weekend=d.DayOfWeek==DayOfWeek.Saturday || d.DayOfWeek==DayOfWeek.Sunday;
                var label=Holiday(d);
                string term=SolarTerm(d);
                var b=Control("",()=>Select(d),"day-"+Revisit.Day(d));
                b.Height=compact?34:39;b.Margin=compact?new Thickness(1,0,1,0):new Thickness(1);b.Padding=new Thickness(0);
                b.IsEnabled=Allowed(d);
                b.Opacity=b.IsEnabled?1:.48;
                b.Background=selected?Ui.Green:d==today?Ui.Tint:Brushes.Transparent;
                var col=new StackPanel();
                col.Children.Add(new TextBlock {Text=n.ToString(),HorizontalAlignment=HorizontalAlignment.Center,FontSize=14,
                    Foreground=selected?Brushes.White:weekend?Ui.Accent:Ui.Ink,FontWeight=d==today?FontWeights.Bold:FontWeights.Normal});
                if(compact || label!="")col.Children.Add(new TextBlock {Text=label==""?" ":label,HorizontalAlignment=HorizontalAlignment.Center,FontSize=11,Foreground=selected?Brushes.White:Ui.Accent});
                if(compact && !selected)Ui.Polish(b,10);
                b.Content=col;
                string detail=Revisit.Day(d)+" "+label+(term!="" && term!=label?" · "+term:"");
                AutomationProperties.SetName(b,detail);b.ToolTip=detail;
                days.Children.Add(b);
            }
            // Equal widths, distinct header height.
            var weekdays=new UniformGrid {Columns=7};
            for(int i=0;i<7;i++) {var item=days.Children[0];days.Children.RemoveAt(0);weekdays.Children.Add(item);}
            panel.Children.Add(weekdays);panel.Children.Add(days);
            if(!showLetterDates)return;
            var shortcuts=sideDates??new UniformGrid {Columns=3,Margin=new Thickness(0,6,0,0)};
            shortcuts.Children.Clear();
            Shortcut(shortcuts,"100 天后",today.AddDays(100));Shortcut(shortcuts,"半年后",today.AddMonths(6));
            Shortcut(shortcuts,"一年后",today.AddYears(1));Shortcut(shortcuts,"三年后",today.AddYears(3));
            Shortcut(shortcuts,"下个元旦",new DateTime(today.Year+1,1,1));
            var spring=NextSpring(today);if(spring.HasValue)Shortcut(shortcuts,"下个春节",spring.Value);
            if(sideDates!=null)return;
            panel.Children.Add(new Border{Height=1,Background=Ui.Line,Margin=new Thickness(0,6,0,0)});
            panel.Children.Add(shortcuts);
        }
    }
 }
}
