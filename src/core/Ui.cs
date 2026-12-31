using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Shapes;

namespace Yuanjian {
 public static partial class Ui {
    public static readonly Brush Ink=ColorOf("#383942"), Green=ColorOf("#5155B5"),
        Muted=ColorOf("#6D707E"), Red=ColorOf("#B33135"), Paper=ColorOf("#FFFFFF"),
        Line=ColorOf("#ECEEF3"), Tint=ColorOf("#EEF0FF"), Accent=ColorOf("#595DC4"),
        Placeholder=ColorOf("#737683"), DateSlash=ColorOf("#A1A5DA"),
        Hover=ColorOf("#F6F7FA"), Disabled=ColorOf("#F5F6F8");
    public static readonly FontFamily BodyFace=new FontFamily("Segoe UI Variable, Segoe UI, Microsoft YaHei UI");
    public static readonly FontFamily DateFace=new FontFamily("Georgia, Times New Roman");
    public const double TextWidth=640, BarHeight=56, ActionSize=36, GlyphSize=20, NavigationSize=15,
        DateSize=40, BodySize=19, BodyLine=36, ToolSize=14, HintSize=13, StatusSize=12;
    public static Brush ColorOf(string hex) {
        var brush=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        brush.Freeze(); return brush;
    }
    public static Style Style(string key) { return (Style)Application.Current.FindResource(key); }
    public static TextBlock Title(string text) {
        return new TextBlock { Text=text, Foreground=Ink, FontSize=21, FontWeight=FontWeights.SemiBold, Margin=new Thickness(0,0,0,16) };
    }
    public static TextBlock Label(string text) {
        return new TextBlock { Text=text, Foreground=Muted, FontSize=14, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,4,0,6) };
    }
    public static Button Button(string text, Action click, bool primary=false) {
        var b=new Button { Content=text };
        if(primary)b.Style=Style("PrimaryButton");
        b.Click+=(s,e)=>click(); return b;
    }
    public static void WritingStyle(TextBox box) {
        box.FontFamily=BodyFace;box.FontSize=BodySize;box.Foreground=Ink;box.CaretBrush=Accent;
        TextBlock.SetLineHeight(box,BodyLine);
    }
    public static Button Quiet(Button button,bool active=false) {
        button.Style=Style(active?"LinkButton":"GhostButton");
        button.Padding=new Thickness(12,7,12,7);
        button.Margin=new Thickness(0,2,6,2);
        button.FontSize=14;
        if(active){button.Background=Tint;button.Foreground=Green;}
        Polish(button,active?18:9);
        return button;
    }
    public static Border Card(UIElement child) {
        return new Border { Child=child, Background=Brushes.White, BorderBrush=Line, BorderThickness=new Thickness(1),
          CornerRadius=new CornerRadius(14), Padding=new Thickness(20,16,20,16), Margin=new Thickness(0,0,0,12) };
    }
    public static WrapPanel Row(params UIElement[] items) {
        var p=new WrapPanel(); foreach(var item in items)p.Children.Add(item); return p;
    }
    // A fixed 24-unit grid keeps all line weights and optical sizes consistent at different DPIs.
    public static FrameworkElement Icon(string key,double size=16,Brush color=null) {
        string d;
        switch(key) {
            case "tagHash": d="M10,4 L7,20 M17,4 L14,20 M5,9 H20 M4,15 H19";break;
            case "min": d="M5,12 H19";break;
            case "max": d="M5,5 H19 V19 H5 Z";break;
            case "restore": d="M5,8 H16 V19 H5 Z M8,8 V5 H19 V16 H16";break;
            case "home": d="M3,10 L12,3 21,10 V20 Q21,21 20,21 H15 V14 H9 V21 H4 Q3,21 3,20 Z";break;
            case "expand": d="M4,10 V4 H10 M14,4 H20 V10 M20,14 V20 H14 M10,20 H4 V14";break;
            case "compact": d="M9,4 V9 H4 M20,9 H15 V4 M15,20 V15 H20 M4,15 H9 V20";break;
            case "calendar": d="M5,5 H19 Q21,5 21,7 V19 Q21,21 19,21 H5 Q3,21 3,19 V7 Q3,5 5,5 Z M7,3 V7 M17,3 V7 M3,10 H21 M7,14 H9 M12,14 H14 M7,17 H9";break;
            case "search": d="M17.5,10.5 A7,7 0 1 1 3.5,10.5 A7,7 0 1 1 17.5,10.5 M16,16 L21,21";break;
            case "pen": d="M13,5 H6 Q3.5,5 3.5,7.5 V18 Q3.5,20.5 6,20.5 H16.5 Q19,20.5 19,18 V12 M9,15.5 L10,11.6 18.2,3.4 Q19.5,2.1 20.8,3.4 Q22.3,4.9 21,6.2 L12.8,14.5 Z";break;
            case "close": d="M6,6 L18,18 M6,18 L18,6";break;
            case "down": d="M6.5,9 L12,14.5 17.5,9";break;
            case "arrow": d="M9,5 L16,12 9,19";break;
            case "check": d="M4,12 L9,17 20,6";break;
            case "clock": d="M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,7 V12 L15.5,14";break;
            case "trash": d="M3,6 H21 M9,6 V3 H15 V6 M6,6 L7,21 H17 L18,6 M10,10 V17 M14,10 V17";break;
            case "lock": d="M8,10 V7 A4,4 0 0 1 16,7 V10 M6,10 H18 Q20,10 20,12 V19 Q20,21 18,21 H6 Q4,21 4,19 V12 Q4,10 6,10 Z M12,14 V17";break;
            case "reply": d="M10,5 L3,11 10,17 M4,11 H14 C19,11 21,14 21,19";break;
            case "back": d="M10,5 L3,12 10,19 M3,12 H21";break;
            case "book": d="M6,3 H19 Q20,3 20,4 V21 H6 Q3.5,21 3.5,18.5 V5.5 Q3.5,3 6,3 Z M3.5,18.5 Q3.5,16 6,16 H20 M8,3 V16 M12,7 H16";break;
            case "plus":d="M5,12 H19 M12,5 V19";break;
            case "filter": d="M3,6 H8 M12,6 H21 M3,17 H13 M17,17 H21 M12,6 A2,2 0 1 0 8,6 A2,2 0 1 0 12,6 M17,17 A2,2 0 1 0 13,17 A2,2 0 1 0 17,17";break;
            case "settings":d="M9,4 L10,2.5 H14 L15,4 17,5.2 19,5.1 21,8.5 20,10.2 V13.8 L21,15.5 19,18.9 17,18.8 15,20 14,21.5 H10 L9,20 7,18.8 5,18.9 3,15.5 4,13.8 V10.2 L3,8.5 5,5.1 7,5.2 Z M15.5,12 A3.5,3.5 0 1 0 8.5,12 A3.5,3.5 0 1 0 15.5,12";break;
            case "inbox":d="M4,5 H20 Q22,5 22,7 V17 Q22,19 20,19 H4 Q2,19 2,17 V7 Q2,5 4,5 Z M3,6 L12,13 21,6";break;
            case "keyboard": d="M4,5 H20 Q22,5 22,7 V17 Q22,19 20,19 H4 Q2,19 2,17 V7 Q2,5 4,5 M6,9 H6.1 M10,9 H10.1 M14,9 H14.1 M18,9 H18.1 M6,12 H6.1 M10,12 H10.1 M14,12 H14.1 M18,12 H18.1 M8,15.5 H16";break;
            default: d="M12,16 V11 M12,7 H12.1 M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12";break;
        }
        var grid=new Canvas { Width=24,Height=24 };
        var line=new Path { Data=Geometry.Parse(d),StrokeThickness=1.55,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round };
        if(color==null)line.SetBinding(Shape.StrokeProperty,new System.Windows.Data.Binding { Path=new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty), RelativeSource=System.Windows.Data.RelativeSource.Self });
        else line.Stroke=color;
        grid.Children.Add(line);
        return new Viewbox { Child=grid,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false };
    }
    public static FrameworkElement Brand() {
        var panel=new Canvas { Width=22, Height=22 };
        panel.Children.Add(new Rectangle { Width=22, Height=22, RadiusX=5, RadiusY=5,
            Fill=new LinearGradientBrush(Color.FromRgb(94,153,232),Color.FromRgb(83,74,184),45) });
        panel.Children.Add(new Path { Data=Geometry.Parse("M4,17 C7,7 15,15 18,5"),
            Stroke=Brushes.White, StrokeThickness=1.5, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round });
        return panel;
    }
    public static void StyleApp(Application app) {
        // Only embedded, static XAML is read. No diary strings enter markup.
        var styles=(ResourceDictionary)XamlReader.Parse(Theme
            .Replace("@ink",Ink.ToString()).Replace("@brand",Accent.ToString())
            .Replace("@muted",Muted.ToString()).Replace("@action",Green.ToString())
            .Replace("@disabled",Disabled.ToString()).Replace("@tint",Tint.ToString()));
        styles[typeof(JournalBox)]=styles[typeof(TextBox)];
        app.Resources=styles;
    }
 }
}
