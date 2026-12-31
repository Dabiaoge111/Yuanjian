using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Input;

namespace Yuanjian {
    // In-window overlay keeps the calendar inside the protected HWND.
    internal sealed class DateStrip : StackPanel {
        UIElement inputRoot;
        readonly IClock clock;
        readonly bool letter;
        readonly Func<DateTime?,bool> commit;
        readonly WrapPanel row=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Center};
        readonly ScrollViewer calendar=new ScrollViewer {MaxHeight=255,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalAlignment=HorizontalAlignment.Center};
        public DateTime? Value {get;private set;}
        public Button HeadingDate {get;private set;}
        public Button LetterDate {get;private set;}
        public bool Editing {get;private set;}
        public bool CalendarVisible {get{return calendar.Visibility==Visibility.Visible;}}
        Grid floating;
        public void FloatCalendar(Action resized) {
            Children.Remove(calendar);
            double width=letter?420:316;
            var layer=new Canvas {Width=width,Height=0,HorizontalAlignment=HorizontalAlignment.Center};
            row.MinHeight=42;
            floating=new Grid {Width=width,Visibility=Visibility.Collapsed};
            floating.Children.Add(new Border {Background=Ui.Paper,CornerRadius=new CornerRadius(16),
                IsHitTestVisible=false,
                Effect=new System.Windows.Media.Effects.DropShadowEffect {
                    Color=Color.FromRgb(40,45,76),Opacity=.14,BlurRadius=22,ShadowDepth=4,Direction=270 }});
            floating.Children.Add(new Border {Background=Ui.Paper,CornerRadius=new CornerRadius(16),
                Padding=new Thickness(16),Child=calendar});
            Canvas.SetBottom(floating,8);layer.Children.Add(floating);Children.Insert(0,layer);
            Panel.SetZIndex(this,12);
            calendar.IsVisibleChanged+=delegate {resized();};
        }
        public void Limit(double height) {
            calendar.MaxHeight=Math.Max(55,Math.Min(395,height));
            if(floating!=null) {
                double width=(letter?420:316)+(height<270?14:0);
                floating.Width=((Canvas)floating.Parent).Width=width;
            }
        }
        public DateStrip(IClock time,bool send,DateTime? value,Func<DateTime?,bool> save) {
            clock=time;letter=send;Value=value;commit=save;
            calendar.Background=row.Background=Brushes.Transparent;
            Children.Add(calendar);Children.Add(row);
            Loaded+=delegate {if(Editing)WatchOutside();};
            Unloaded+=delegate {StopWatching();};
            AutomationProperties.SetAutomationId(this,"dateStrip");
            Close();
        }
        void WatchOutside() {
            StopWatching();
            UIElement root=this;
            for(var p=VisualTreeHelper.GetParent(this);p!=null;p=VisualTreeHelper.GetParent(p))
                if(p is UIElement)root=(UIElement)p;
            inputRoot=root;
            root.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler(Outside),true);
            var shell=root as Window;
            if(shell!=null)shell.Deactivated+=LeaveWindow;
        }
        void StopWatching() {
            if(inputRoot==null)return;
            inputRoot.RemoveHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler(Outside));
            var shell=inputRoot as Window;
            if(shell!=null)shell.Deactivated-=LeaveWindow;
            inputRoot=null;
        }
        void LeaveWindow(object sender,EventArgs e) {Close();}
        static bool Inside(Visual part,Visual source) {
            return part!=null && (part==source || part.IsAncestorOf(source));
        }
        void Outside(object sender,MouseButtonEventArgs e) {
            // The strip spans the whole sheet. Only the visible controls count as inside.
            var source=e.OriginalSource as Visual ?? e.Source as Visual;
            if(source==null || Inside(floating,source) || Inside(calendar,source) || Inside(row,source) || Inside(LetterDate,source) || Inside(HeadingDate,source))return;
            Close(); // Leave the click available to the editor or toolbar.
        }
        Button Choice(string label,string id,Action action,bool selected=false) {
            var b=Ui.Button(label,action);
            b.Style=Ui.Style("GhostButton");
            b.Margin=new Thickness(2,3,2,3);b.Padding=new Thickness(6,6,6,6);b.FontSize=13;
            b.VerticalAlignment=VerticalAlignment.Center;
            Ui.Polish(b,12);
            if(selected){b.Foreground=Ui.Green;b.Background=Ui.Tint;}
            AutomationProperties.SetName(b,label);AutomationProperties.SetAutomationId(b,id);
            row.Children.Add(b);return b;
        }
        string Label(DateTime day) {return day.ToString(day.Year==clock.Now.Year?"M 月 d 日":"yyyy 年 M 月 d 日");}
        void Toggle() {if(Editing)Close();else Open();}
        public void Close() {
            StopWatching();
            Editing=false;
            calendar.Content=null;calendar.Visibility=Visibility.Collapsed;
            if(floating!=null)floating.Visibility=Visibility.Collapsed;
            row.Children.Clear();
            Visibility=!letter && Value.HasValue?Visibility.Visible:Visibility.Collapsed;
            string label=Value.HasValue
                ? (letter?Value.Value.ToString("yyyy 年 M 月 d 日 开启",System.Globalization.CultureInfo.InvariantCulture):Label(Value.Value)+" 重读")
                : "选择开启日期";
            var button=LetterDate;
            if(button==null){
                button=Choice(label,"dateSummary",Toggle,true);
                if(letter) {
                    row.Children.Remove(button);
                    LetterDate=button;
                    HeadingDate=Ui.Button(label,Toggle);
                    HeadingDate.Style=Ui.Style("LinkButton");
                    HeadingDate.FontSize=13;
                    HeadingDate.FontWeight=FontWeights.Normal;
                    HeadingDate.Foreground=Ui.Muted;
                    HeadingDate.VerticalAlignment=VerticalAlignment.Center;
                    HeadingDate.Margin=new Thickness(8,0,0,0);
                    HeadingDate.Padding=new Thickness(4,6,4,6);
                    HeadingDate.ToolTip="选择开启日期";
                    AutomationProperties.SetAutomationId(HeadingDate,"letterOpeningDate");
                    button.Background=Brushes.Transparent;
                    button.Margin=new Thickness(0);
                    button.Padding=new Thickness(5,3,5,3);
                    button.Width=button.Height=42;
                    Ui.Polish(HeadingDate);
                }
            }
            AutomationProperties.SetName(button,label);
            button.ToolTip=label;
            if(letter) {
                HeadingDate.Content=label;
                AutomationProperties.SetName(HeadingDate,label);
                button.Content=Ui.Icon("calendar",20,Ui.Muted);
                return;
            }
            button.Content=Ui.Row(Ui.Icon("calendar",15,Ui.Green),new TextBlock{Text=label,Margin=new Thickness(7,0,0,0)});
            Choice("×","clearSchedule",()=>Apply(null)).ToolTip="取消预约";
        }
        void Apply(DateTime? day) {
            if(letter && (!day.HasValue || day.Value<=clock.Now.Date))return;
            if(day.HasValue && day.Value<clock.Now.Date)return;
            if(!commit(day))return;
            Value=day;Close();
        }
        public void Open() {
            Visibility=Visibility.Visible;Editing=true;WatchOutside();
            if(letter)LetterDate.Content=Ui.Icon("calendar",20,Ui.Green);
            calendar.Content=null;calendar.Visibility=Visibility.Collapsed;
            if(floating!=null)floating.Visibility=Visibility.Collapsed;
            row.Children.Clear();
            var today=clock.Now.Date;
            if(!letter)Choice("不预约","planNone",()=>Apply(null),!Value.HasValue);
            else Choice("明天","planTomorrow",()=>Apply(today.AddDays(1)),Value==today.AddDays(1));
            Choice("7 天后","plan7",()=>Apply(today.AddDays(7)),Value==today.AddDays(7));
            Choice("30 天后","plan30",()=>Apply(today.AddDays(30)),Value==today.AddDays(30));
            var custom=Choice("自选日期","planCustom",Custom);
            if(IsLoaded){custom.Focus();Ui.Reveal(row,150);}
        }
        void Custom() {
            if(calendar.Visibility==Visibility.Visible){Open();return;}
            foreach(Button b in row.Children){b.Background=Brushes.Transparent;b.Foreground=Ui.Muted;}
            var last=(Button)row.Children[row.Children.Count-1];
            last.Content=Ui.Row(Ui.Icon("calendar",15,Ui.Green),new TextBlock{
                Text=Label(Value??clock.Now.Date.AddDays(letter?1:0)),Margin=new Thickness(6,0,0,0)});
            last.Background=Ui.Tint;last.Foreground=Ui.Green;
            calendar.Content=new CalendarKit.InlineMonth(Value,clock,letter,d=>Apply(d),floating!=null).Panel;
            if(floating!=null){floating.Visibility=Visibility.Visible;Ui.Reveal(floating,150);}
            calendar.Visibility=Visibility.Visible;calendar.ScrollToHome();if(floating==null)Ui.Reveal(calendar,150);
        }
    }
}
