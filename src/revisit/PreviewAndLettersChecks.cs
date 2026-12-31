#if REVISIT_TEST
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Yuanjian {
    internal static partial class RevisitChecks {
        static void CheckPreviewAndLetters(Fixture app) {
            var store=app.Store;
            var letter=store.Save(new Draft { IsLetter=true,Text="隐藏样本",Due="2026-05-04",Zone="UTC",
                Photos=new List<Photo>{Sample()},Tags=new List<string>{"隐藏标签"} });
            app.DayOffset=1;
            int count;
            Check("sealed letter excluded from random",!Revisit.Eligible(letter,app) && Revisit.Draw(store,app,out count)==null);
            var list=new LibraryView(app,null);
            var selector=Part<ComboBox>(list,"tagFilter");
            Check("library excludes sealed letters and tags",
                selector.Items.Count==1 && Part<TextBlock>(list,"resultCount").Text=="0 条" &&
                !Walk(list).Any(t=>AutomationProperties.GetAutomationId(t)=="entryOpen"));
            Check("no empty day group for letter",!Walk(list).Any(t=>AutomationProperties.GetAutomationId(t)=="dayGroup"));
            var direct=new LibraryView(app,letter.Id);
            Part<Button>(direct,"entryOpen");
            Check("no original in sealed detail",!Walk(direct).OfType<TextBox>().Any());
            Part<TextBox>(list,"keyword").Text="隐藏";
            Click(list,"search");
            Check("no keyword match before opening",Part<TextBlock>(list,"resultCount").Text=="0 条");
            var mailbox=new InboxView(app);
            app.EnvelopeId=null;
            Click(mailbox,"earlyLetter");
            Check("early opening routed without unsealing",app.EnvelopeId==letter.Id &&
                LetterRules.Sealed(store.Get(letter.Id)) && !Walk(mailbox).OfType<TextBlock>().Any(t=>t.Text.Contains("隐藏")));
            app.DayOffset=2;
            Check("due letters wait for opening",Revisit.Due(store,app).Single().Id==letter.Id && !Revisit.Eligible(letter,app));
            app.EnvelopeId=null;
            Click(new InboxView(app),"dueLetter");
            Check("due opening routed without unsealing",app.EnvelopeId==letter.Id && LetterRules.Sealed(store.Get(letter.Id)));
            store.Schedule(letter.Id,null,null,"read");
            Check("opened letters stay in mailbox",Part<TextBlock>(new LibraryView(app,null),"resultCount").Text=="0 条");
            var opened=new LibraryView(app,letter.Id);
            Check("opened letter readable, no plan editing",Part<TextBox>(opened,"original").Text=="隐藏样本"
                && !Walk(opened).OfType<DatePicker>().Any());
            Check("opened letter eligible",Revisit.Eligible(store.Get(letter.Id),app));
            const string original="阅读计划\r\n- 第一项\r\n* 第二项\r\n3. 第三项\r\n4. 第四项";
            var note=store.Save(new Draft{Text=original});
            var state=new LibraryState { Date="2026-05-04" };
            list=new LibraryView(app,null,state);
            var preview=Part<TextBlock>(list,"entryPreview");
            Check("visible line breaks and list markers",preview.Text.Contains("•") && preview.Text.Contains("\n"));
            Check("collapsed three lines",Math.Abs(preview.ActualHeight-84)<=2 && Part<Button>(list,"togglePreview").Visibility==Visibility.Visible);
            Click(list,"togglePreview");
            Check("expanded all five lines in place",Part<TextBlock>(list,"entryPreview").ActualHeight>=139 && state.Expanded.Contains(note.Id));
            Click(list,"entryOpen");
            list=new LibraryView(app,null,state);
            Check("retain expansion on return",Part<TextBlock>(list,"entryPreview").ActualHeight>=139 && state.Date=="2026-05-04");
            Click(list,"togglePreview");
            Check("collapse back to three lines",Math.Abs(Part<TextBlock>(list,"entryPreview").ActualHeight-84)<=2);
            var detail=new LibraryView(app,note.Id);
            var reader=Part<TextBox>(detail,"original");
            Check("list typography in detail",reader.Text.Contains("•"));
            Click(detail,"literalText");
            Check("original text available verbatim",reader.Text==original && store.Get(note.Id).Text==original);
            var shortRow=new EntryPreview("a\nb\nc","",false);
            shortRow.Measure(new Size(120,400));
            Check("no expand link for exactly three lines",shortRow.Toggle.Visibility==Visibility.Collapsed);
            var wrapped=new EntryPreview(new string('风',45),"",false);
            wrapped.Measure(new Size(100,400));
            Check("wrapped lines can expand",wrapped.Toggle.Visibility==Visibility.Visible);
            wrapped.Measure(new Size(900,400));
            Check("wider window removes unnecessary link",wrapped.Toggle.Visibility==Visibility.Collapsed);
            foreach(var scale in new[]{1.0,1.25,1.5,2.0}) {
                var row=new EntryPreview("第一行\r\n第二行\r\n第三行\r\n第四行\r\n第五行","",false) {
                    UseLayoutRounding=true
                };
                VisualTreeHelper.SetRootDpi(row,new DpiScale(scale,scale));
                row.Measure(new Size(125,400));
                row.Arrange(new Rect(0,0,125,row.DesiredSize.Height));
                row.UpdateLayout();
                // Height alone cannot detect WPF trimming a rounded line at fractional DPI.
                var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)(125*scale),(int)(84*scale),
                    96*scale,96*scale,PixelFormats.Pbgra32);
                bitmap.Render(row);
                int stride=bitmap.PixelWidth*4;
                var pixels=new byte[stride*bitmap.PixelHeight];
                bitmap.CopyPixels(pixels,stride,0);
                int ink=0;
                for(int i=stride*(int)(60*scale)+3;i<pixels.Length;i+=4)if(pixels[i]>100)ink++;
                Check("third preview line has visible text at "+scale,ink>20);
                Check("three full lines at "+scale,Math.Abs(((TextBlock)row.Child).ActualHeight-84)<=2);
            }
            var hit=new EntryPreview("一\n二\n三\n四","四",false);
            hit.Measure(new Size(500,400));
            Func<string> runs=()=>String.Concat(((TextBlock)hit.Child).Inlines.OfType<Run>().Select(r=>r.Text));
            Check("search excerpt for late line",hit.Toggle.Visibility==Visibility.Visible && runs()=="…四");
            hit.SetExpanded(true);
            hit.Measure(new Size(500,400));
            Check("expanded match includes prefix",runs().Replace("\r\n","\n")=="一\n二\n三\n四");
            var shelf=new MonthShelf(app,delegate {});
            shelf.Update(new DateTime(2027,1,1),"",new[]{"2027-01-01"});
            var first=Part<Button>(shelf,"calDay-2027-01-01");
            Check("New Year label and marker coexist",Walk(first).OfType<TextBlock>().Any(t=>t.Text=="元旦") &&
                Walk(first).Any(t=>AutomationProperties.GetAutomationId(t)=="calDot"));
            app.EnvelopeId=null;
            Click(new InboxView(app),"readLetter");
            Check("read mailbox routes to letter",app.EnvelopeId==letter.Id);
            Click(opened,"startReply");
            Part<TextBox>(opened,"replyEditor").Text="合成回信";
            Click(opened,"sendReply");
            var reply=store.Get(app.OpenId);
            Check("letter reply preserves original",reply.ParentId==letter.Id && reply.Text=="合成回信" &&
                store.Get(letter.Id).Text=="隐藏样本");
            Click(new LibraryView(app,reply.Id),"parentEntry");
            Check("letter reply links back to letter",app.OpenId==letter.Id);
        }
    }
}
#endif
