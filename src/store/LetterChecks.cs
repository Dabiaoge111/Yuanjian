#if JOURNAL_TEST
using System;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace Yuanjian {
    internal static partial class StorageChecks {
        static void CheckLetters(string root) {
            var clock=new FixedClock(); // 2024-02-29 UTC
            var fault=new FaultVault();
            var folder=Path.Combine(root,"letters");
            var copy=Path.Combine(root,"copy-letters");
            var plain=Path.Combine(root,"export-letters");
            var archive=Path.Combine(root,"letters.yjb");
            string password=Guid.NewGuid().ToString("N");
            var photo=Fixture(ImageFormat.Png);
            var note=new Draft { Text="普通草稿" };
            var d=new Draft { IsLetter=true, Text="  合成信笺\r\n- 种一盆花\r\n1. 栽树  ", PendingTag="  #未 完", Photos={photo},Tags={"合成标记"} };
            string sealedId,readId;
            using(var db=new JournalStore(folder,clock,fault)) {
                db.PutDraft("capture",note);
                Denied(()=>db.PutDraft("letter",note));
                Denied(()=>db.PutDraft("capture",d));
                Denied(()=>db.Save(d));
                d.Due="2024-02-29";
                Denied(()=>db.Save(d));
                d.Due="2024-03-01";
                d.Written="2024-02-28";
                Denied(()=>db.Save(d));
                d.Written=null;
                d.ParentId=Guid.NewGuid().ToString("N");
                Denied(()=>db.Save(d));
                d.ParentId=null;
                fault.FailAt=2;
                Denied(()=>db.PutDraft("letter",d));
                Assert(db.TestConnection.Scalar("PRAGMA user_version")=="2" && db.LoadDraft("letter")==null);
                db.PutDraft("letter",d);
                Assert(db.TestConnection.Scalar("PRAGMA user_version")=="4");
                Denied(()=>db.Save(new Draft{Text=d.Text,RequestId=d.RequestId}));
                Denied(()=>db.PutDraft("capture",new Draft{Text=d.Text,RequestId=d.RequestId}));
                fault.FailAt=3;
                Denied(()=>db.Save(d));
                Assert(db.Find("","").Count==0 && db.LoadDraft("letter").PendingTag==d.PendingTag);
            }
            using(var db=new JournalStore(folder,clock,fault)) {
                var loaded=db.LoadDraft("letter");
                Assert(loaded.IsLetter && loaded.PendingTag==d.PendingTag && loaded.Due==d.Due && loaded.Photos.Single().Data.SequenceEqual(photo.Data));
                var letter=db.Save(loaded);
                sealedId=letter.Id;
                Assert(letter.IsLetter && letter.Plan.State=="pending" && letter.Plan.Date==d.Due && letter.Tags.SequenceEqual(d.Tags));
                Assert(db.LoadDraft("letter")==null && db.LoadDraft("capture").Text==note.Text);
                Assert(db.Save(d).Id==sealedId && db.Find("合成信笺","").Count==0 && db.Find("","2024").Single().IsLetter);
                d.Due="2024-03-02";
                Denied(()=>db.Save(d));
                d.Due="2024-03-01";
                Denied(()=>db.Save(new Draft{Text=d.Text,RequestId=d.RequestId,Photos={photo}}));
                Denied(()=>db.Save(new Draft{Text="回复",ParentId=sealedId}));
                Denied(()=>db.PutDraft("reply:"+sealedId,new Draft{Text="回信",ParentId=sealedId}));
                Denied(()=>db.SetPrivate(sealedId,true));
                Denied(()=>db.Revise(sealedId,"编辑","全文"));
                Denied(()=>db.SetTags(sealedId,new[]{"覆盖"}));
                Denied(()=>db.Schedule(sealedId,null,null,"cancelled"));
                db.SetStarred(sealedId,true);
                var read=db.Save(new Draft{Text="合成已拆",Due="2024-03-02",IsLetter=true});
                readId=read.Id;
                fault.FailAt=1;
                Denied(()=>db.Schedule(readId,read.Plan.Date,read.Plan.Zone,"read"));
                Assert(db.Get(readId).Plan.State=="pending" && db.Find("合成已拆","").Count==0);
                db.Schedule(readId,read.Plan.Date,read.Plan.Zone,"read");
                Denied(()=>db.Schedule(readId,"2025-01-01","UTC","pending"));
                db.SetPrivate(readId,true);
                db.Revise(readId,"补充","全文");
                db.Save(new Draft{ParentId=readId,Text="回信"});
                Assert(db.Find("合成已拆","").Single().Plan.State=="read" && db.Get(readId).Private);
                note.PendingTag=" #未确认  ";
                db.PutDraft("capture",note);
                db.PutDraft("letter",new Draft{IsLetter=true,Text="尚未寄出",Photos={photo},PendingTag=d.PendingTag});
                db.Backup(archive,password);
                string summary=db.Preview(archive,password);
                Assert(summary.Contains("2 封时光信") && !summary.Contains("合成") && !summary.Contains(photo.Hash) && !summary.Contains("尚未寄出"));
                db.Export(plain,new[]{sealedId});
                var json=File.ReadAllText(Path.Combine(plain,"journal.json"));
                Assert(json.Contains("\"IsLetter\":true") && !json.Contains("尚未寄出") && !json.Contains("未确认"));
                Assert(File.ReadAllText(Path.Combine(plain,sealedId+".md"))==d.Text);
            }
            using(var db=new JournalStore(copy,clock,fault)) {
                fault.FailAt=2;
                Denied(()=>db.Restore(archive,password));
                Assert(db.TestConnection.Scalar("PRAGMA user_version")=="2" && db.Find("","").Count==0);
                db.Restore(archive,password);
                Assert(db.TestConnection.Scalar("PRAGMA user_version")=="4");
            }
            using(var db=new JournalStore(copy,clock)) {
                var e=db.Get(sealedId);
                Assert(e.IsLetter && e.Text==d.Text && e.Plan.Date==d.Due && e.Plan.State=="pending" && e.Starred && e.Tags.SequenceEqual(d.Tags));
                Assert(db.ReadPhoto(sealedId,photo.Id,false).SequenceEqual(photo.Data));
                Assert(db.Find("合成信笺","").Count==0 && db.Get(readId).Plan.State=="read" && db.Get(readId).Revisions.Count==1);
                Assert(db.LoadDraft("capture").PendingTag==note.PendingTag && db.LoadDraft("letter").PendingTag==d.PendingTag);
                Assert(db.LoadDraft("letter").Photos.Single().Data.SequenceEqual(photo.Data));
                db.Remove(sealedId,false);
                Denied(()=>db.Save(d));
                Denied(()=>db.PutDraft("letter",d));
                Assert(db.LoadDraft("letter").Text=="尚未寄出" && db.TestConnection.Scalar("SELECT count(*) FROM photo")=="0");
            }
            Console.WriteLine("PASS P0.4 independent drafts, pending tags, date validation, sealed search, open and reply, exact export, transactional v4 restore, replay protection");
        }
    }
}
#endif
