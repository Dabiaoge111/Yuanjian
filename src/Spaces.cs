using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Reflection;

namespace Yuanjian {
 internal static class Spaces {
    public const string Personal="Personal", Demo="P0-Demo";
    public static string Root {
        get {
            var id=Diagnostics.TestId;
            return id!=null ? Path.Combine(Path.GetTempPath(),"Yuanjian-Test-"+id)
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Yuanjian");
        }
    }
    public static string PathFor(string choice) {
        if(choice!=Personal && choice!=Demo)throw new InvalidDataException();
        return Path.Combine(Root,choice);
    }
    public static string Selected {
        get {
            var file=Path.Combine(Root,"space.txt");
            var name=File.Exists(file)?File.ReadAllText(file).Trim():null;
            return name==Personal || name==Demo ? name : null;
        }
    }
    public static void Remember(string choice) {
        PathFor(choice);
        Directory.CreateDirectory(Root);
        var file=Path.Combine(Root,"space.txt");
        var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(temp,choice);
            if(File.Exists(file))File.Replace(temp,file,null);
            else File.Move(temp,file);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }
    public static bool LegacyOpen() {
        EventWaitHandle legacy;
        if(!EventWaitHandle.TryOpenExisting(@"Local\Yuanjian.P0.Show."+(Diagnostics.TestId??""),out legacy))return false;
        legacy.Dispose();
        return true;
    }
    public static string Choose(bool oldOpen) {
        var window=new Window { Title="原笺",Width=566,Height=468,MinWidth=458,MinHeight=392,
            Background=Ui.Paper,Foreground=Ui.Ink,FontSize=14,FontFamily=Ui.BodyFace,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,UseLayoutRounding=true };
        AutomationProperties.SetAutomationId(window,"welcome");
        var paper=new StackPanel { MaxWidth=410,Margin=new Thickness(25,28,25,24),VerticalAlignment=VerticalAlignment.Center };
        var brand=Ui.Brand();brand.HorizontalAlignment=HorizontalAlignment.Center;
        paper.Children.Add(brand);
        var name=Ui.Title("原笺");name.FontSize=22;name.FontFamily=Ui.BodyFace;
        name.Foreground=Ui.Ink;name.TextAlignment=TextAlignment.Center;name.Margin=new Thickness(0,9,0,18);
        paper.Children.Add(name);
        var headline=Ui.Title("一句话，也值得记下。");
        headline.TextAlignment=TextAlignment.Center;headline.FontSize=21;headline.Margin=new Thickness(0,0,0,6);
        paper.Children.Add(headline);
        var caption=Ui.Label("记录保存在这台电脑上，换机前请手动备份。");
        caption.TextAlignment=TextAlignment.Center;caption.Margin=new Thickness(0,3,0,24);paper.Children.Add(caption);
        string choice=null;
        var start=Ui.Button("开始使用原笺",()=>{choice=Personal;window.DialogResult=true;},true);
        var demo=Ui.Button("体验演示",()=>{choice=Demo;window.DialogResult=true;});
        AutomationProperties.SetAutomationId(start,"startPersonal");
        AutomationProperties.SetAutomationId(demo,"startDemo");
        foreach(var b in new[]{start,demo}) {
            Ui.Quiet(b,b==start);b.Width=268;b.Height=43;b.FontSize=15;b.Margin=new Thickness(0,0,0,10);
            paper.Children.Add(b);
        }
        demo.IsEnabled=!oldOpen;
        var note=Ui.Label(oldOpen?"旧版正在运行。请先从旧版托盘退出，再重新打开演示空间。":"个人试用与演示分开保存，可在设置中切换。");
        note.TextAlignment=TextAlignment.Center;note.FontSize=13;paper.Children.Add(note);
        window.Content=new ScrollViewer {Content=paper,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        return window.ShowDialog()==true?choice:null;
    }
 }

