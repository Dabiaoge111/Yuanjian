#if REVISIT_TEST
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace Yuanjian {
    internal static partial class RevisitChecks {
        sealed class Fixture : IHost, IClock, ILetterHost {
            public IJournal Store {get;set;}
            public IClock Clock {get{return this;}}
            public string Zone {get{return "UTC";}}
            public int DayOffset;
            public DateTimeOffset Now {get{return new DateTimeOffset(2026,5,2,0,0,0,TimeSpan.Zero).AddDays(DayOffset);}}
            public Window Shell {get{return null;}}
            public void Capture(){}
            public void Library(){}
            public string OpenId;
            public string EnvelopeId;
            public void WriteLetter(){}
            public void OpenLetter(string id){EnvelopeId=id;}
            public void Detail(string id){OpenId=id;}
            public void Inbox(){}
            public void Settings(){}
            public void HideToTray(){}
            public void Saved(string id){}
            public void Notice(string text){}
        }
        static IEnumerable<DependencyObject> Walk(DependencyObject root) {
            yield return root;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var node in Walk(VisualTreeHelper.GetChild(root,i)))yield return node;
        }
        static T Part<T>(FrameworkElement root,string id) where T:FrameworkElement {
            root.Measure(new Size(560,320));root.Arrange(new Rect(0,0,560,320));root.UpdateLayout();
            return Walk(root).OfType<T>().First(x=>AutomationProperties.GetAutomationId(x)==id);
        }
        static void Click(FrameworkElement root,string id) {
            Part<Button>(root,id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static void CheckLibraryFind(Fixture app) {
            var state=new LibraryState();
            var list=new LibraryView(app,null,state);
            var nav=new Button();
            var frame=new DockPanel();
            frame.Children.Add(nav);
            frame.Children.Add(list);
            // A logical window only. No Show, native input or desktop focus.
            var shell=new Window { Content=frame };
            try {
                list.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                var find=ApplicationCommands.Find;
                Check("library Ctrl+F from sibling navigation",!state.SearchOpen &&
                    find.InputGestures.OfType<KeyGesture>().Any(g=>g.Key==Key.F && g.Modifiers==ModifierKeys.Control) &&
                    find.CanExecute(null,nav));
                find.Execute(null,nav);
                Check("Find opens search",state.SearchOpen);
                Click(list,"searchToggle");
                Check("search toggle collapses",!state.SearchOpen);
                list.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                Check("Find released on leaving library",!find.CanExecute(null,nav));
            } finally { shell.Content=null; shell.Close(); }
        }
        static Photo Sample() {
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2,1,96,96,PixelFormats.Bgr24,null,new byte[]{210,230,250,180,80,10},6)));
            using(var image=new MemoryStream()){png.Save(image);return PhotoCodec.Import(image.ToArray());}
        }
        static void MediaAndRandomChecks() {
            Ui.StyleApp(new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown });
            var scope=Guid.NewGuid().ToString("N");
            Environment.SetEnvironmentVariable("YUANJIAN_TEST_ID",scope);
            var root=Path.Combine(Path.GetTempPath(),"Yuanjian-Test-"+scope);
            var app=new Fixture();
            using(var store=new JournalStore(Path.Combine(root,"Personal"),app)) {
                app.Store=store;
                int total;
                store.Save(new Draft {Text="今天"});
                store.Save(new Draft {Text="同月",Written="2026-05-01",Precision="month"});
                store.Save(new Draft {Text="同年",Written="2026-01-01",Precision="year"});
                Check("uncertain month/year excluded",Revisit.Draw(store,app,out total)==null && total==0);
                var inbox=new InboxView(app);
                Click(inbox,"openRandom");
                Check("random empty",Part<TextBlock>(inbox,"randomEmpty").Text=="等有了过去的记录，再来翻一页");
                var photo=store.Save(new Draft{Written="2024-02-29",Tags=new List<string>{"原笺"},Photos=new List<Photo>{Sample(),Sample()}});
                var month=store.Save(new Draft{Text="上个月 #原笺",Written="2026-04-01",Precision="month"});
                var year=store.Save(new Draft{Text="去年 #散步",Written="2025-01-01",Precision="year"});
                Check("month precision",Revisit.Interval(month,app)=="2026-04 写下");
                string previous="";
                for(int batch=0;batch<4;batch++){
                    var drawn=new HashSet<string>();
                    for(int i=0;i<3;i++) {
                        var drawnEntry=Revisit.Draw(store,app,out total);
                        if(total!=3 || !drawn.Add(drawnEntry.Id) || previous==drawnEntry.Id)throw new Exception("round failed");
                        previous=drawnEntry.Id;
                    }
                }
                Check("4 complete rounds without consecutive repeat",true);
                store.SetPrivate(year.Id,true);store.SetNoRandom(month.Id,true);
                Check("private and opted-out removed",Revisit.Draw(store,app,out total).Id==photo.Id && total==1);
                var trigger=Part<Button>(inbox,"openRandom");Click(inbox,"openRandom");
                Check("single image entry",Part<Button>(inbox,"openRandom")==trigger && Part<Button>(inbox,"detailPhoto1")!=null);
                Click(inbox,"randomBack");
                Check("inline collapse retains queue",Part<Button>(inbox,"openRandom")==trigger && !Walk(inbox).OfType<TextBlock>().Any(x=>AutomationProperties.GetAutomationId(x)=="randomDate"));
                Click(inbox,"openRandom");
                Click(inbox,"randomStar");Click(inbox,"randomDetail");
                Check("random star and detail",store.Get(photo.Id).Starred && app.OpenId==photo.Id);
                Click(inbox,"randomReply");
                Part<TextBox>(inbox,"replyEditor").Text="合成回复";
                Click(inbox,"sendReply");
                Check("random reply linked",store.Get(app.OpenId).ParentId==photo.Id);
                var detail=new LibraryView(app,photo.Id);
                Click(detail,"detailPhoto1");Click(detail,"nextPhoto");
                Check("photo switch",Part<TextBlock>(detail,"photoNumber").Text=="2 / 2");
                Click(detail,"closePhoto");
                Click(detail,"addDetailTag");
                Part<TextBox>(detail,"detailTag").Text="春天";
                Click(detail,"addDetailTag");Click(detail,"removeTag1");
                Check("tag changes retained",store.Get(photo.Id).Tags.SequenceEqual(new[]{"春天"}));
                CheckLibraryFind(app);
                var state=new LibraryState();
                var list=new LibraryView(app,null,state);
                var selector=Part<ComboBox>(list,"tagFilter");
                selector.SelectedItem=selector.Items.Cast<ComboBoxItem>().Single(x=>(string)x.Tag=="春天");
                Click(list,"filterStarred");Click(list,"calendarToggle");
                Check("star + tag + calendar keep search compact",!state.SearchOpen);
                var totalLabel=Part<TextBlock>(list,"resultCount");
                var searchButton=Part<Button>(list,"searchToggle");
                Check("narrow toolbar: count and filters fit",totalLabel.ActualWidth>=18 &&
                    totalLabel.TranslatePoint(new Point(totalLabel.ActualWidth,0),list).X<=
                    searchButton.TranslatePoint(new Point(),list).X);
                Part<ComboBox>(list,"calMonth").SelectedIndex=7;
                var cell=Part<Button>(list,"calDay-2026-08-31");
                Check("narrow six-week calendar",cell.ActualWidth>=25 && cell.ActualHeight>=35);
                Part<TextBox>(list,"datePrefix").Text="2024-02-29";
                Click(list,"search");
                Check("tag star leap day",state.Tag=="春天" && Part<TextBlock>(list,"resultCount").Text=="1 条");
                Click(list,"clearTag");
                Check("only tag cleared",state.Tag=="" && state.StarredOnly && state.Date=="2024-02-29");
                store.Remove(photo.Id,false);
                Check("deleted target removed",Revisit.Draw(store,app,out total)==null && total==0);
            }
            using(var store=new JournalStore(Path.Combine(root,"P0-Demo"),app)) {
                app.Store=store;
                CheckPreviewAndLetters(app);
            }
        }
    }
}
#endif
