using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Yuanjian
{
    public sealed partial class LibraryView
    {
        readonly ComboBox tagFilter=new ComboBox{Width=168,VerticalAlignment=VerticalAlignment.Center};
        readonly Button clearTag=new Button{Content="×",Style=Ui.Style("LinkButton"),Padding=new Thickness(4,3,4,3),Margin=new Thickness(2,0,0,0)};
        bool updating;

        FrameworkElement TagBar()
        {
            AutomationProperties.SetAutomationId(tagFilter,"tagFilter");
            AutomationProperties.SetName(tagFilter,"标签筛选");
            AutomationProperties.SetAutomationId(clearTag,"clearTag");
            AutomationProperties.SetName(clearTag,"清除标签筛选");
            clearTag.ToolTip="只清除标签筛选";
            clearTag.Click+=delegate { state.Tag="";Search(); };
            tagFilter.SelectionChanged+=delegate {
                if(updating || tagFilter.SelectedIndex<0)return;
                state.Tag=(string)((ComboBoxItem)tagFilter.SelectedItem).Tag;
                Search();
            };
            var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,8,0)};
            bar.Children.Add(tagFilter);bar.Children.Add(clearTag);
            return bar;
        }

        void UpdateTags(IEnumerable<Entry> snapshot)
        {
            var items=snapshot.ToList();
            var names=items.SelectMany(e=>e.Tags).GroupBy(t=>t,StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.CurrentCulture).ToList();
            updating=true;
            try {
                tagFilter.Items.Clear();
                tagFilter.Items.Add(new ComboBoxItem{Content="全部标签",Tag=""});
                int selected=0;
                foreach(var name in names) {
                    string caption="#"+name.Key+"   "+name.Count();
                    int at=tagFilter.Items.Add(new ComboBoxItem{Content=caption,Tag=name.Key,ToolTip=caption});
                    if(String.Equals(name.Key,state.Tag,StringComparison.OrdinalIgnoreCase))selected=at;
                }
                if(selected==0 && state.Tag.Length>0)
                    selected=tagFilter.Items.Add(new ComboBoxItem{Content="#"+state.Tag+"   0",Tag=state.Tag});
                tagFilter.SelectedIndex=selected;
                tagFilter.ToolTip=selected==0?"按标签筛选，数量按其他条件统计":"#"+state.Tag;
                clearTag.Visibility=selected==0?Visibility.Collapsed:Visibility.Visible;
            } finally {updating=false;}
        }

        static Button TagAction(string caption,string id,Action click)
        {
            var b=Ui.Button(caption,click);
            b.Style=Ui.Style("GhostButton");Ui.Polish(b,14);
            b.Padding=new Thickness(9,4,9,4);
            b.Margin=new Thickness(0,1,6,4);
            AutomationProperties.SetAutomationId(b,id);
            return b;
        }

        WrapPanel EditTags(Entry entry)
        {
            var group=new WrapPanel{Margin=new Thickness(0,0,0,8)};
            var tags=new List<string>(entry.Tags);
            var input=new TextBox{Width=136,Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,4,4)};
            input.ToolTip="每次输入一个标签，支持中文、英文、数字和下划线";
            AutomationProperties.SetAutomationId(input,"detailTag");
            AutomationProperties.SetName(input,"新标签");
            Action redraw=null;
            Func<List<string>,bool> save=next=>{
                try {host.Store.SetTags(entry.Id,next);}
                catch(Exception ex){Diagnostics.Record(ex,"tags");host.Notice("标签未保存，请重试。");return false;}
                tags=next;
                redraw();
                host.Notice("已更新标签，原文保持不变。");
                return true;
            };
            Action submit=delegate {
                var value=TagRules.Normalize(new[]{input.Text});
                if(value.Count!=1) {host.Notice("标签无效，请使用中文、英文、数字或下划线。");input.Focus();return;}
                if(tags.Contains(value[0],StringComparer.OrdinalIgnoreCase)) {host.Notice("已有这个标签。");input.Focus();return;}
                if(save(tags.Concat(value).ToList())) {input.Clear();input.Visibility=Visibility.Collapsed;}
            };
            var add=TagAction("＋ 标签","addDetailTag",delegate {
                if(input.Visibility!=Visibility.Visible) {input.Visibility=Visibility.Visible;input.Focus();}
                else if(input.Text.Length==0)input.Visibility=Visibility.Collapsed;
                else submit();
            });
            input.IsVisibleChanged+=delegate {add.Content=input.IsVisible?"添加":"＋ 标签";};
            input.KeyDown+=(s,e)=>{
                if(e.Key==Key.Enter){e.Handled=true;submit();}
                if(e.Key==Key.Escape){e.Handled=true;input.Visibility=Visibility.Collapsed;add.Focus();}
            };
            input.LostKeyboardFocus+=delegate {
                input.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(delegate {
                    if(!input.IsKeyboardFocusWithin && !add.IsKeyboardFocusWithin)input.Visibility=Visibility.Collapsed;
                }));
            };
            PreviewMouseDown+=delegate {
                if(!input.IsMouseOver && !add.IsMouseOver)input.Visibility=Visibility.Collapsed;
            };
            redraw=delegate {
                group.Children.Clear();
                for(int i=0;i<tags.Count;i++) {
                    string tag=tags[i];
                    var chip=TagAction("#"+tag+"  ×","removeTag"+(i+1),delegate {save(tags.Where(t=>t!=tag).ToList());});
                    chip.ToolTip="移除标签 #"+tag+"，保留原文";
                    chip.MaxWidth=230;chip.Background=Ui.Tint;
                    group.Children.Add(chip);
                }
                group.Children.Add(input);group.Children.Add(add);
            };
            redraw();
            return group;
        }
    }
}
