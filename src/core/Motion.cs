using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Yuanjian {
 public static partial class Ui {
    public static bool Animate {get{return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;}}
    public static DoubleAnimation Transition(double start,double end,int ms) {
        return new DoubleAnimation(start,end,TimeSpan.FromMilliseconds(ms)) {
            EasingFunction=new QuadraticEase {EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop
        };
    }
    public static void Reveal(UIElement view,int ms) {
        if(Animate && view!=null)view.BeginAnimation(UIElement.OpacityProperty,Transition(.15,1,ms));
    }
    public static void Polish(Button button,double radius=9) {
        var ring=Style("KeyboardFocus");
        button.PreviewMouseLeftButtonDown+=delegate {button.FocusVisualStyle=null;};
        button.PreviewKeyDown+=delegate {button.FocusVisualStyle=ring;};
        button.LostKeyboardFocus+=delegate {button.FocusVisualStyle=ring;};
        Action<bool> paint=pressed=>{
            var hover=button.Template.FindName("hover",button) as Border;
            if(hover==null)return;
            var active=button.IsEnabled && button.IsMouseOver;
            hover.Background=pressed?Tint:Hover;
            double from=hover.Opacity;
            hover.Opacity=active?1:0;
            hover.BeginAnimation(UIElement.OpacityProperty,Animate?Transition(from,hover.Opacity,pressed?80:100):null);
        };
        button.Loaded+=delegate {
            var frame=button.Template.FindName("frame",button) as Border;
            var hover=button.Template.FindName("hover",button) as Border;
            if(hover==null || frame==null)return;
            frame.CornerRadius=hover.CornerRadius=new CornerRadius(radius);
            hover.Opacity=0;
        };
        button.MouseEnter+=delegate {paint(false);};
        button.MouseLeave+=delegate {paint(false);};
        button.PreviewMouseLeftButtonDown+=delegate {paint(true);};
        button.PreviewMouseLeftButtonUp+=delegate {paint(false);};
    }
 }
}
