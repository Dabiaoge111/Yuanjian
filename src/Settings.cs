using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Linq;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace Yuanjian {
 internal sealed partial class Host {
    string ReadSetting(string key,string fallback) {
        return ReadSettingAt(folder,key,fallback);
    }
    static string ReadSettingAt(string directory,string key,string fallback) {
        var path=Path.Combine(directory,key+".txt");
        return File.Exists(path)?File.ReadAllText(path):fallback;
    }
    void WriteSetting(string key,string value) { File.WriteAllText(Path.Combine(folder,key+".txt"),value); }
    void BindShortcuts() {
        hotkey="Ctrl+Alt+J";
        fullShortcut="Ctrl+Alt+K";
        try {
            hotkey=ReadSetting("hotkey",hotkey);
            fullShortcut=ReadSetting("full-hotkey",fullShortcut);
        } catch(IOException ex) { Diagnostics.Record(ex,"shortcut"); }
          catch(UnauthorizedAccessException ex) { Diagnostics.Record(ex,"shortcut"); }
        hotkeyOK=!String.IsNullOrWhiteSpace(hotkey) && desktop.Register(hotkey);
        fullKeyOK=!String.IsNullOrWhiteSpace(fullShortcut) && desktop.RegisterFull(fullShortcut);
    }
    FrameworkElement ShortcutRow(bool full,Panel body) {
        string title=full?"完整随手记":"迷你随手记";
        string id=full?"fullHotkey":"hotkey";
        var caps=new Button();
        caps.Style=Ui.Style("GhostButton");caps.Margin=new Thickness(0);caps.Padding=new Thickness(4);
        caps.ToolTip="修改快捷键";Ui.Polish(caps);
        AutomationProperties.SetAutomationId(caps,id+"Caps");
        var tools=new Grid();
        var edit=new StackPanel {Orientation=Orientation.Horizontal,Visibility=Visibility.Collapsed};
        tools.Children.Add(caps);tools.Children.Add(edit);
        Action reset=delegate {
            string current=full?fullShortcut:hotkey;
            var parts=new WrapPanel {MaxWidth=325,Orientation=Orientation.Horizontal};
            foreach(var part in current.Split('+')) {
                if(parts.Children.Count!=0)parts.Children.Add(new TextBlock {Text="+",Margin=new Thickness(6,0,6,0),
                    Foreground=Ui.Muted,FontSize=12,VerticalAlignment=VerticalAlignment.Center});
                parts.Children.Add(new Border {Background=Ui.Disabled,CornerRadius=new CornerRadius(6),
                    BorderBrush=Ui.Line,BorderThickness=new Thickness(1),MinWidth=29,Height=28,Padding=new Thickness(7,0,7,0),
                    Child=new TextBlock{Text=part.Trim(),FontSize=13,Foreground=Ui.Ink,
                        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}});
            }
            caps.Content=parts;
            AutomationProperties.SetName(caps,"修改"+title+"快捷键 "+current);
            edit.Visibility=Visibility.Collapsed;caps.Visibility=Visibility.Visible;
        };
        reset();
        var keys=new TextBox { Text=full?fullShortcut:hotkey,Width=155,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,10,0) };
        AutomationProperties.SetName(keys,title+"全局快捷键");
        AutomationProperties.SetAutomationId(keys,full?"fullHotkey":"hotkey");
        Func<string,bool> bind=full?(Func<string,bool>)desktop.RegisterFull:desktop.Register;
        Action commit=delegate {
            string next=keys.Text.Trim();
            if(next.Length==0 || !bind(next)) { Notice("快捷键被占用或格式有误，请换一个组合。");return; }
            try {
                WriteSetting(full?"full-hotkey":"hotkey",next);
            } catch(Exception ex) {
                Diagnostics.Record(ex,"shortcut");
                bool active=full?fullKeyOK:hotkeyOK;
                if(!active)bind(null);
                else if(full)fullKeyOK=bind(fullShortcut);
                else hotkeyOK=bind(hotkey);
                Notice("快捷键未保存，请检查本机存储。");
                return;
            }
            if(full){fullKeyOK=true;fullShortcut=next;}
            else {hotkeyOK=true;hotkey=next;}
            Notice("已更新"+title+"快捷键。");
            reset();caps.Focus();
        };
        var save=Ui.Button("应用",commit);
        SettingAction(save);save.Background=Ui.Tint;
        AutomationProperties.SetAutomationId(save,full?"applyFullHotkey":"applyHotkey");
        AutomationProperties.SetName(save,"应用"+title+"快捷键");
        Action cancel=delegate {reset();caps.Focus();};
        var dismiss=Ui.Button("取消",cancel);
        SettingAction(dismiss);dismiss.Foreground=Ui.Muted;dismiss.Margin=new Thickness(5,0,0,0);
        edit.Children.Add(keys);edit.Children.Add(save);edit.Children.Add(dismiss);
        caps.Click+=delegate {
            keys.Text=full?fullShortcut:hotkey;
            caps.Visibility=Visibility.Collapsed;edit.Visibility=Visibility.Visible;
            keys.Focus();keys.SelectAll();
        };
        edit.PreviewKeyDown+=(o,e)=>{
            if(e.Key==Key.Escape){e.Handled=true;cancel();}
            else if(e.Key==Key.Enter && keys.IsKeyboardFocused){e.Handled=true;commit();}
        };
        body.PreviewMouseDown+=delegate {if(edit.IsVisible && !edit.IsMouseOver)reset();};
        edit.IsKeyboardFocusWithinChanged+=delegate {
            if(!edit.IsKeyboardFocusWithin && edit.IsVisible)reset();
        };
        return SettingRow(title+"快捷键",tools);
    }
    string Stamp() { return Clock.Now.ToString("yyyy-MM-dd HH:mm"); }
    static void SettingAction(Button action) {
        action.Style=Ui.Style("LinkButton");action.Margin=new Thickness(0);
        action.Padding=new Thickness(12,6,12,6);action.FontSize=14;
        action.VerticalAlignment=VerticalAlignment.Center;Ui.Polish(action,8);
    }
    static TextBlock HelpText(string text) {
        var hint=Ui.Label(text);hint.FontSize=13;hint.LineHeight=21;
        hint.Margin=new Thickness(0,3,0,5);return hint;
    }
    static TextBlock SettingsTitle(string title) {
        return new TextBlock {Text=title,FontSize=17,FontWeight=FontWeights.Medium,Foreground=Ui.Ink,
            Margin=new Thickness(0,23,0,6)};
    }
    static Border Rule(UIElement child) {
        return new Border {BorderThickness=new Thickness(0,0,0,1),BorderBrush=Ui.Line,Child=child};
    }
    static DockPanel SettingLine(string title,FrameworkElement control) {
        var row=new DockPanel{MinHeight=51};
        control.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(control,Dock.Right);row.Children.Add(control);
        row.Children.Add(new TextBlock {Text=title,Foreground=Ui.Ink,FontSize=15,TextWrapping=TextWrapping.Wrap,
            FontWeight=FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,6,8,6)});
        return row;
    }
    static FrameworkElement SettingRow(string title,FrameworkElement control) {
        return Rule(SettingLine(title,control));
    }
    static StackPanel Field(string name,Control input) {
        var panel=new StackPanel();
        var label=Ui.Label(name);label.FontSize=13;panel.Children.Add(label);
        panel.Children.Add(input);return panel;
    }
    static FrameworkElement SettingsSection(string id,string title,TextBlock detail,StackPanel content,Action close=null) {
        var group=new StackPanel();
        var end=new StackPanel{Orientation=Orientation.Horizontal};
        detail.FontSize=13;detail.Margin=new Thickness(0,0,12,0);detail.VerticalAlignment=VerticalAlignment.Center;
        end.Children.Add(detail);
        var arrow=Ui.Icon("arrow",16,Ui.Muted);arrow.RenderTransformOrigin=new Point(.5,.5);
        var rotate=new System.Windows.Media.RotateTransform();arrow.RenderTransform=rotate;
        end.Children.Add(arrow);
        var button=new Button();
        button.Style=Ui.Style("GhostButton");button.Margin=new Thickness(0);button.Padding=new Thickness(0);
        button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        button.Content=SettingLine(title,end);Ui.Polish(button);
        AutomationProperties.SetAutomationId(button,id);AutomationProperties.SetName(button,title);
        AutomationProperties.SetItemStatus(button,"已收起");
        content.Visibility=Visibility.Collapsed;content.Margin=new Thickness(0,0,0,16);
        button.Click+=delegate {
            bool open=content.Visibility!=Visibility.Visible;
            content.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            AutomationProperties.SetItemStatus(button,open?"已展开":"已收起");
            rotate.Angle=open?90:0;
            if(!open){if(close!=null)close();return;}
            Ui.Reveal(content,150);
            group.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(delegate {
                if(group.IsVisible && content.IsVisible)group.BringIntoView();
            }));
        };
        group.Children.Add(button);group.Children.Add(content);
        return Rule(group);
    }
    UIElement BuildSettings() {
        var body=new StackPanel { MaxWidth=720,Margin=new Thickness(8,14,8,22) };
        var count=Ui.Label("");AutomationProperties.SetAutomationId(count,"spaceCount");
        Action<int> setCount=n=>count.Text=n+" 条记录";
        var heading=new DockPanel();
        var quit=Ui.Button("退出原笺",Quit);
        SettingAction(quit);quit.Foreground=Ui.Muted;quit.Padding=new Thickness(8,6,4,6);
        AutomationProperties.SetAutomationId(quit,"quit");
        DockPanel.SetDock(quit,Dock.Right);heading.Children.Add(quit);
        heading.Children.Add(new TextBlock {Text="设置",FontSize=22,FontWeight=FontWeights.SemiBold,
            Foreground=Ui.Ink,VerticalAlignment=VerticalAlignment.Center});
        body.Children.Add(heading);
        body.Children.Add(SettingsTitle("通用"));
        body.Children.Add(ShortcutRow(false,body));body.Children.Add(ShortcutRow(true,body));
        bool startEnabled=false;
        bool test=Diagnostics.TestId!=null;
        try {startEnabled=LoginStart.Enabled(Spaces.Root,Executable,test);}catch(Exception ex){Diagnostics.Record(ex,"login");}
        bool migrated=false;
        try {migrated=!startEnabled && LoginStart.Configured(Spaces.Root,test);} catch(Exception ex){Diagnostics.Record(ex,"login");}
        if(migrated)body.Children.Add(HelpText("自启动仍指向其他位置。开启下方开关可改用当前程序。"));
        var login=Option("loginStart","登录 Windows 后自动启动",startEnabled,on=>{
            LoginStart.Set(Spaces.Root,Executable,test,on);
            Notice(on?"已开启，登录后在托盘静默运行":"已关闭登录自启动");
        });
        login.ToolTip="仅对当前 Windows 用户生效。移动免安装程序后，请重新开启。";
        body.Children.Add(SettingRow("登录 Windows 后自动启动",login));
        body.Children.Add(SettingRow("保存后显示「已记下」",Option("receipt","保存后显示已记下",feedback,on=>{
            WriteSetting("receipt",on?"on":"off");feedback=on;if(!on)desktop.ClearSaved();
            Notice("已更新保存提示");
        })));
        var notify=Option("notifications","到期提醒",ReadSetting("notify","off")=="on",on=>{
            WriteSetting("notify",on?"on":"off");Poll();
        });
        notify.ToolTip="每天最多一次，仅显示「有一封给自己的信」。关闭后仍可在「回看」读信。";
        body.Children.Add(SettingRow("到期提醒",notify));
        body.Children.Add(SettingsTitle("数据与隐私"));
        var local=new StackPanel();local.Children.Add(SpaceCard(setCount));
        var protection=HelpText("任务栏和窗口切换预览可显示笔记内容。锁屏后需主动唤起。");
        AutomationProperties.SetAutomationId(protection,"previewStatus");local.Children.Add(protection);
        body.Children.Add(SettingsSection("storageSection","本地存储",count,local));
        var info=new StackPanel();
        string version="原笺 P0.4.8 · Indigo   "+typeof(Host).Assembly.GetName().Version;
        var copy=Ui.Button("复制诊断信息",delegate {
            try {
                Clipboard.SetText(version+Environment.NewLine+Executable);
                Notice("已复制版本和程序路径");
            } catch(System.Runtime.InteropServices.ExternalException) { Notice("剪贴板忙，请稍后重试"); }
        });
        SettingAction(copy);copy.HorizontalAlignment=HorizontalAlignment.Left;
        AutomationProperties.SetAutomationId(copy,"copyDiagnostics");
        var build=HelpText(version);AutomationProperties.SetAutomationId(build,"appVersion");info.Children.Add(build);
        var path=HelpText(Diagnostics.TestId==null?Executable:@"隔离测试程序  /  Yuanjian.exe");AutomationProperties.SetAutomationId(path,"appPath");info.Children.Add(path);
        info.Children.Add(copy);
        info.Children.Add(HelpText("切换应用时保留窗口。Esc 收起留稿，Ctrl + Enter 保存。关闭窗口会收起到托盘，点击托盘图标打开完整版。"));
        var backup=new StackPanel();

        backup.Children.Add(HelpText("仅备份当前空间，含原文、图片、标签、草稿、修订、回信、预约和收藏。口令遗失无法找回。"));
        backup.Children.Add(HelpText("兼容 P0.2 至 P0.4 备份。新版备份请用 P0.4.8 恢复。跨设备与其他 Windows 用户恢复尚未验证。"));
        var history=HelpText("");
        Action refresh=delegate { history.Text="最近备份  "+ReadSetting("backup","暂无")+"      最近验证  "+ReadSetting("verify","暂无"); };
        refresh(); backup.Children.Add(history);
        refresh+=delegate {setCount(Store.Find("","").Count);};
        var pass=new PasswordBox { Width=218,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0),MaxLength=256 };
        var confirm=new PasswordBox { Width=218,VerticalAlignment=VerticalAlignment.Center,MaxLength=256 };
        clearSecrets=delegate { pass.Clear();confirm.Clear(); };
        AutomationProperties.SetName(pass,"备份口令");AutomationProperties.SetName(confirm,"再次输入口令");
        backup.Children.Add(Ui.Row(Field("独立口令",pass),Field("再次输入口令（仅新建时）",confirm)));
        backup.Children.Add(HelpText("至少 12 个字符。验证或恢复只填第一个框。恢复仅限空库，先预览再确认。"));
        var make=Ui.Button("新建加密备份",delegate {
            if(pass.Password.Length<12 || string.IsNullOrWhiteSpace(pass.Password) || pass.Password!=confirm.Password) { Notice("请两次输入相同口令，至少 12 个字符。"); return; }
            var dialog=new SaveFileDialog { Filter="原笺备份|*.yjb",FileName="Yuanjian-"+Clock.Now.ToString("yyyyMMdd-HHmmss")+".yjb",AddExtension=true,OverwritePrompt=false };
            if(dialog.ShowDialog(Shell)!=true || locked)return;
            if(File.Exists(dialog.FileName)){ Notice("不会覆盖已有文件，请选择新文件名。");return; }
            string password=pass.Password,file=dialog.FileName;
            pass.Clear();confirm.Clear();
            Transfer(delegate { Store.Backup(file,password); WriteSetting("backup",Stamp()); return "备份已写入，请妥善保留口令。"; },refresh);
        },true);
        var verify=Ui.Button("验证备份",()=>Inspect(pass,confirm,false,refresh));
        var restore=Ui.Button("恢复到空库",()=>Inspect(pass,confirm,true,refresh));
        backup.Children.Add(Ui.Row(make,verify,restore));
        AutomationProperties.SetAutomationId(make,"makeBackup");AutomationProperties.SetAutomationId(verify,"verifyBackup");
        AutomationProperties.SetAutomationId(restore,"restoreBackup");AutomationProperties.SetAutomationId(pass,"backupSecret");
        var backupSection=SettingsSection("backupSection","加密备份与恢复",Ui.Label(""),backup,clearSecrets);
        body.Children.Add(backupSection);
        var export=new StackPanel();

        export.Children.Add(HelpText("导出明文 Markdown、JSON、标签及原图，图片可能含位置等元数据。仅限当前空间，留空导出全部，含未拆信和旧版受限记录，不含草稿。"));
        var filter=new TextBox { Width=130,MaxLength=10,Margin=new Thickness(10,0,10,0),VerticalAlignment=VerticalAlignment.Center };
        var exportButton=Ui.Button("选择导出目录",()=>Export(filter.Text.Trim()));
        AutomationProperties.SetName(filter,"导出日期范围");AutomationProperties.SetAutomationId(filter,"exportRange");
        AutomationProperties.SetAutomationId(exportButton,"chooseExport");
        export.Children.Add(Ui.Row(Ui.Label("年 / 年-月 / 年-月-日"),filter,exportButton));
        body.Children.Add(SettingsSection("exportSection","导出原文",Ui.Label("明文"),export));
        body.Children.Add(SettingsSection("aboutSection","关于原笺",Ui.Label("P0.4.8"),info));
        var scroll=new ScrollViewer {Content=body,Background=Ui.Paper,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        AutomationProperties.SetAutomationId(scroll,"settingsScroll");
        return scroll;
    }
    void Export(string prefix) {
        DateTime test;
        if(prefix!="" && !DateTime.TryParseExact(prefix,new[]{"yyyy","yyyy-MM","yyyy-MM-dd"},System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,out test)) { Notice("日期格式示例  2026-12-18");return; }
        string[] ids=Store.Find("",prefix).Select(e=>e.Id).ToArray();
        if(ids.Length==0){ Notice("所选范围内没有原文。");return; }
        if(MessageBox.Show(Shell,"即将导出 "+ids.Length+" 篇明文，含该范围内的未拆信全文、私密记录、标签、修订、原图及可能含位置的图片元数据。任何能打开文件的人都可以阅读。以后在原笺删除也不会清除外部副本。继续吗？","确认明文导出",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes || locked)return;
        using(var picker=new Forms.FolderBrowserDialog { Description="选择父目录，原笺会新建一个带时间的子目录" }) {
            if(picker.ShowDialog(new NativeWindowOwner(Shell))!=Forms.DialogResult.OK || locked)return;
            string path=Path.Combine(picker.SelectedPath,"Yuanjian-"+Clock.Now.ToString("yyyyMMdd-HHmmss"));
            Transfer(delegate { Store.Export(path,ids);return "已导出到 "+path; },null);
        }
    }
    void Inspect(PasswordBox pass,PasswordBox confirm,bool restore,Action refresh) {
        if(pass.Password.Length==0){ Notice("请先输入备份口令。");return; }
        var picker=new OpenFileDialog { Filter="原笺备份|*.yjb",CheckFileExists=true };
        if(picker.ShowDialog(Shell)!=true || locked)return;
        string file=picker.FileName,password=pass.Password;
        pass.Clear();confirm.Clear();
        Transfer(delegate {
            using(var guard=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                string summary=Store.Preview(file,password);
                WriteSetting("verify",Stamp());
                if(!restore) return "备份验证通过。"+Environment.NewLine+summary;
                bool yes=Shell.Dispatcher.Invoke(new Func<bool>(delegate {
                    return !locked && MessageBox.Show(Shell,summary+"\n\n确认恢复到当前空库？","恢复预检",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes && !locked;
                }));
                if(!yes)return "已取消恢复。";
                Store.Restore(file,password);
                return "恢复完成。可在原笺簿查看记录。";
            }
        },refresh);
    }
    async void Transfer(Func<string> action,Action refresh) {
        if(busy)return;
        busy=true; ((UIElement)Shell.Content).IsEnabled=false; Notice("正在处理本机文件，请稍候…");
        string result;
        try { result=await Task.Run(action); }
        catch(Exception ex) {
            Diagnostics.Record(ex);
            result=ex is InvalidOperationException ? "操作未完成。恢复需要无记录、无草稿的空库。" :
                "操作未完成。请检查口令、备份完整性、文件权限和可用空间。若导出中断，请清理已生成的明文。";
        } finally {
            busy=false; ((UIElement)Shell.Content).IsEnabled=true;
        }
        if(!locked && Shell.IsVisible) {
            if(refresh!=null)refresh();
            Notice("处理结束");
            MessageBox.Show(Shell,result,"原笺");
        }
    }
 }
 internal class NativeWindowOwner : Forms.IWin32Window {
    public IntPtr Handle { get; private set; }
    public NativeWindowOwner(Window shell) { Handle=new System.Windows.Interop.WindowInteropHelper(shell).Handle; }
 }
}
