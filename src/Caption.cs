using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Interop;
namespace Yuanjian {
 internal sealed partial class Host {
    readonly WindowChrome chrome=new WindowChrome { CaptionHeight=48,ResizeBorderThickness=new Thickness(6),
        GlassFrameThickness=new Thickness(1),CornerRadius=new CornerRadius(8),UseAeroCaptionButtons=false };
    Button zoom;
    void FitPage() {
        if((page=="write" || page=="letter") && !mini) {
            double width=layout.ActualWidth;
            surface.MaxWidth=Math.Min(Ui.TextWidth,Math.Max(508,width*.61));
        }
    }
    void InstallCaption() {
        WindowChrome.SetWindowChrome(Shell,chrome);
        layout.SizeChanged+=delegate {FitPage();};
        Shell.SourceInitialized+=delegate {
            var source=HwndSource.FromHwnd(new WindowInteropHelper(Shell).Handle);
            source.AddHook(CaptionHit);
        };
    }
    IntPtr CaptionHit(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled) {
        if(mini || !zoom.IsVisible || !Shell.IsEnabled)return IntPtr.Zero;
        if(msg==0x84) {
            long xy=lp.ToInt64();
            var p=zoom.PointFromScreen(new Point((short)xy,(short)(xy>>16)));
            if(p.X>=0 && p.Y>=0 && p.X<zoom.ActualWidth && p.Y<zoom.ActualHeight) {
                handled=true;return new IntPtr(9); // HTMAXBUTTON enables the shell snap flyout
            }
        }
        if(msg==0xA1 && wp.ToInt64()==9){handled=true;ToggleZoom();}
        if(msg==0xA0 || msg==0x2A2 || msg==0x200)zoom.Background=msg==0xA0 && wp.ToInt64()==9?Ui.Hover:Brushes.Transparent;
        return IntPtr.Zero;
    }
    void ToggleZoom(){
        if(Shell.WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(Shell);
        else SystemCommands.MaximizeWindow(Shell);
    }
    void CaptionTools(StackPanel tools) {
        tools.Children.Add(new Border{Width=1,Height=18,Background=Ui.Line,Margin=new Thickness(6,0,3,0)});
        Func<string,string,string,Action,Button> make=(id,name,icon,run)=>{
            var b=Ui.Button(name,run);
            b.Style=Ui.Style("GhostButton");b.Content=Ui.Icon(icon,18,Ui.Ink);
            b.ToolTip=name;b.Width=39;b.Height=38;b.Padding=new Thickness(0);
            b.VerticalAlignment=VerticalAlignment.Center;
            AutomationProperties.SetName(b,name);AutomationProperties.SetAutomationId(b,id);
            Ui.Polish(b);tools.Children.Add(b);return b;
        };
        make("windowMin","最小化","min",()=>SystemCommands.MinimizeWindow(Shell));
        zoom=make("windowMax","最大化","max",ToggleZoom);
        make("windowClose","关闭","close",()=>SystemCommands.CloseWindow(Shell));
        Shell.StateChanged+=delegate {
            bool max=Shell.WindowState==WindowState.Maximized;
            zoom.Content=Ui.Icon(max?"restore":"max",18,Ui.Ink);
            zoom.ToolTip=max?"还原":"最大化";AutomationProperties.SetName(zoom,(string)zoom.ToolTip);
            layout.Margin=new Thickness(max?8:mini?16:0,max?8:0,max?8:mini?16:0,max?8:0);
        };
    }
 }
}
