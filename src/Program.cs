using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
[assembly:AssemblyTitle("原笺")]
[assembly:AssemblyProduct("原笺 · Windows 个人试用版")]
[assembly:AssemblyVersion("0.4.8.0")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace Yuanjian {
 internal static class Program {
    [STAThread] public static int Main(string[] args) {
        var app = new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        Host host=null;
        bool silent=args.Length==1 && args[0]=="--silent";
        Window welcome=null;
        try {
            if(!Desktop.FirstInstance(delegate { if(host!=null)host.Capture();else if(welcome!=null)welcome.Activate(); },silent))return 0;
            Ui.StyleApp(app);
            var choice=Spaces.Selected;
            if(choice==null || (choice==Spaces.Demo && Spaces.LegacyOpen())) {
                if(silent)return 0;
                app.Activated+=delegate {if(host==null)welcome=app.MainWindow;};
                choice=Spaces.Choose(Spaces.LegacyOpen());
                if(choice==null)return 0;
                welcome=null;
            }
            host=new Host(choice);
            app.MainWindow=host.Shell;
            if(Spaces.Selected!=choice)Spaces.Remember(choice);
            app.DispatcherUnhandledException+=(s,e)=>{
                e.Handled=true;
                host.Notice("操作未完成，请检查本机存储并重试。");
                Diagnostics.Record(e.Exception);
            };
            app.SessionEnding+=(s,e)=>{ if(!host.Flush()) e.Cancel=true; };
            if(!silent)host.Capture();
            return app.Run();
        } catch(Exception ex) {
            Diagnostics.Record(ex);
            if(!silent)MessageBox.Show("原笺无法启动。请检查本机数据目录权限和 Windows 运行环境。未自动重置资料。","原笺");
            return 1;
        } finally { if(host!=null)host.Dispose(); }
    }
 }
 internal static class Diagnostics {
    public static string TestId {
        get {
            Guid id;
            string value=Environment.GetEnvironmentVariable("YUANJIAN_TEST_ID");
            if(value==null)return null;
            if(!Guid.TryParseExact(value,"N",out id))throw new InvalidOperationException("Invalid test identifier");
            return id.ToString("N");
        }
    }
    public static string Folder {
        get { return Spaces.PathFor(Spaces.Selected); }
    }
    static int sequence;
    static readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
    static StreamWriter trace;
    public static void Trace(string code) {
        if(TestId==null)return;
        try {
            if(trace==null)trace=new StreamWriter(Path.Combine(Spaces.Root,"events.tsv"),true){AutoFlush=true};
            trace.WriteLine("{0}\t{1}\t{2}",++sequence,elapsed.ElapsedMilliseconds,code);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    public static void Record(Exception ex,string phase="operation") {
        if(TestId==null)return;
        try { File.AppendAllText(Path.Combine(Spaces.Root,"fault.log"),phase+"."+ex.GetType().Name+Environment.NewLine); } catch {}
    }
 }
 internal sealed partial class Host : IHost, ILetterHost, IDisposable {
    public IJournal Store { get; private set; }
    public IClock Clock { get; private set; }
    public Window Shell { get; private set; }
    readonly Desktop desktop;
    readonly ContentControl surface=new ContentControl { HorizontalContentAlignment=HorizontalAlignment.Stretch, VerticalContentAlignment=VerticalAlignment.Stretch };
    readonly TextBlock status=Ui.Label("");
    readonly ContentControl statusGlyph=new ContentControl { VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,7,0) };
    readonly Button stay=new Button { Content="取消离开", Visibility=Visibility.Collapsed };
    LibraryState libraryState;
    readonly List<Border> indicators=new List<Border>();
    readonly List<Button> tabs=new List<Button>();
    readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromMinutes(1) };
    bool locked, quitting, busy, hidden, hotkeyOK, mini, fullKeyOK, retained;
    DockPanel layout,footer;
    Border header;
    Button compact;
    FrameworkElement miniBar;
    TextBlock miniClock;
    Action clearSecrets;
    string page="", hotkey, fullShortcut;
    DateTimeOffset? lastSave;
    string folder;
    readonly HashSet<string> balloons=new HashSet<string>();
    public Host(string choice=null) {
        folder=Spaces.PathFor(choice??Spaces.Selected);
        Clock=new LocalClock();
        Store=new JournalStore(folder,Clock);
        feedback=ReadSetting("receipt","on")!="off";
        Shell=new Window { Title="原笺", Width=876, Height=612, MinWidth=624, MinHeight=440,
            Background=Ui.Paper, Foreground=Ui.Ink, FontFamily=Ui.BodyFace, FontSize=Ui.ToolSize,
            WindowStartupLocation=WindowStartupLocation.CenterScreen, UseLayoutRounding=true };
        Shell.Language=System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
        TextOptions.SetTextFormattingMode(Shell, TextFormattingMode.Ideal);
        AutomationProperties.SetAutomationId(Shell,"yuanjian");
        Shell.Content=BuildFrame();
        InstallCaption();
        Shell.Closing+=(s,e)=>{ if(!quitting){ e.Cancel=true; HideToTray(); } };
        Shell.KeyDown+=(s,e)=>{ if(e.Key==Key.Escape && !e.Handled) { e.Handled=true; HideToTray(); } };
        Shell.Activated+=delegate { Diagnostics.Trace("active"); };
        Shell.GotKeyboardFocus+=(s,e)=>{ if(e.NewFocus is JournalBox) Diagnostics.Trace("editor.focus"); };
        fadeDraft.Tick+=FadeDraft;
        desktop=new Desktop(Shell,Hotkey,Library,Quit,SessionLock,folder,Capture);
        BindShortcuts();
        timer.Tick+=(s,e)=>Poll();
        timer.Start();
        Shell.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(Poll));
    }
    UIElement BuildFrame() {
        layout=new DockPanel();
        var bar=new Grid();
        var logo=Ui.Brand();
        logo.LayoutTransform=new ScaleTransform(26d/22,26d/22);
        var identity=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        identity.Children.Add(logo);
        identity.Children.Add(new TextBlock{Text="原笺",FontSize=17,FontWeight=FontWeights.Medium,
            Margin=new Thickness(9,0,0,0),VerticalAlignment=VerticalAlignment.Center});
        var home=new Button {Content=identity,Style=Ui.Style("GhostButton"),Foreground=Ui.Ink,
            ToolTip="返回随手记",HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,
            Height=40,Margin=new Thickness(10,0,0,0),Padding=new Thickness(8,0,8,0)};
        AutomationProperties.SetAutomationId(home,"home");
        AutomationProperties.SetName(home,"原笺，返回随手记");
        home.Click+=delegate {Capture();};
        Ui.Polish(home);bar.Children.Add(home);
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(home,true);
        compact=ModeButton("compact","迷你","miniMode",()=>OpenCapture(true));
        compact.ToolTip="切换到迷你随手记";
        compact.Content=Ui.Icon("compact",Ui.GlyphSize);
        compact.Width=compact.Height=Ui.ActionSize;
        compact.Padding=new Thickness(0);
        Ui.Polish(compact);
        compact.Margin=new Thickness(0);
        var tools=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right };
        tools.Children.Add(compact);
        var nav=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center };
        string[] titles={"随手记","原笺簿","回看","设置"};
        string[] ids={"write","library","inbox","settings"};
        Action[] actions={Capture,Library,Inbox,Settings};
        for(int i=0;i<titles.Length;i++) {
            var b=Ui.Button(titles[i],actions[i]);
            bool settings=i==3;
            b.Style=Ui.Style("GhostButton");
            Ui.Polish(b);
            b.FontSize=Ui.NavigationSize;
            b.VerticalAlignment=VerticalAlignment.Center;
            b.Padding=new Thickness(settings?8:12,0,settings?8:12,0);
            b.Margin=new Thickness(settings?4:6,0,settings?0:6,0);
            var group=new Grid { Height=38 };
            if(settings) {
                group.Children.Add(Ui.Icon("settings",Ui.GlyphSize));
                b.ToolTip=titles[i];
            } else group.Children.Add(new TextBlock { Text=titles[i],VerticalAlignment=VerticalAlignment.Center });
            var dot=new Border { Width=5, Height=5, CornerRadius=new CornerRadius(3),
                Background=Ui.Accent, VerticalAlignment=VerticalAlignment.Bottom, Visibility=Visibility.Hidden };
            indicators.Add(dot);
            group.Children.Add(dot);
            b.Content=group;
            AutomationProperties.SetName(b,titles[i]);
            AutomationProperties.SetAutomationId(b,ids[i]);
            tabs.Add(b);
            (settings?tools:nav).Children.Add(b);
        }
        foreach(var item in new[]{nav,tools})System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(item,true);
        CaptionTools(tools);
        bar.SizeChanged+=delegate {
            bool narrow=bar.ActualWidth<714;
            for(int i=0;i<3;i++){
                tabs[i].Padding=new Thickness(narrow?7:12,0,narrow?7:12,0);
                tabs[i].Margin=new Thickness(narrow?2:6,0,narrow?2:6,0);
            }
        };
        bar.Children.Add(nav);
        bar.Children.Add(tools);
        header=new Border { Height=Ui.BarHeight, Padding=new Thickness(0),Child=bar,
            BorderThickness=new Thickness(0,0,0,1), BorderBrush=Ui.Line };
        DockPanel.SetDock(header,Dock.Top);layout.Children.Add(header);
        miniBar=MiniHeader();
        DockPanel.SetDock(miniBar,Dock.Top); layout.Children.Add(miniBar);
        footer=new DockPanel { Height=28,Margin=new Thickness(24,0,24,0) };
        var warning=spaceLabel=new TextBlock { Text=SpaceTitle,Visibility=Personal?Visibility.Collapsed:Visibility.Visible,FontSize=12,Foreground=Ui.Muted,
            VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(16,0,0,0) };
        AutomationProperties.SetAutomationId(warning,"spaceLabel");
        DockPanel.SetDock(warning,Dock.Right);footer.Children.Add(warning);
        stay.Style=Ui.Style("LinkButton"); stay.VerticalAlignment=VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(stay,"stay");
        stay.Click+=delegate { stay.Visibility=Visibility.Collapsed; Notice("已留在当前页，草稿未写入"); };
        DockPanel.SetDock(stay,Dock.Right);footer.Children.Add(stay);
        footer.Children.Add(statusGlyph);
        status.FontSize=12;status.Foreground=Ui.Muted; status.Margin=new Thickness(0);
        status.VerticalAlignment=VerticalAlignment.Center;status.TextWrapping=TextWrapping.NoWrap;status.TextTrimming=TextTrimming.CharacterEllipsis;
        AutomationProperties.SetAutomationId(status,"status"); footer.Children.Add(status);
        var body=new Grid();
        body.Children.Add(surface);
        footer.VerticalAlignment=VerticalAlignment.Bottom;
        body.Children.Add(footer);
        layout.Children.Add(body);return layout;
    }
    readonly DispatcherTimer fadeDraft=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(1600) };
    void FadeDraft(object sender,EventArgs args) {
        fadeDraft.Stop();
        foreach(UIElement el in new UIElement[]{status,statusGlyph}) {
            el.Opacity=0;
            if(Ui.Animate)el.BeginAnimation(UIElement.OpacityProperty,Ui.Transition(1,0,200));
        }
    }
    public void Notice(string text) {
        fadeDraft.Stop();
        foreach(UIElement el in new UIElement[]{status,statusGlyph}) {
            el.BeginAnimation(UIElement.OpacityProperty,null);el.Opacity=1;
        }
        bool error=text.Contains("失败") || text.Contains("未写入") || text.Contains("未保存") ||
            text.Contains("无法") || text.Contains("未完成") || text.Contains("无效") || text.Contains("被占用") || text.Contains("请补全");
        if((!hotkeyOK || !fullKeyOK) && !error) {
            error=true;
            text=(!hotkeyOK && !fullKeyOK?"两组":!hotkeyOK?"迷你":"完整")+"快捷键不可用，请在设置中更改。";
        }
        if(!error && (text=="已恢复本机草稿" || text.StartsWith("已恢复本机草稿 · ") || text=="草稿已保存到本机" || text.StartsWith("草稿已保存到本机 · ")))fadeDraft.Start();
        bool saved=text.Contains("已保存") || text.Contains("已恢复") || text.Contains("已更新");
        footer.Visibility=text.Length==0 && Personal && stay.Visibility!=Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
        statusGlyph.Visibility=text.Length==0?Visibility.Collapsed:Visibility.Visible;
        if(status.Text==text)return;
        status.Text=text;
        status.ToolTip=text;
        status.Foreground=error?Ui.Red:Ui.Muted;
        statusGlyph.Content=Ui.Icon(error?"info":saved?"check":text.Contains("唤起")?"keyboard":"lock",16,status.Foreground);
        if(!error)stay.Visibility=Visibility.Collapsed;
    }
    public bool Flush() {
        var detail=surface.Content as LibraryView;
        if(detail!=null && detail.HasEdit){Notice("正文未保存，请按 Ctrl+Enter 保存或按 Esc 取消。");return false;}
        try { var v=surface.Content as IFlush; if(v!=null)v.Flush(); return true; }
        catch(Exception ex) {
            Diagnostics.Record(ex,"flush"); Notice("草稿未写入，请重试或取消离开。");
            stay.Visibility=Visibility.Visible;
            return false;
        }
    }
    void Show(string name,int tab,Func<UIElement> build,bool small=false) {
        if(locked||quitting||busy||!Shell.IsEnabled)return;
        if(RecoverRetained())return;
        if(!Flush()) { desktop.Reveal(); return; }
        if(clearSecrets!=null){clearSecrets();clearSecrets=null;}
        stay.Visibility=Visibility.Collapsed;
        if(tab!=1)libraryState=null;
        hidden=false;
        Notice("");
        if(hotkeyOK && lastSave.HasValue && name=="write") {
            Notice("上次原文已保存  "+lastSave.Value.ToString("HH:mm")+"     ·     "+hotkey+"  全局唤起");
            lastSave=null;
        }
        var next=build();
        page=name;
        compact.Visibility=name=="write"?Visibility.Visible:Visibility.Collapsed;
        var old=indicators.FindIndex(dot=>dot.Visibility==Visibility.Visible);
        if(old>=0 && old<3 && tab<3 && old!=tab && Ui.Animate && header.IsVisible) {
            var shift=new TranslateTransform();
            var delta=indicators[old].TranslatePoint(new Point(),indicators[tab]).X;
            indicators[tab].RenderTransform=shift;
            shift.BeginAnimation(TranslateTransform.XProperty,Ui.Transition(delta,0,180));
        }
        for(int i=0;i<tabs.Count;i++) {
            indicators[i].Visibility=i==tab?Visibility.Visible:Visibility.Hidden;
            tabs[i].Foreground=i==tab?Ui.Ink:Ui.Muted;
            tabs[i].FontWeight=FontWeights.Medium;
        }
        surface.Content=next;
        if(name=="write" && !small)Ui.Reveal(surface,160);
        SetMode(small,next as CaptureView);
        desktop.Reveal();
        if(name!="write")Poll();
    }
    bool returnMini;
    int letterCaret,letterSelection;
    public void Capture() { OpenCapture(page=="letter" && returnMini); }
    static bool FocusBox(DependencyObject el) {
        if(el is JournalBox) return ((JournalBox)el).Focus();
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(el);i++)
            if(FocusBox(VisualTreeHelper.GetChild(el,i)))return true;
        return false;
    }
    LibraryView OpenLibrary(string id) {
        if(libraryState==null)libraryState=new LibraryState();
        return new LibraryView(this,id,libraryState);
    }
    public void Library() { Show("library",1,()=>OpenLibrary(null)); }
    public void Detail(string id) {
        if(locked||busy||quitting||!Shell.IsEnabled)return;
        if(LetterRules.Sealed(Store.Get(id))) { OpenLetter(id);return; }
        Show("detail",1,()=>OpenLibrary(id));
    }
    public void WriteLetter() {
        var current=surface.Content as CaptureView;
        if(current!=null && !current.IsLetter) {
            returnMini=mini;letterCaret=current.SelectionStart;letterSelection=current.SelectionLength;
        } else if(page!="letter"){returnMini=false;letterCaret=letterSelection=0;}
        Show("letter",2,()=>new CaptureView(this,true));
    }
    public void OpenLetter(string id) {
        if(locked||busy||quitting||!Shell.IsEnabled||RecoverRetained()||!Flush())return;
        var entry=Store.Get(id);
        if(entry==null || !entry.IsLetter || entry.Plan==null) {Notice("无法找到这封信。");return;}
        if(LetterRules.Sealed(entry)) {
            if(!Revisit.DueAt(entry,Clock.Now)) {
                var answer=MessageBox.Show(Shell,"这封信约定在 "+entry.Plan.Date+" 打开。\n\n提前拆开后，信件会移到已读，原定日期不再提醒。确定现在拆开吗？",
                    "提前拆信",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No);
                if(answer!=MessageBoxResult.Yes || locked || hidden || quitting)return;
            }
            try { Store.Schedule(id,entry.Plan.Date,entry.Plan.Zone,"read"); }
            catch(Exception ex) { Diagnostics.Record(ex,"openLetter");Notice("拆信失败，信件仍封存，请重试。");return; }
        }
        Show("detail",1,()=>OpenLibrary(id));
    }
    public void Inbox() { Show("inbox",2,()=>new InboxView(this)); }
    public void Settings() { Show("settings",3,BuildSettings); }
    public void HideToTray() {
        if(busy || hidden || locked || !Flush())return;
        if(clearSecrets!=null){clearSecrets();clearSecrets=null;}
        hidden=true;
        desktop.Hide(); surface.Content=null;libraryState=null;page="";Notice("");
    }
    public void Saved(string id) {
        Diagnostics.Trace("commit");
        lastSave=null;
        if(page=="letter") {
            Inbox();
            Notice("信已寄出  ·  到期后可在时光信箱拆开");
            return;
        } else if(mini) {
            hidden=true;
            desktop.Hide();surface.Content=null;page="";
        } else {
            // A new editor owns a new request id and no attachment, date or tag state.
            surface.Content=NewCapture();
            Notice("");
        }
        if(feedback && !locked) {
            try { desktop.ShowSaved(); } catch(Exception ex) { Diagnostics.Record(ex,"receipt"); }
        }
    }
    void SessionLock(bool value) {
        locked=value;
        if(value) {
            Diagnostics.Trace("lock");
            desktop.ClearSaved();
            if(clearSecrets!=null){clearSecrets();clearSecrets=null;}
            desktop.ClearNotification();balloons.Clear();
            lastSave=null;
            surface.Visibility=Visibility.Hidden; status.Visibility=Visibility.Hidden;
            retained=!Flush();
            if(!retained){ surface.Content=null;libraryState=null;page=""; }
            hidden=true;
        } else {
            Diagnostics.Trace("unlock.hidden");
            surface.Visibility=Visibility.Visible; status.Visibility=Visibility.Visible;
            if(!retained)Poll();
        }
    }
    void Quit() {
        if(busy||locked)return;
        if(!Flush()){ desktop.Reveal();return; }
        quitting=true;
        Application.Current.Shutdown();
    }
    void Poll() {
        if(miniClock!=null && miniClock.IsVisible)UpdateMiniDate();
        if(locked||busy||quitting)return;
        try {
            if(ReadSetting("notify","off")!="on") {
                if(balloons.Count!=0)desktop.ClearNotification();
                balloons.Clear();
                return;
            }
            var due=Revisit.Due(Store,Clock);
            var current=new HashSet<string>(due.Select(e=>e.Plan.Id));
            if(!balloons.IsSubsetOf(current)) {
                if(balloons.Count!=0) desktop.ClearNotification();
                balloons.Clear();
            }
            if(current.Count==0)return;
            string today=Clock.Now.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
            if(String.CompareOrdinal(ReadSetting("sent",""),today)>=0)return;
            // Persist throttle before requesting the optional neutral balloon.
            WriteSetting("sent",today);
            desktop.Notify("有一封给自己的信");
            balloons.UnionWith(current);
        } catch(Exception ex) { Diagnostics.Record(ex); }
    }
    public void Dispose() { timer.Stop();desktop.Dispose();Store.Dispose(); }
 }
}
