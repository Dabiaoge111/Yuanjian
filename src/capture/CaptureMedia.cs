using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Yuanjian
{
    public sealed partial class CaptureView
    {
        const string PhotoLimit="PNG / JPEG · 最多 9 张，每张 20 MB 以内，限 4000 万像素、单边 16384 像素";
        readonly StackPanel media=new StackPanel(),photos=new StackPanel{Orientation=Orientation.Horizontal};
        readonly StackPanel tags=new StackPanel{Orientation=Orientation.Horizontal};
        readonly StackPanel options=new StackPanel();
        readonly Border tagFlyout=new Border {Visibility=Visibility.Collapsed,Background=Brushes.White,
            BorderBrush=Ui.Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14)};
        Button tagButton;
        readonly TextBlock warning=new TextBlock{Foreground=Ui.Red,TextWrapping=TextWrapping.Wrap,FontSize=12,Visibility=Visibility.Collapsed};
        readonly Dictionary<string,BitmapSource> thumbs=new Dictionary<string,BitmapSource>();
        JournalBox input;
        List<string> selected;
        ScrollViewer photoScroll,tagScroll,mediaScroll,inlineScroll,tagChoices;
        List<string> known;
        List<string> KnownTags()
        {
            if(known==null)known=host.Store.Find("","").Where(e=>!e.Private && !LetterRules.Sealed(e))
                .OrderByDescending(e=>e.Created,StringComparer.Ordinal).SelectMany(e=>e.Tags??new List<string>())
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return known;
        }
        static Button Small(string id,string label,object content,Action click)
        {
            var b=Ui.Button(label,click);
            b.Style=Ui.Style("GhostButton");b.ToolTip=label;b.Content=content;b.Foreground=Ui.Green;
            b.Padding=new Thickness(5,3,5,3);b.Margin=new Thickness(0);b.VerticalAlignment=VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(b,id);AutomationProperties.SetName(b,label);
            return b;
        }
        static ScrollViewer Strip(StackPanel row)
        {
            return new ScrollViewer{Content=row,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Visibility=Visibility.Collapsed};
        }
        void BuildMedia(DockPanel sheet)
        {
            if(draft.Photos==null)draft.Photos=new List<Photo>();
            selected=TagRules.Normalize(draft.Tags);
            var add=Small("addPhoto","添加图片",new System.Windows.Shapes.Path {
                Stroke=Ui.Muted,StrokeThickness=1.35,StrokeLineJoin=PenLineJoin.Round,Width=20,Height=20,
                Data=Geometry.Parse("M4,2 H16 Q18,2 18,4 V16 Q18,18 16,18 H4 Q2,18 2,16 V4 Q2,2 4,2 Z M2,15 L7,10 10,13 14,9 18,13 M8,6.5 A1.3,1.3 0 1 1 5.4,6.5 A1.3,1.3 0 1 1 8,6.5")
            },Choose);
            add.ToolTip="粘贴、拖放或选择图片\n"+PhotoLimit;
            add.Width=34;add.Height=34;
            var tag=Small("addTag","添加标签",Ui.Icon("tagHash",20,Ui.Muted),ToggleTags);
            tagButton=tag;tag.Foreground=Ui.Muted;
            tag.Width=34;tag.Height=34;tag.ToolTip="选择标签，或在正文输入 #标签";
            actions.Children.Add(add);actions.Children.Add(tag);
            photoScroll=Strip(photos);tagScroll=Strip(tags);
            media.Children.Add(warning);media.Children.Add(photoScroll);
            media.Children.Add(tagScroll);
            mediaScroll=new ScrollViewer{Content=media,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(mediaScroll,Dock.Bottom);sheet.Children.Add(mediaScroll);
            media.SizeChanged+=delegate { if(!IsLetter && !mini)Adapt();QueueHeight(); };
            mediaScroll.ScrollChanged+=delegate { QueueHeight(); };
            editor.TextChanged+=delegate {SuggestInline();};
            RenderPhotos();RenderTags();

            AllowDrop=true;
            PreviewDragOver+=delegate(object s,DragEventArgs e) {
                if(!HasImage(e.Data))return;
                e.Effects=e.AllowedEffects & DragDropEffects.Copy;e.Handled=true;
            };
            PreviewDrop+=delegate(object s,DragEventArgs e) {
                if(!HasImage(e.Data))return;
                e.Handled=true;e.Effects=e.AllowedEffects & DragDropEffects.Copy;
                if(e.Effects!=DragDropEffects.None)Receive(e.Data);
            };
            // Only touch the clipboard in response to a paste command, never when checking availability.
            editor.PreviewKeyDown+=delegate(object s,KeyEventArgs e) {
                if((e.Key==Key.V && Keyboard.Modifiers==ModifierKeys.Control ||
                    e.Key==Key.Insert && Keyboard.Modifiers==ModifierKeys.Shift) && !editor.IsComposing()) {
                    try {
                        var source=Clipboard.GetDataObject();
                        if(HasImage(source)){e.Handled=true;Receive(source);}
                    } catch {Warn("暂时无法读取剪贴板，请重试。");}
                }
            };
            DataObject.AddPastingHandler(editor,delegate(object s,DataObjectPastingEventArgs e) {
                if(!HasImage(e.SourceDataObject))return;
                e.CancelCommand();Receive(e.SourceDataObject);
            });
        }
        void SizeMedia()
        {
            if(mediaScroll==null)return;
            // Still leave a short line to type in while a restored album expands the mini window.
            double available=ActualHeight-ReminderHeight-(mini?122:IsLetter?288:Math.Max(252,206+head.Margin.Top+head.Margin.Bottom));
            mediaScroll.MaxHeight=Math.Max(26,available);
        }
        void SuggestInline()
        {
            if(inlineScroll!=null)inlineScroll.Visibility=Visibility.Collapsed;
            if(editor.Text.IndexOf('#')<0)return;
            if(inlineQueued)return;
            inlineQueued=true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,new Action(delegate {
                inlineQueued=false;
                if(!IsLoaded || finished || !editor.IsKeyboardFocusWithin || editor.IsComposing() || tagFlyout.Visibility==Visibility.Visible)return;
                var original=editor.Text;
                int cursor=editor.CaretIndex;
                if(cursor!=original.Length || cursor==0)return;
                int hash=original.LastIndexOf('#');
                if(hash<0 || (hash>0 && !Char.IsWhiteSpace(original[hash-1]) && "，。！？、；：（".IndexOf(original[hash-1])<0))return;
                string prefix=original.Substring(hash+1);
                if(prefix.Length>0 && (prefix.Trim()!=prefix || prefix.Contains("#") || TagRules.Normalize(new[]{prefix}).Count==0))return;
                if(inlineScroll==null){inlineScroll=Strip(new StackPanel{Orientation=Orientation.Horizontal});media.Children.Add(inlineScroll);}
                var choices=(StackPanel)inlineScroll.Content;
                choices.Children.Clear();
                try {
                    foreach(string name in KnownTags().Where(t=>t.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) && t!=prefix).Take(6)) {
                        var b=Small("inlineTag"+choices.Children.Count,"补全标签 "+name,"#"+name,delegate {
                            if(original!=editor.Text || editor.IsComposing())return;
                            editor.Select(hash+1,prefix.Length);
                            editor.SelectedText=name+" ";
                            editor.CaretIndex=editor.Text.Length;FocusEditor();
                        });
                        b.Focusable=false;
                        choices.Children.Add(b);
                    }
                } catch {return;} // A suggestion must never block writing.
                if(choices.Children.Count!=0)inlineScroll.Visibility=Visibility.Visible;
            }));
        }
        bool inlineQueued;
        void Warn(string message)
        {
            warning.Text=message;
            warning.Visibility=String.IsNullOrEmpty(message)?Visibility.Collapsed:Visibility.Visible;
            QueueHeight();
        }
        static bool HasImage(IDataObject data)
        {
            return data!=null && (data.GetDataPresent(DataFormats.FileDrop) || data.GetDataPresent(DataFormats.Bitmap) || data.GetDataPresent("PNG"));
        }
        static byte[] FromBitmap(BitmapSource bitmap)
        {
            if(bitmap==null || bitmap.PixelHeight>PhotoCodec.MaxSide || bitmap.PixelWidth>PhotoCodec.MaxSide ||
               (long)bitmap.PixelHeight*bitmap.PixelWidth>PhotoCodec.MaxPixels)throw new InvalidDataException();
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));
            using(var stream=new MemoryStream()){enc.Save(stream);return stream.ToArray();}
        }
        static byte[] ReadBounded(Stream stream)
        {
            if(stream==null || !stream.CanSeek || stream.Length<=0 || stream.Length>PhotoCodec.MaxBytes)throw new InvalidDataException();
            stream.Position=0;
            var result=new byte[(int)stream.Length];
            for(int offset=0;offset<result.Length;) {
                int count=stream.Read(result,offset,result.Length-offset);
                if(count==0)throw new EndOfStreamException();
                offset+=count;
            }
            return result;
        }
        internal void Receive(IDataObject source)
        {
            if(finished || saving)return;
            try {
                if(source.GetDataPresent(DataFormats.FileDrop)) {
                    AddFiles((string[])source.GetData(DataFormats.FileDrop));return;
                }
                if(draft.Photos.Count>=PhotoCodec.MaxCount){ Warn(PhotoLimit);return; }
                byte[] data=null;
                if(source.GetDataPresent("PNG")) {
                    var png=source.GetData("PNG");
                    data=png is Stream?ReadBounded((Stream)png):png as byte[];
                }
                if(data==null)data=FromBitmap(source.GetData(DataFormats.Bitmap) as BitmapSource);
                draft.Photos.Add(PhotoCodec.Import(data));
                MediaChanged(null);
            } catch {Warn("图片无法读取。"+PhotoLimit);}
        }
        void Choose()
        {
            if(draft.Photos.Count>=PhotoCodec.MaxCount){ Warn(PhotoLimit);return; }
            var picker=new OpenFileDialog{Title="添加本机图片",Multiselect=true,Filter="图片|*.png;*.jpg;*.jpeg",CheckFileExists=true};
            if(picker.ShowDialog(host.Shell)==true && host.Shell.IsVisible && IsLoaded)AddFiles(picker.FileNames);
            else if(IsLoaded)FocusEditor();
        }
        internal void AddFiles(string[] files)
        {
            if(finished || saving || files==null)return;
            int count=draft.Photos.Count;
            foreach(var path in files) {
                if(draft.Photos.Count>=PhotoCodec.MaxCount)break;
                try {
                    if(!Path.IsPathRooted(path) || path.StartsWith(@"\\",StringComparison.Ordinal))continue;
                    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                        draft.Photos.Add(PhotoCodec.Import(ReadBounded(stream)));
                } catch(Exception e) {
                    // Decoder failures are per item. Keep valid imports even if this image is unreadable.
                    if(e is OutOfMemoryException)break;
                }
            }
            int skipped=files.Length-(draft.Photos.Count-count);
            string error=skipped==0?null:"未添加 "+skipped+" 张，请检查文件。"+PhotoLimit;
            if(count!=draft.Photos.Count)MediaChanged(error);else Warn(error);
        }
        void MediaChanged(string error)
        {
            Changed();
            save.IsEnabled=draft.Photos.Count!=0 || !String.IsNullOrWhiteSpace(editor.Text);
            RenderPhotos();Warn(error);
            try { Flush(); }catch {host.Notice("草稿未写入，已保留图片，请重试。");}
            FocusEditor();
        }
        void Reorder(int from,int to)
        {
            var photo=draft.Photos[from];draft.Photos.RemoveAt(from);
            if(to>=0)draft.Photos.Insert(to,photo);else thumbs.Remove(photo.Id);
            MediaChanged(null);
        }
        void RenderPhotos()
        {
            photos.Children.Clear();
            photoScroll.Visibility=draft.Photos.Count==0?Visibility.Collapsed:Visibility.Visible;
            for(int j=0;j<draft.Photos.Count;j++) {
                int i=j;
                string n=(i+1).ToString();
                var item=draft.Photos[i];
                var column=new Grid{Width=88,Height=64,Margin=new Thickness(0,5,8,1),Clip=new RectangleGeometry(new Rect(0,0,88,64),8,8)};
                BitmapSource source;
                if(!thumbs.TryGetValue(item.Id,out source))thumbs[item.Id]=source=PhotoCodec.Decode(item.Data,180);
                var image=new Image{Source=source,Stretch=Stretch.UniformToFill,Width=88,Height=64};
                AutomationProperties.SetAutomationId(image,"photo"+n);
                AutomationProperties.SetName(image,"图片 "+n);
                column.Children.Add(image);
                var left=Small("photoLeft"+n,"前移",Ui.Icon("back",13),()=>Reorder(i,i-1));
                var right=Small("photoRight"+n,"后移",Ui.Icon("arrow",13),()=>Reorder(i,i+1));
                left.IsEnabled=i!=0;right.IsEnabled=i!=draft.Photos.Count-1;
                var remove=Small("photoRemove"+n,"移除图片",Ui.Icon("close",13,Ui.Ink),()=>Reorder(i,-1));
                foreach(var b in new[]{left,right,remove}){
                    b.Width=b.Height=24;b.Padding=new Thickness(0);b.Background=Ui.Paper;Ui.Polish(b,12);
                }
                remove.HorizontalAlignment=HorizontalAlignment.Right;remove.VerticalAlignment=VerticalAlignment.Top;
                remove.Margin=new Thickness(3);column.Children.Add(remove);
                var order=Ui.Row(left,right);
                order.HorizontalAlignment=HorizontalAlignment.Center;order.VerticalAlignment=VerticalAlignment.Bottom;
                order.Margin=new Thickness(3);
                if(draft.Photos.Count>1)column.Children.Add(order);
                Action reveal=delegate {
                    bool show=column.IsMouseOver || column.IsKeyboardFocusWithin;
                    order.Opacity=remove.Opacity=show?1:0;
                    order.IsHitTestVisible=remove.IsHitTestVisible=show;
                };
                column.MouseEnter+=delegate{reveal();};column.MouseLeave+=delegate{reveal();};
                column.IsKeyboardFocusWithinChanged+=delegate{reveal();};reveal();
                photos.Children.Add(column);
            }
        }
        // The overlay shares our protected window. A Canvas keeps the flyout out of
        // the editor's desired height, including while the mini window grows.
        Grid WithTagFlyout(UIElement page)
        {
            var overlay=new Canvas();
            var root=new Grid();
            root.Children.Add(page);
            root.Children.Add(overlay);
            tagFlyout.Child=options;
            AutomationProperties.SetAutomationId(tagFlyout,"tagFlyout");
            overlay.Children.Add(tagFlyout);
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
                if(tagFlyout.Visibility!=Visibility.Visible || e.Key!=Key.Escape || input.IsComposing())return;
                e.Handled=true;
                CloseTags(true);
            };
            Loaded+=delegate {
                if(host.Shell!=null) {
                    host.Shell.PreviewMouseDown+=OutsideTags;
                    host.Shell.Deactivated+=LeaveWindow;
                }
            };
            Unloaded+=delegate {
                if(host.Shell!=null) {
                    host.Shell.PreviewMouseDown-=OutsideTags;
                    host.Shell.Deactivated-=LeaveWindow;
                }
            };
            tagFlyout.LostKeyboardFocus+=delegate {
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(delegate {
                    if(!tagFlyout.IsKeyboardFocusWithin && !tagButton.IsKeyboardFocusWithin)CloseTags(false);
                }));
            };
            SizeChanged+=delegate {PositionTags();};
            return root;
        }
        void OutsideTags(object sender,MouseButtonEventArgs args)
        {
            if(!tagFlyout.IsMouseOver && !tagButton.IsMouseOver)CloseTags(false);
        }
        void LeaveWindow(object sender,EventArgs args) {CloseTags(false);}
        void PositionTags()
        {
            if(tagFlyout.Visibility!=Visibility.Visible || ActualWidth<3)return;
            double x=tagButton.TranslatePoint(new Point(tagButton.ActualWidth/2,0),this).X;
            tagFlyout.Width=Math.Min(320,ActualWidth-2);
            tagChoices.MaxHeight=mini?Math.Max(28,Math.Min(88,ActualHeight-106)):96;
            tagFlyout.Padding=mini?new Thickness(9,5,9,5):new Thickness(14,10,14,10);
            Canvas.SetLeft(tagFlyout,Math.Max(1,Math.Min(ActualWidth-tagFlyout.Width-1,x-tagFlyout.Width/2)));
            Canvas.SetBottom(tagFlyout,mini?53:108);
        }
        void CloseTags(bool focus)
        {
            if(tagFlyout.Visibility!=Visibility.Visible)return;
            tagFlyout.Visibility=Visibility.Collapsed;
            if(focus)FocusEditor();
        }
        void ToggleTags()
        {
            if(tagFlyout.Visibility==Visibility.Visible) {CloseTags(true);return;}
            if(input==null)BuildTags();
            if(inlineScroll!=null)inlineScroll.Visibility=Visibility.Collapsed;
            tagFlyout.Visibility=Visibility.Visible;
            PositionTags();
            input.Focus();
            input.CaretIndex=input.Text.Length;
        }
        void BuildTags()
        {
            input=new JournalBox{AcceptsReturn=false,TextWrapping=TextWrapping.NoWrap,Height=34,Padding=new Thickness(8,4,8,4),VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
            AutomationProperties.SetAutomationId(input,"captureTag");
            AutomationProperties.SetName(input,"标签名称");
            input.ToolTip="中文、英文、数字或下划线。按回车添加。";
            input.Text=draft.PendingTag??"";
            var row=new DockPanel();
            var apply=Small("applyTag","添加标签","添加",()=>{if(AcceptTag())CloseTags(true);});
            apply.Margin=new Thickness(6,0,0,0);
            DockPanel.SetDock(apply,Dock.Right);
            var field=new Grid();
            field.Children.Add(input);
            var hint=Ui.Label("搜索或创建标签");
            hint.Margin=new Thickness(10,0,0,0);
            hint.VerticalAlignment=VerticalAlignment.Center;
            hint.IsHitTestVisible=false;
            hint.FontSize=13;
            field.Children.Add(hint);
            row.Children.Add(apply);row.Children.Add(field);options.Children.Add(row);
            var choices=new WrapPanel();
            var scroll=new ScrollViewer {Content=choices,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,3,0,0)};
            tagChoices=scroll;
            options.Children.Add(scroll);
            List<string> knownTags;
            try {knownTags=KnownTags();}
            catch {knownTags=new List<string>();host.Notice("暂时无法读取标签候选，仍可手动输入。");}
            Action suggest=delegate {
                choices.Children.Clear();
                hint.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                var prefix=input.Text.Trim().TrimStart('#');
                foreach(string name in knownTags.Where(t=>t.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) &&
                    !selected.Contains(t,StringComparer.OrdinalIgnoreCase)).Take(12)) {
                    choices.Children.Add(Small("tagOption"+choices.Children.Count,"添加 "+name,"#"+name,delegate {
                        input.Text=name;if(AcceptTag())CloseTags(true);
                    }));
                }
                scroll.Visibility=choices.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
            };
            input.TextChanged+=delegate {
                draft.PendingTag=input.Text.Length==0?null:input.Text;
                suggest();Changed();
            };
            input.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Return && Keyboard.Modifiers==ModifierKeys.None && !input.IsComposing()){
                    e.Handled=true;if(AcceptTag())CloseTags(true);
                }
            };
            input.Submit+=Save;
            refreshSuggestions=suggest;
            suggest();
        }
        Action refreshSuggestions;
        bool AcceptTag()
        {
            if(input==null || String.IsNullOrWhiteSpace(input.Text))return true;
            var valid=TagRules.Normalize(new[]{input.Text});
            if(valid.Count!=1){host.Notice("每次添加一个标签，仅用中文、英文、数字或下划线。");input.Focus();return false;}
            selected=TagRules.Normalize(selected.Concat(valid));
            input.Clear();
            draft.Tags=new List<string>(selected);
            RenderTags();
            return true;
        }
        void RenderTags()
        {
            tags.Children.Clear();
            foreach(string name in selected) {
                var b=Small("removeTag"+tags.Children.Count,"移除标签 "+name,"#"+name+"  ×",delegate {
                    selected.Remove(name);
                    draft.Tags=new List<string>(selected);
                    if(refreshSuggestions!=null)refreshSuggestions();
                    RenderTags();Changed();FocusEditor();
                });
                b.Margin=new Thickness(0,6,6,1);b.Background=Ui.Tint;b.Padding=new Thickness(10,4,9,4);Ui.Polish(b,14);
                tags.Children.Add(b);
            }
            tagScroll.Visibility=tags.Children.Count==0?Visibility.Collapsed:Visibility.Visible;
        }
    }
}
