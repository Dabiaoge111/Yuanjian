using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Yuanjian
{
    // Render in the existing protected window. A space change or session lock removes this page.
    sealed class MediaPanel : Grid
    {
        readonly UIElement page;
        MediaPanel(UIElement page) { this.page=page;Children.Add(page); }
        public static Grid Wrap(UIElement page) { return new MediaPanel(page); }

        public static Border Thumb(IHost host,Entry entry,int index,double size)
        {
            var frame=new Border{Width=size,Height=size,Background=Ui.Tint,CornerRadius=new CornerRadius(8),
                VerticalAlignment=VerticalAlignment.Top};
            var photo=entry.Photos[index];
            try {
                var bitmap=PhotoCodec.Decode(host.Store.ReadPhoto(entry.Id,photo.Id,true),256);
                frame.Background=new ImageBrush(bitmap){Stretch=Stretch.UniformToFill};
                frame.ToolTip="图片 "+(index+1)+" / "+entry.Photos.Count;
            } catch(Exception ex) {
                Diagnostics.Record(ex,"thumb");
                frame.Child=new TextBlock {Text="缺图",Foreground=Ui.Red,FontSize=12,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                frame.ToolTip="缩略图无法读取，请点开检查原图。";
            }
            return frame;
        }

        public static WrapPanel Strip(IHost host,Entry entry)
        {
            var strip=new WrapPanel{Margin=new Thickness(0,6,0,6)};
            for(int i=0;i<entry.Photos.Count;i++) {
                int index=i;
                var button=new Button{Content=Thumb(host,entry,i,94),Style=Ui.Style("GhostButton"),
                    Padding=new Thickness(2),Margin=new Thickness(0,0,6,6)};
                AutomationProperties.SetAutomationId(button,"detailPhoto"+(i+1));
                AutomationProperties.SetName(button,"放大图片 "+(i+1));
                button.Click+=delegate {
                    DependencyObject current=button;
                    while(current!=null && !(current is MediaPanel))current=VisualTreeHelper.GetParent(current);
                    var root=current as MediaPanel;
                    if(root!=null)root.Open(host,entry,index,button);
                };
                strip.Children.Add(button);
            }
            return strip;
        }

        void Open(IHost host,Entry entry,int index,Button origin)
        {
            if(Children.Count!=1)return;
            var viewer=new DockPanel{Background=Ui.Paper};
            AutomationProperties.SetAutomationId(viewer,"photoViewer");
            var image=new Image{Stretch=Stretch.Uniform,Margin=new Thickness(0,0,0,8)};
            var message=Ui.Label("");
            message.HorizontalAlignment=HorizontalAlignment.Center;
            message.VerticalAlignment=VerticalAlignment.Center;
            var canvas=new Grid();
            canvas.Children.Add(image);canvas.Children.Add(message);
            var number=Ui.Label("");
            number.VerticalAlignment=VerticalAlignment.Center;
            number.Margin=new Thickness(14,0,20,0);
            Action<int> show=step=>{
                index=(index+step+entry.Photos.Count)%entry.Photos.Count;
                number.Text=(index+1)+" / "+entry.Photos.Count;
                image.Source=null;
                message.Text="";
                try {
                    var bytes=host.Store.ReadPhoto(entry.Id,entry.Photos[index].Id,false);
                    image.Source=PhotoCodec.Decode(bytes,2560);
                } catch(Exception ex) {
                    Diagnostics.Record(ex,"photo");
                    message.Text="无法读取原图，请检查完整备份。";
                }
            };
            Action close=delegate {
                image.Source=null;
                Children.Remove(viewer);
                page.Visibility=Visibility.Visible;
                origin.Focus();
            };
            var before=Ui.Button("上一张",()=>show(-1));
            var after=Ui.Button("下一张",()=>show(1));
            var back=Ui.Button("返回  Esc",close,true);
            AutomationProperties.SetAutomationId(before,"prevPhoto");
            AutomationProperties.SetAutomationId(after,"nextPhoto");
            AutomationProperties.SetAutomationId(back,"closePhoto");
            AutomationProperties.SetAutomationId(number,"photoNumber");
            before.IsEnabled=after.IsEnabled=entry.Photos.Count>1;
            Ui.Quiet(before);Ui.Quiet(after);Ui.Quiet(back,true);
            var controls=Ui.Row(before,after,number,back);
            controls.HorizontalAlignment=HorizontalAlignment.Center;
            DockPanel.SetDock(controls,Dock.Bottom);
            viewer.Children.Add(controls);viewer.Children.Add(canvas);
            viewer.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape){e.Handled=true;close();}
                else if(e.Key==Key.Left || e.Key==Key.Right){e.Handled=true;show(e.Key==Key.Left?-1:1);}
            };
            viewer.Loaded+=delegate {if(viewer.IsVisible && !viewer.IsKeyboardFocusWithin)back.Focus();};
            page.Visibility=Visibility.Hidden;
            Children.Add(viewer);
            show(0);back.Focus();
        }
    }
}
