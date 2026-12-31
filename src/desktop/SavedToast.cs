using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms=System.Windows.Forms;

namespace Yuanjian
{
    public sealed partial class Desktop
    {
        Window savedToast;
        int savedEpoch;
        [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW")]
        static extern IntPtr GetStyle(IntPtr hwnd,int index);
        [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW")]
        static extern IntPtr SetStyle(IntPtr hwnd,int index,IntPtr value);
        const int ExStyle=-20,NoActivate=0x08000000,ToolWindow=0x80,Transparent=0x20;

        Window NewToast()
        {
            var toast=new Window {
                Width=114,Height=40,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                Background=Brushes.Transparent,AllowsTransparency=true,ShowActivated=false,
                ShowInTaskbar=false,Topmost=true,Focusable=false,IsHitTestVisible=false,
                Content=new Border {
                    Background=Ui.Green,CornerRadius=new CornerRadius(20),
                    Child=new TextBlock {Text="✓  已记下",Foreground=Brushes.White,
                        FontSize=15,FontFamily=Ui.BodyFace,
                        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}
                }
            };
            AutomationProperties.SetAutomationId(toast,"savedToast");
            var hwnd=new WindowInteropHelper(toast).EnsureHandle();
            const long flags=NoActivate|ToolWindow|Transparent;
            SetStyle(hwnd,ExStyle,new IntPtr(GetStyle(hwnd,ExStyle).ToInt64()|flags));
            if((GetStyle(hwnd,ExStyle).ToInt64() & flags)!=flags) {toast.Close();throw new InvalidOperationException();}
            return toast;
        }
        public void ShowSaved()
        {
            if(closed || locked)return;
            try {
                int generation=++savedEpoch;
                if(savedToast==null)savedToast=NewToast();
                var toast=savedToast;
                toast.BeginAnimation(Window.OpacityProperty,null);
                var area=Forms.Screen.FromHandle(handle).WorkingArea;
                var hwnd=new WindowInteropHelper(toast).Handle;
                for(int i=0;i<2;i++) {
                    uint dpi=GetDpiForWindow(hwnd);
                    int width=(int)(114*dpi/96),height=(int)(40*dpi/96);
                    SetWindowPos(hwnd,IntPtr.Zero,area.Left+(area.Width-width)/2,
                        area.Bottom-height-(int)(42*dpi/96),width,height,0x14);
                    if(GetDpiForWindow(hwnd)==dpi)break;
                }
                toast.Opacity=1;
                toast.Show();
                if(Ui.Animate)Ui.Reveal((UIElement)toast.Content,160);
                var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(Ui.Animate?160:0)){
                    BeginTime=TimeSpan.FromMilliseconds(640),EasingFunction=new QuadraticEase {EasingMode=EasingMode.EaseOut}
                };
                fade.Completed+=delegate { if(savedEpoch==generation)ClearSaved(); };
                toast.BeginAnimation(Window.OpacityProperty,fade);
                Diagnostics.Trace("SAVED_TOAST");
            } catch(Exception ex) { Diagnostics.Record(ex,"toast"); }
        }
        public void ClearSaved()
        {
            savedEpoch++;
            if(savedToast==null || !savedToast.IsVisible)return;
            savedToast.Hide();
            savedToast.BeginAnimation(Window.OpacityProperty,null);
            Diagnostics.Trace("TOAST_END");
        }
    }
}
