#if CAPTURE_CHECKS
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Yuanjian
{
    // Standalone UI unit checks. Uses unattached WPF controls and synthetic data only.
    internal sealed class CaptureChecks : IHost, IJournal, IClock, ILetterHost
    {
        private Draft pending;
        private Draft letterPending, saved;
        private bool requestedLetter;
        private bool fail;
        private bool failDraft;
        private string notice;
        private string request;
        private int writes, saves;
        public DateTimeOffset Now { get { return new DateTimeOffset(2026,12,18,18,30,0,TimeSpan.Zero); } }
        public string Zone { get { return "UTC"; } }
        public IClock Clock { get { return this; } }
        public IJournal Store { get { return this; } }
        public Window Shell { get { return null; } }
        public void Capture() { requestedLetter=false; }
        public void WriteLetter() { requestedLetter=true; }
        public void OpenLetter(string id) { throw new NotSupportedException(); }
        public void Library() { throw new NotSupportedException(); }
        public void Detail(string id) { throw new NotSupportedException(); }
        public void Inbox() { throw new NotSupportedException(); }
        public void Settings() { throw new NotSupportedException(); }
        public void HideToTray() { throw new NotSupportedException(); }
        public void Saved(string id) { saves++; }
        public void Notice(string t) { notice=t; }
        public void Dispose() { }
        public Draft LoadDraft(string key) { return key=="letter"?letterPending:pending; }
        public void PutDraft(string key, Draft data) {
            if (failDraft) throw new IOException("Synthetic draft failure");
            if(key=="letter")letterPending=data;else pending=data;
        }
        public Entry Save(Draft d)
        {
            writes++;
            request = d.RequestId;
            if (fail) throw new IOException();
            saved=d;
            if(d.IsLetter)letterPending=null;else pending=null;
            return new Entry { Id = "test" };
        }
        public List<Entry> Find(string q,string date) {return new List<Entry>{new Entry{Tags=new List<string>{"原笺","日常"}},new Entry{Private=true,Tags=new List<string>{"原稿"}},new Entry{IsLetter=true,Plan=new Plan{State="pending"},Tags=new List<string>{"原信"}}};}
        public Entry Get(string id) { throw new NotSupportedException(); }
        public void EditBody(string id,string expectedHash,string text) {throw new NotSupportedException();}
        public void Revise(string id,string t,string r) { throw new NotSupportedException(); }
        public void SetPrivate(string id,bool value) { throw new NotSupportedException(); }
        public void SetStarred(string id,bool value) { throw new NotSupportedException(); }
        public void SetTags(string id,IEnumerable<string> tags) { throw new NotSupportedException(); }
        public void SetNoRandom(string id,bool value) { throw new NotSupportedException(); }
        public byte[] ReadPhoto(string id,string photo,bool thumb) { throw new NotSupportedException(); }
        public void Remove(string id,bool all) { throw new NotSupportedException(); }
        public void Schedule(string id,string date,string zone,string state) { throw new NotSupportedException(); }
        public void Export(string folder,string[] ids) { throw new NotSupportedException(); }
        public void Backup(string file,string pwd) { throw new NotSupportedException(); }
        public string Preview(string file,string pwd) { throw new NotSupportedException(); }
        public void Restore(string file,string pwd) { throw new NotSupportedException(); }

        private static T Locate<T>(DependencyObject parent,string id) where T : UIElement
        {
            if (parent is T && AutomationProperties.GetAutomationId(parent)==id) return (T)parent;
            for (int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++) {
                var found=Locate<T>(VisualTreeHelper.GetChild(parent,i),id);
                if(found!=null) return found;
            }
            return null;
        }

        private static void Check(bool value,string label)
        {
            if (!value) throw new Exception(label);
            Console.WriteLine("PASS "+label);
        }

        static void HomeLayout() {
            foreach(double scale in new[]{1.0,1.25,1.5,2.0}) {
                var view=new CaptureView(new CaptureChecks()) {UseLayoutRounding=true,FontFamily=Ui.BodyFace};
                VisualTreeHelper.SetRootDpi(view,new DpiScale(scale,scale));
                foreach(var size in new[]{new Size(828,556),new Size(576,384)}) {
                    Action layout=()=>{view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();};
                    layout();
                    var box=Locate<JournalBox>(view,"editor");
                    var bar=Locate<Border>(view,"captureTools");
                    var date=Locate<TextBlock>(view,"todayStamp");
                    var save=Locate<Button>(view,"save");
                    box.Text="";layout();
                    var top=bar.TranslatePoint(new Point(),view);
                    Check(!save.IsEnabled && bar.ActualHeight>=52 && bar.ActualHeight<=56.9 &&
                        Math.Abs(top.X*2+bar.ActualWidth-view.ActualWidth)<2 &&
                        Math.Abs(size.Height-top.Y-bar.ActualHeight-36)<2 &&
                        Math.Abs(date.TranslatePoint(new Point(),view).X-box.TranslatePoint(new Point(),view).X)<2,
                        "home alignment "+scale+" "+size.Width);
                    foreach(var id in new[]{"addPhoto","addTag","writeLetter","save"}) {
                        var b=Locate<Button>(view,id);
                        Check(b.ActualWidth>=35.9 && b.ActualHeight>=35.9,"target "+id+" "+scale);
                    }
                    box.Text=String.Join("\r\n",System.Linq.Enumerable.Repeat("长段落测试",50));layout();
                    box.ScrollToEnd();layout();
                    Check(save.IsEnabled && box.ViewportHeight>60 && box.ExtentHeight>box.ViewportHeight &&
                        box.TranslatePoint(new Point(0,box.ActualHeight),view).Y<=top.Y+1 &&
                        box.GetRectFromCharacterIndex(box.Text.Length).Bottom<=box.ActualHeight+1,
                        "home scroll to last line "+scale+" "+size.Width);
                }
            }
        }
        [STAThread]
        public static void Main()
        {
            Ui.StyleApp(new Application());
            HomeLayout();
            var fake = new CaptureChecks();
            var view = new CaptureView(fake);
            var size = new Size(530,340);
            view.Measure(size);
            view.Arrange(new Rect(size));
            var editor = Locate<JournalBox>(view,"editor");
            var submit = Locate<Button>(view,"save");
            Check(!submit.IsEnabled,"empty");
            editor.Text="  \r\n";
            Check(!submit.IsEnabled,"whitespace");
            string text = "  合成原文\r\n\r\ndemo ☕  ";
            editor.Text=text;
            view.Flush();
            Check(fake.pending.Text==text && fake.pending.Due==null,"ordinary draft no schedule");
            fake.pending.Due="2026-12-25";fake.pending.Written="2020-03-01";fake.pending.Precision="month";
            var legacy=new CaptureView(fake);
            legacy.Measure(size);legacy.Arrange(new Rect(size));
            Check(Locate<Button>(legacy,"save").Background==Ui.Tint,"restored save active fill");
            Check(Locate<JournalBox>(legacy,"editor").Text==text && Locate<Button>(legacy,"dateSummary")!=null,"legacy draft and schedule");
            Locate<Button>(legacy,"dateSummary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Locate<Button>(legacy,"plan30").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));legacy.Flush();
            Check(fake.pending.Due=="2027-01-17" && fake.pending.Precision=="month","legacy schedule edit");
            Locate<Button>(legacy,"clearSchedule").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));legacy.Flush();
            Check(fake.pending.Due==null,"legacy schedule cancel");
            fake.pending.Written=null;fake.pending.Precision=null;
            view=new CaptureView(fake);view.Measure(size);view.Arrange(new Rect(size));
            editor=Locate<JournalBox>(view,"editor");
            submit=Locate<Button>(view,"save");
            fake.fail=true;
            submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(fake.saves==0 && !view.Finished && editor.Text==text,"failure");
            string request=fake.request;
            fake.fail=false;
            submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.Flush();
            Check(fake.request==request && fake.saves==1 && fake.writes==2 && fake.pending==null,"idempotent retry");
            view = new CaptureView(fake);
            view.Measure(size);
            view.Arrange(new Rect(size));
            Locate<JournalBox>(view,"editor").Text=text;
            fake.failDraft=true;bool caught=false;
            try {view.Flush();}catch(IOException){caught=true;}
            Check(caught && Locate<JournalBox>(view,"editor").Text==text,"draft failure retains body");
            fake.failDraft=false;view.Flush();
            Check(fake.pending.Text==text,"draft retry");
            MediaTests();
            ListTests();
            LetterTests();
            IndigoChecks();
        }

        static void IndigoChecks()
        {
            var view=new CaptureView(new CaptureChecks());
            Action<double,double> arrange=delegate(double width,double height) {
                var size=new Size(width,height);
                view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();
            };
            Action<string> click=id=>Locate<Button>(view,id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            arrange(560,344);
            var editor=Locate<JournalBox>(view,"editor");
            editor.Text="合成记录\r\n第二行";
            Check(Locate<Button>(view,"captureMore")==null && Locate<CheckBox>(view,"backfill")==null,"no more or backfill");
            Check(editor.ContextMenu!=null && editor.ContextMenu.Items.Count>1,"discard in context menu");
            editor.Select(1,2);view.SetMini(true);arrange(368,165);
            Check(editor.SelectionLength==2 && Locate<Button>(view,"writeLetter").ActualWidth>0,"mini selection and letter");
            editor.Text=new string('笺',1800)+"\r\n末行";
            arrange(368,165);editor.ScrollToEnd();arrange(368,165);
            Rect end=editor.GetRectFromCharacterIndex(editor.Text.Length);
            Check(editor.ExtentHeight>editor.ViewportHeight && end.Bottom<=editor.ActualHeight+1,"mini long last line");
        }

        static void ListTests()
        {
            var box=new JournalBox();
            box.Measure(new Size(320,100));box.Arrange(new Rect(0,0,320,100));
            Func<string,bool,string> enter=delegate(string value,bool shift) {
                box.Text=value;box.CaretIndex=value.Length;
                return box.ContinueList(shift)?box.Text:null;
            };
            Check(enter("- 第一条",false)=="- 第一条\r\n- " && enter("  * 子项",false)=="  * 子项\r\n  * ","plain unordered lists");
            Check(enter("09.  第九",false)=="09.  第九\r\n10.  " && enter("3、项目",false)=="3、项目\r\n4、","ordered lists and Chinese punctuation");
            Check(enter("1. 项\r\n2. ",false)=="1. 项\r\n" && enter("- ",false)=="","empty list marker ends sequence");
            Check(enter("- 事项",true)=="- 事项\r\n","soft return without marker");
            Check(enter("普通 - 文字",false)==null && enter("3.14",false)==null && enter("-20",false)==null,"prose, decimals and negative numbers remain ordinary");
            box.Text="引言\r\n- 甲乙";box.CaretIndex=box.Text.Length-1;
            Check(box.ContinueList(false)&&box.Text=="引言\r\n- 甲\r\n- 乙"&&box.CaretIndex==box.Text.Length-1,"split item and insert at caret");
            box.Select(2,3);
            Check(!box.ContinueList(false),"no marker insertion over a selection");
            box.AcceptsReturn=false;
            Check(enter("- 标签",false)==null,"single-line input does not create a list");
        }

        static void PointerDown(UIElement target) {
            var e=new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left)
                {RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent};
            target.RaiseEvent(e);
            Check(!e.Handled,"calendar leaves click available");
        }
        static void LetterTests() {
            var fake=new CaptureChecks();
            var ordinary=new CaptureView(fake);
            var size=new Size(550,340);
            ordinary.Measure(size);ordinary.Arrange(new Rect(size));
            Locate<Button>(ordinary,"writeLetter").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(fake.requestedLetter,"letter shortcut");
            foreach(double scale in new[]{1.25,1.5,1.0,2.0}) {
                var view=new CaptureView(fake,true);
                VisualTreeHelper.SetRootDpi(view,new DpiScale(scale,scale));
                Action layout=()=>{view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();};
                layout();
                var date=Locate<Button>(view,"dateSummary");
                var send=Locate<Button>(view,"save");
                Check(date.Parent==send.Parent && Math.Abs(date.ActualWidth-42)<1 && date.ActualWidth==Locate<Button>(view,"addPhoto").ActualWidth && date.ToolTip.ToString().Contains(scale==1.25?"2027":"25 日 开启") && send.TranslatePoint(new Point(send.ActualWidth,0),view).X<=551,"letter date in toolbar "+scale);
                var opening=Locate<Button>(view,"letterOpeningDate");
                var title=Locate<TextBlock>(view,"letterHeading");
                Check(opening.Content.ToString()==date.ToolTip.ToString() && opening.TranslatePoint(new Point(),view).X>
                    title.TranslatePoint(new Point(),view).X+title.DesiredSize.Width &&
                    opening.TranslatePoint(new Point(opening.ActualWidth,0),view).X<=551 &&
                    Math.Abs(title.TranslatePoint(new Point(0,title.ActualHeight/2),view).Y-
                    opening.TranslatePoint(new Point(0,opening.ActualHeight/2),view).Y)<2,"opening date right aligned "+scale);
                Check(AutomationProperties.GetName(Locate<JournalBox>(view,"editor"))=="想对未来的自己说点什么？","letter prompt");
                opening.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                layout();Locate<Button>(view,"planCustom").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));layout();
                var save=Locate<Button>(view,"save");
                var editor=Locate<JournalBox>(view,"editor");
                Check(editor.FontSize==Ui.BodySize && TextBlock.GetLineHeight(editor)==36 && save.ActualHeight==38 && Locate<Border>(view,"captureTools").ActualHeight==56,"shared letter styles "+scale);
                Check(editor.ActualHeight>28 && save.TranslatePoint(new Point(0,save.ActualHeight),view).Y<=341,"inline calendar and toolbar "+scale);
                var picker=Locate<DateStrip>(view,"dateStrip");
                var confirmed=picker.Value;
                PointerDown(Locate<Button>(view,"nextMonth"));
                Check(picker.CalendarVisible,"month navigation stays open");
                PointerDown(picker);
                Check(!picker.Editing && picker.Value==confirmed,"side whitespace cancels calendar");
                picker.Open();PointerDown(opening);
                Check(picker.Editing,"heading date click is inside");
                opening.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!picker.Editing && picker.Value==confirmed,"heading date toggle");
                date.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));PointerDown(date);
                Check(picker.Editing,"calendar trigger is excluded");
                PointerDown(editor);
                Check(!picker.Editing && picker.Value==confirmed,"editor closes quick dates");
                picker.Open();PointerDown(Locate<Button>(view,"addTag"));
                Check(!picker.Editing && picker.Value==confirmed,"toolbar closes quick dates");
                picker.Open();
                Locate<Button>(view,"plan7").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                layout();
                Check(date.ToolTip.ToString().Contains("25 日 开启") && date.ToolTip.ToString()==AutomationProperties.GetName(date) && Math.Abs(date.ActualWidth-42)<1,"calendar tooltip after choice "+scale);
                editor.Text="合成测试";view.Flush();Check(fake.letterPending.Due=="2026-12-25","letter due "+scale);
                Check((string)opening.Content=="2026 年 12 月 25 日 开启" && fake.notice=="草稿已保存到本机","letter date synced and clean status "+scale);
            }
        }

        static void MediaTests()
        {
            var root=Path.Combine(Path.GetTempPath(),"Yuanjian-B-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var exe=Path.Combine(root,"原笺 Demo.exe");
            var moved=Path.Combine(root,"new location.exe");
            Check(!LoginStart.Enabled(root,exe,true),"login startup initially off");
            LoginStart.Set(root,exe,true,true);LoginStart.Set(root,exe,true,true);
            Check(LoginStart.Enabled(root,exe,true) && File.ReadAllText(Path.Combine(root,"login-start.txt"))=="\""+exe+"\" --silent","one quoted silent startup command");
            LoginStart.Set(root,moved,true,true);
            LoginStart.RemoveIfOwned(root,exe,true);
            Check(!LoginStart.Enabled(root,exe,true) && LoginStart.Enabled(root,moved,true),"moved executable and old uninstall");
            LoginStart.RemoveIfOwned(root,moved,true);
            Check(!LoginStart.Enabled(root,moved,true),"remove owned startup command");
            var fake=new CaptureChecks();
            var view=new CaptureView(fake);
            var size=new Size(440,320);
            view.SetMini(true);
            Action arrange=delegate {view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();};
            arrange();
            var bitmap=System.Windows.Media.Imaging.BitmapSource.Create(2,1,96,96,PixelFormats.Bgra32,null,new byte[]{1,2,3,255,4,5,6,255},8);
            view.Receive(new DataObject(DataFormats.Bitmap,bitmap));
            arrange();
            var save=Locate<Button>(view,"save");
            Check(fake.pending.Photos.Count==1 && save.IsEnabled && fake.pending.Text=="","in-memory bitmap paste enables photo-only capture");
            string first=fake.pending.Photos[0].Id;
            var imageFile=Path.Combine(root,"合成图片.png");
            File.WriteAllBytes(imageFile,fake.pending.Photos[0].Data);
            var invalid=Path.Combine(root,"invalid.png");
            File.WriteAllBytes(invalid,new byte[]{137,80,78,71,0,0,0,0});
            view.Receive(new DataObject(DataFormats.FileDrop,new[]{invalid,imageFile,Path.Combine(root,"missing.jpg")}));
            arrange();
            Check(fake.pending.Photos.Count==2 && Locate<Image>(view,"photo2")!=null,"partial image import retains valid selection");
            Action<string> click=id=>Locate<Button>(view,id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            click("photoLeft2");arrange();
            Check(fake.pending.Photos[1].Id==first,"photo reorder persists");
            click("photoRemove1");arrange();
            Check(fake.pending.Photos.Count==1 && fake.pending.Photos[0].Id==first,"photo remove persists");
            click("addTag");arrange();
            var field=Locate<JournalBox>(view,"captureTag");
            field.Text="半个";click("addTag");view.Flush();arrange();
            Check(Locate<Border>(view,"tagFlyout").Visibility==Visibility.Collapsed && fake.pending.PendingTag=="半个" && fake.pending.Tags.Count==0,"unconfirmed tag remains separate");
            click("addTag");arrange();
            Check(field.Text=="半个","resume partial tag input");
            field.Text="原";arrange();
            Check(Locate<Button>(view,"tagOption1")==null,"private and sealed tags are not suggested");
            click("tagOption0");
            Check(Locate<Border>(view,"tagFlyout").Visibility==Visibility.Collapsed,"suggestion closes flyout");
            click("addTag");arrange();
            field.Text="现场";click("applyTag");view.Flush();
            Check(Locate<Border>(view,"tagFlyout").Visibility==Visibility.Collapsed && fake.pending.PendingTag==null,"confirmed tag clears input and closes flyout");
            Check(fake.pending.Tags.Count==2 && fake.pending.Tags[0]=="原笺" && fake.pending.Tags[1]=="现场","space suggestion and manual tag");
            view=new CaptureView(fake);arrange();
            Check(Locate<Image>(view,"photo1")!=null && Locate<Button>(view,"removeTag1")!=null,"restore photo and tags");
            fake.fail=true;
            click("save");
            Check(!view.Finished && fake.pending.Photos.Count==1 && fake.pending.Tags.Count==2,"photo and tags retained on commit failure");
            fake.fail=false;
            click("save");click("save");
            Check(view.Finished && fake.saves==1,"photo-only retry once");
            view=new CaptureView(fake);arrange();
            for(int i=0;i<10;i++)view.Receive(new DataObject(DataFormats.Bitmap,bitmap));
            Check(fake.pending.Photos.Count==9,"maximum nine photos");
            Locate<JournalBox>(view,"editor").Text=" 原文 #原笺 ";
            view.Flush();
            Check(fake.pending.Text==" 原文 #原笺 " && fake.pending.Photos.Count==9,"text and nine photos");
            view=new CaptureView(fake);view.SetMini(true);
            size=new Size(430,140);arrange();
            var textBox=Locate<JournalBox>(view,"editor");
            var firstImage=Locate<Image>(view,"photo1");
            Check(textBox.ActualHeight>=30,"restored mini before growth reserves one line");
            size=new Size(430,256);arrange();
            Check(textBox.ActualHeight>=50 && firstImage.ActualHeight>=55,"restored mini after growth");
            arrange();
            var tagsButton=Locate<Button>(view,"addTag");
            Check(tagsButton.ActualWidth>=30 && tagsButton.TranslatePoint(new Point(tagsButton.ActualWidth,0),view).X<=Locate<Button>(view,"save").TranslatePoint(new Point(),view).X,"mini media controls fit alongside custom date");
        }
    }
}
#endif