 internal sealed partial class Host {
    bool feedback;
    TextBlock spaceLabel;
    bool Personal { get {return Path.GetFileName(folder)==Spaces.Personal;} }
    string SpaceTitle { get {return Personal?"个人试用 · 本机保存":"演示版 · 仅用虚构内容";} }
    static string Executable {get{return Assembly.GetExecutingAssembly().Location;}}
    internal void SwitchSpace() {
        if(locked||busy||quitting||!Shell.IsEnabled||!Flush())return;
        string choice=Personal?Spaces.Demo:Spaces.Personal;
        if(choice==Spaces.Demo && Spaces.LegacyOpen()) { Notice("旧版正在运行，请从旧版托盘退出后重试。");return; }
        var destination=Spaces.PathFor(choice);
        JournalStore candidate=null;
        bool receipt;
        try {
            candidate=new JournalStore(destination,Clock);
            candidate.LoadDraft("capture");
            receipt=ReadSettingAt(destination,"receipt","on")!="off";
            Spaces.Remember(choice);
        } catch(Exception ex) {
            if(candidate!=null)candidate.Dispose();
            Diagnostics.Record(ex,"switch");
            Notice("空间切换未完成，已留在原空间。请检查本机存储。");return;
        }
        if(clearSecrets!=null){clearSecrets();clearSecrets=null;}
        desktop.ChangeFolder(destination);
        balloons.Clear();libraryState=null;lastSave=null;retained=false;
        surface.Content=null;page="";
        var old=Store;
        Store=candidate;folder=destination;
        old.Dispose();
        feedback=receipt;
        BindShortcuts();
        spaceLabel.Text=SpaceTitle;
        spaceLabel.Visibility=Personal?Visibility.Collapsed:Visibility.Visible;
        Capture();Poll();
    }
    CheckBox Option(string id,string label,bool value,Action<bool> apply) {
        var box=new CheckBox { Style=Ui.Style("Switch"),IsChecked=value,VerticalAlignment=VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(box,id);AutomationProperties.SetName(box,label);
        bool updating=false;
        RoutedEventHandler changed=delegate {
            if(updating)return;
            try {apply(box.IsChecked==true);value=box.IsChecked==true;}
            catch(Exception ex) {
                Diagnostics.Record(ex,"option");updating=true;box.IsChecked=value;updating=false;
                Notice("设置未保存，请检查文件路径或当前用户权限。");
            }
        };
        box.Checked+=changed;box.Unchecked+=changed;
        RoutedEventHandler slide=delegate {
            if(!box.IsLoaded || !Ui.Animate)return;
            var thumb=box.Template.FindName("thumb",box) as FrameworkElement;
            if(thumb==null)return;
            var shift=new System.Windows.Media.TranslateTransform();
            thumb.RenderTransform=shift;
            shift.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,Ui.Transition(box.IsChecked==true?-17:17,0,140));
        };
        box.Checked+=slide;box.Unchecked+=slide;
        return box;
    }
    FrameworkElement SpaceCard(Action<int> setCount) {
        var box=new StackPanel();
        var headerRow=new DockPanel();
        var toggle=Ui.Button(Personal?"切换到演示空间":"切换到个人空间",SwitchSpace);
        SettingAction(toggle);
        AutomationProperties.SetAutomationId(toggle,"switchSpace");
        DockPanel.SetDock(toggle,Dock.Right);headerRow.Children.Add(toggle);
        var badge=Ui.Label(SpaceTitle);badge.FontSize=14;badge.Foreground=Ui.Ink;
        badge.VerticalAlignment=VerticalAlignment.Center;headerRow.Children.Add(badge);
        box.Children.Add(headerRow);
        string shown=Diagnostics.TestId==null?folder:"隔离测试库  /  "+Path.GetFileName(folder);
        var path=HelpText(shown);AutomationProperties.SetAutomationId(path,"spacePath");box.Children.Add(path);
        box.Children.Add(HelpText(Personal?"只保存在此 Windows 用户下。换机前请手动备份。":"仅输入虚构内容。使用图片、标签或排除重逢后，旧版将无法打开此演示库。"));
        setCount(Store.Find("","").Count);
        return new Border { Child=box, Padding=new Thickness(0,4,0,14) };
    }
 }
}
