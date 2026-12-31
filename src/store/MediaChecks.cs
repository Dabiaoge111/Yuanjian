#if JOURNAL_TEST
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace Yuanjian {
    internal static partial class StorageChecks {
        sealed class FixedClock : IClock {
            public DateTimeOffset Now {get{return new DateTimeOffset(2024,2,29,11,15,42,TimeSpan.Zero);}}
            public string Zone {get{return "UTC";}}
        }
        static Photo Fixture(ImageFormat format) {
            using(var bmp=new Bitmap(540,240))
            using(var bytes=new MemoryStream()) {
                using(var g=Graphics.FromImage(bmp))g.Clear(Color.DarkGreen);
                bmp.Save(bytes,format);
                return PhotoCodec.Import(bytes.ToArray());
            }
        }
        static void CheckMedia(string root) {
            string folder=Path.Combine(root,"P0-Demo");
            string personal=Path.Combine(root,"Personal");
            string export=Path.Combine(root,"media-export");
            string backup=Path.Combine(root,"media.yjb");
            string pass=Guid.NewGuid().ToString("N");
            var clock=new FixedClock();
            var fault=new FaultVault();
            var png=Fixture(ImageFormat.Png);
            var jpg=Fixture(ImageFormat.Jpeg);
            var draft=new Draft {Photos={png,jpg},Tags={"随手记"}};
            string id,reply,body;
            var ids=new List<string>();
            using(var store=new JournalStore(folder,clock)) {
                for(int i=0;i<30;i++)ids.Add(store.Save(new Draft{Text="同一秒"}).Id);
                Assert(store.Find("同一秒","").Select(e=>e.Id).SequenceEqual(ids.AsEnumerable().Reverse()));
                Assert(store.TestConnection.Scalar("PRAGMA user_version")=="2");
                store.PutDraft("capture",draft);
                draft.Photos.Reverse();
                store.PutDraft("capture",draft);
                Assert(store.TestConnection.Scalar("PRAGMA user_version")=="3");
                Assert(store.TestConnection.Scalar("SELECT count(*) FROM draft_photo")=="2");
            }
            using(var db=new JournalStore(personal,clock)) {
                Assert(db.LoadDraft("capture")==null && db.Find("","").Count==0);
            }
            using(var store=new JournalStore(folder,clock,fault)) {
                var saved=store.LoadDraft("capture");
                Assert(saved.Photos[0].Data.SequenceEqual(jpg.Data) && saved.Photos[1].Data.SequenceEqual(png.Data));
                Assert(saved.Tags.SequenceEqual(draft.Tags));
                fault.FailAt=5;
                Denied(()=>store.Save(saved));
                Assert(store.TestConnection.Scalar("SELECT count(*) FROM photo")=="0" && store.LoadDraft("capture").Photos.Count==2);
                var e=store.Save(saved);
                id=e.Id;
                Assert(e.Photos.All(p=>p.Data==null) && e.Text=="" && store.Save(draft).Id==id);
                Assert(store.LoadDraft("capture")==null && store.TestConnection.Scalar("SELECT count(*) FROM draft_photo")=="0");
                Assert(store.ReadPhoto(id,jpg.Id,false).SequenceEqual(jpg.Data));
                Assert(PhotoCodec.Decode(store.ReadPhoto(id,png.Id,true),0).PixelWidth==256);
                Denied(()=>store.TestConnection.Exec("UPDATE photo SET body=X'00'"));
                saved.Photos.Reverse();
                Denied(()=>store.Save(saved));
                saved.Photos.First().Data[0]^=1;
                Denied(()=>store.PutDraft("capture",saved));
                Denied(()=>store.Save(new Draft { Photos=Enumerable.Repeat(png,10).ToList() }));
                Assert(store.ReadPhoto(id,png.Id,false).SequenceEqual(png.Data));
                reply=store.Save(new Draft{Text="回复",ParentId=id,Photos={jpg}}).Id;
                body=store.Save(new Draft{Text="   #标签1 #tag #TAG。 https://x.y/#foo \r\n ",Photos={png},Tags={"其他"},Due="2031-01-01"}).Id;
                Assert(store.Get(body).Tags.SequenceEqual(new[]{"标签1","tag","其他"}));
                store.SetTags(body,new[]{"新标签"});
                store.SetNoRandom(body,true);
                store.SetStarred(body,true);
                store.Revise(body,"修订","全文");
                store.PutDraft("capture",new Draft{Photos={jpg},Tags={"未提交"}});
                store.Backup(backup,pass);
                Assert(store.Preview(backup,pass).Contains("5 张图片"));
                store.Export(export,new[]{id});
                string json=File.ReadAllText(Path.Combine(export,"journal.json"));
                string relative="resources/00000001.jpg";
                Assert(json.Contains(relative) && !json.Contains("未提交") && !json.Contains(body));
                Assert(File.ReadAllBytes(Path.Combine(export,relative)).SequenceEqual(jpg.Data));
                Assert(!ContainsPlainMarker(Path.Combine(folder,"journal.db"),"新标签"));
                var damaged=File.ReadAllBytes(backup);
                damaged[damaged.Length-41]^=1;
                File.WriteAllBytes(backup+".bad",damaged);
                store.TestConnection.Exec("DELETE FROM photo WHERE owner=?",id);
                Denied(()=>store.ReadPhoto(id,jpg.Id,false));
                Denied(()=>store.Backup(backup+".broken",pass));
                Assert(!File.Exists(backup+".broken"));
            }
            using(var store=new JournalStore(personal,clock,fault)) {
                Denied(()=>store.Restore(backup+".bad",pass));
                fault.FailAt=65;
                Denied(()=>store.Restore(backup,pass));
                Assert(store.Find("","").Count==0 && store.TestConnection.Scalar("PRAGMA user_version")=="2");
                store.Restore(backup,pass);
                Assert(store.Find("同一秒","").Select(e=>e.Id).SequenceEqual(ids.AsEnumerable().Reverse()));
            }
            using(var store=new JournalStore(personal,clock)) {
                var e=store.Get(body);
                Assert(e.Tags.SequenceEqual(new[]{"新标签"}) && e.Starred && e.NoRandom && e.Revisions.Count==1 && e.Plan.State=="pending");
                Assert(e.Text=="   #标签1 #tag #TAG。 https://x.y/#foo \r\n ");
                Assert(store.ReadPhoto(id,jpg.Id,false).SequenceEqual(jpg.Data) && store.ReadPhoto(id,png.Id,false).SequenceEqual(png.Data));
                Assert(store.ReadPhoto(body,png.Id,false).SequenceEqual(png.Data));
                Assert(store.Get(reply).ParentId==id && store.ReadPhoto(reply,jpg.Id,false).SequenceEqual(jpg.Data));
                Assert(store.LoadDraft("capture").Photos[0].Data.SequenceEqual(jpg.Data));
                store.PutDraft("capture",null);
                store.Remove(id,true);
                store.Remove(body,false);
                Assert(store.TestConnection.Scalar("SELECT count(*) FROM photo")=="0" && store.TestConnection.Scalar("SELECT count(*) FROM draft_photo")=="0");
            }
            Console.WriteLine("PASS P0.3 two spaces, 30 identical times, media drafts, atomic save, export, immutable images, deletion, encrypted v2 backup, fault rollback and exact restore");
        }
    }
}
#endif
