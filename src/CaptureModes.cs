using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Yuanjian {
 internal sealed partial class Host {
    static Button ModeButton(string icon,string title,string id,Action action) {
        var button=Ui.Button(title,action);
        button.Style=Ui.Style("GhostButton");
        button.Padding=new Thickness(8,5,8,5);
        button.VerticalAlignment=VerticalAlignment.Center;
        button.Content=Ui.Row(Ui.Icon(icon,15),new TextBlock {
            Text=title,FontSize=13,Margin=new Thickness(5,0,0,0),VerticalAlignment=VerticalAlignment.Center
        });
        AutomationProperties.SetName(button,title);
        AutomationProperties.SetAutomationId(button,id);
        return button;
    }
    FrameworkElement MiniHeader() {
        var bar=new DockPanel { Height=38,Visibility=Visibility.Collapsed };
        var expand=ModeButton("expand","展开","expand",Capture);
        expand.ToolTip="在完整窗口继续书写";
        expand.Margin=new Thickness(0,0,-6,0);Ui.Polish(expand);
        DockPanel.SetDock(expand,Dock.Right);
        bar.Children.Add(expand);
        miniClock=Ui.Label("");
        miniClock.Margin=new Thickness(2,0,0,0);
        miniClock.FontSize=13;
        miniClock.VerticalAlignment=VerticalAlignment.Center;
        bar.Children.Add(miniClock);
        return bar;
    }
    void SetMode(bool small,CaptureView view) {
        if(mini!=small)System.Windows.Shell.WindowChrome.SetWindowChrome(Shell,small?null:chrome);
        mini=small;
        header.Visibility=small?Visibility.Collapsed:Visibility.Visible;
        miniBar.Visibility=small?Visibility.Visible:Visibility.Collapsed;
        layout.Margin=new Thickness(small?16:0,0,small?16:0,0);
        footer.Height=small?26:28;
        footer.Margin=new Thickness(small?0:24,0,small?0:24,0);
        surface.Margin=small?new Thickness(0,0,0,26):
            (page=="write" || page=="letter")?new Thickness(24,0,24,0):new Thickness(32,6,32,34);
        surface.MaxWidth=small || page=="write" || page=="letter"?Double.PositiveInfinity:1048;
        if(small)UpdateMiniDate();
        desktop.SetMini(small);
        if(view!=null)view.SetMini(small);
        FitPage();
        // Date is refreshed by the minute timer as well.
    }
    void UpdateMiniDate() {
        miniClock.Text=Clock.Now.ToString("M 月 d 日   dddd",System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
    }
    void Hotkey() {
        Diagnostics.Trace("host.hotkey");
        OpenCapture(true);
    }
    bool RecoverRetained() {
        // A failed lock-time flush can belong to a reply or revision, not the quick note.
        if(!retained)return false;
        retained=false;hidden=false;
        desktop.Reveal();
        Notice("草稿未写入，已保留文字。可重试保存。");
        FocusBox(surface);
        Diagnostics.Trace("unlock.retained");
        return true;
    }
    void OpenCapture(bool small) {
        if(locked||quitting||busy||!Shell.IsEnabled||RecoverRetained())return;
        var view=surface.Content as CaptureView;
        if(page=="write" && view!=null && !view.Finished) {
            hidden=false;
            if(mini!=small) {
                SetMode(small,view);
                Notice("");
            }
            desktop.Reveal();
            view.FocusEditor();
            return;
        }
        Show("write",0,NewCapture,small);
    }
    CaptureView NewCapture() {
        var capture=new CaptureView(this);
        if(page=="letter")capture.RestoreSelection(letterCaret,letterSelection);
        capture.MiniHeightRequested+=height=>{
            if(mini && !hidden && !locked && surface.Content==capture)desktop.ResizeMini(height);
        };
        return capture;
    }

 }
}
