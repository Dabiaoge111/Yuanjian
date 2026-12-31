#if JOURNAL_TEST
using System;
using System.IO;
using System.Linq;

namespace Yuanjian {
    public sealed partial class JournalStore {
        internal Sqlite TestConnection { get { return db; } }
    }
    // Compile with /define:JOURNAL_TEST, store, vault, backup, Contracts.cs and Media.cs.
    internal static partial class StorageChecks {
        sealed class FaultVault : IVault {
            readonly IVault real = new WindowsVault();
            public int FailAt;
            public byte[] Seal(string key, object value) {
                if(--FailAt == 0) throw new IOException("Injected failure");
                return real.Seal(key, value);
            }
            public T Open<T>(string key, byte[] blob) { return real.Open<T>(key, blob); }
        }
        static int count;
        static void Assert(bool test) {
            if(!test) throw new Exception("Check failed #" + (count+1));
            ++count;
        }
        static void Denied(Action action) {
            try { action(); } catch { ++count; return; }
            throw new Exception("Unexpected success #" + (count+1));
        }
        static void Main() {
            var token=Guid.NewGuid().ToString("N");
            Environment.SetEnvironmentVariable("YUANJIAN_TEST_ID",token);
            var root = Path.Combine(Path.GetTempPath(), "Yuanjian-Test-" + token);
            Directory.CreateDirectory(root);
            var folder = Path.Combine(root,"local");
            var export = Path.Combine(root, "plain");
            var backup = Path.Combine(root, "backup.yjb");
            const string password = "Synthetic-only-1234";
            var d = new Draft {Text="  \r\n中👋文 /Date(0)/ demo\n\r\n\u0000辞职  ", Written="2022-05-01", Precision="month", Due="2026-12-05"};
            var fault = new FaultVault();
            var clock = new LocalClock();
            string id, reply;
            using(var db = new JournalStore(folder, clock, fault)) {
                db.PutDraft("capture",d);
                fault.FailAt=2; // midway through save: original inserted, detail not written
                Denied(() => db.Save(d));
                Assert(db.Find("", "").Count == 0 && db.LoadDraft("capture").Text == d.Text);
                var e = db.Save(d);
                id=e.Id;
                Assert(db.LoadDraft("capture") == null && db.Save(d).Id == id);
                e.Text="mutation";
                Assert(db.Get(id).Text == d.Text && db.Find("辞职","2022").Count == 1);
                var clone = db.Save(new Draft { Text=d.Text });
                Assert(clone.Id != id);
                db.Remove(clone.Id, false);
                db.PutDraft("revision:"+id, new Draft { Text="revision draft", ParentId=id });
                db.Revise(id, "revision", "全文");
                Assert(db.LoadDraft("revision:"+id)==null && db.Get(id).Revisions.Count == 1);
                var r = new Draft { Text="reply", ParentId=id };
                fault.FailAt=3; // after reply inserted, before updating parent
                Denied(() => db.Save(r));
                Assert(db.Find(null,null).Count == 1 && db.Get(id).Plan.State == "pending");
                reply=db.Save(r).Id;
                Assert(db.Get(id).Plan.State == "read");
                db.SetPrivate(reply, true);
                db.PutDraft("capture", new Draft { Text="丢不了" });
                db.Backup(backup,password);
                db.Export(export,new[]{id});
                Assert(File.ReadAllBytes(Path.Combine(export,id+".md")).SequenceEqual(JournalCodec.Utf8.GetBytes(d.Text)));
                Assert(!File.Exists(Path.Combine(export,reply+".md")));
            }
            using(var db = new JournalStore(folder,clock)) {
                Assert(db.Get(id).Text == d.Text && db.Get(reply).ParentId == id);
                Denied(() => db.Restore(backup,password));
                Assert(db.Find(null,null).Count == 2 && db.LoadDraft("capture").Text == "丢不了");
                db.Remove(id, false);
                Assert(db.Get(reply).ParentId == null && db.Get(id)==null && db.Find("辞职", "").Count==0);
            }
            using(var db = new JournalStore(Path.Combine(root,"new"),clock,fault)) {
                Denied(() => db.Restore(backup,"wrong"));
                var tampered = File.ReadAllBytes(backup);
                tampered[50] ^= 1;
                File.WriteAllBytes(backup+".damaged",tampered);
                Denied(() => db.Restore(backup+".damaged",password));
                fault.FailAt=4;
                Denied(() => db.Restore(backup,password));
                Assert(db.Find(null,null).Count == 0);
                Assert(!string.IsNullOrWhiteSpace(db.Preview(backup,password)));
                db.Restore(backup,password);
                Assert(db.Get(id).Text == d.Text && db.Get(reply).Private && db.Get(reply).ParentId == id);
                Assert(db.Get(id).Revisions[0].Text == "revision" && db.LoadDraft("capture").Text == "丢不了");
                db.Remove(reply,true);
                Assert(db.Find(null,null).Count == 0);
                Denied(() => db.Save(d));
                Denied(() => db.PutDraft("capture",d));
                db.PutDraft("capture",null);
                db.Restore(backup,password);
                Assert(db.Save(d).Id == id && db.Get(reply).ParentId == id);
            }
            var migration = Path.Combine(root,"migration");
            var old = new Draft { Text="仅知年", Written="2022-01-01", Precision="year" };
            var other = new Draft { Text="仅知月", Written="2022-01-01", Precision="month" };
            using(var db = new JournalStore(migration, clock)) {
                id = db.Save(old).Id;
                db.Save(other);
                // Simulate the exact v1 schema in this isolated synthetic database.
                db.TestConnection.Exec("DROP TRIGGER retire");
                db.TestConnection.Exec("DROP TABLE retired");
                db.TestConnection.Exec("PRAGMA user_version=1");
            }
            using(var db = new JournalStore(migration, clock)) {
                Assert(db.TestConnection.Scalar("PRAGMA user_version")=="2" && db.Get(id).Text==old.Text);
                Assert(db.Find(null,"2022").Count==2 && db.Find(null,"2022-01").Single().Text==other.Text
                    && db.Find(null,"2022-01-01").Count==0);
                db.Remove(id,false);
            }
            using(var db = new JournalStore(migration, clock)) {
                Denied(() => db.Save(old));
                db.Backup(backup+".retired",password);
                Assert(db.Save(new Draft { Text=old.Text }).Id!=id);
                Denied(() => db.PutDraft("capture",new Draft { Due="2026-02-31" }));
                Denied(() => db.PutDraft("capture",new Draft { Due="" }));
                Denied(() => db.PutDraft("capture",new Draft { Written="" }));
                Denied(() => db.PutDraft("capture",new Draft { Written="2022-01-01", Precision="millennium" }));
                Denied(() => db.PutDraft("capture",new Draft { Zone="Invalid-Zone" }));
            }
            using(var db = new JournalStore(Path.Combine(root,"restored"), clock)) {
                db.Restore(backup+".retired",password);
                Denied(() => db.Save(old));
                Assert(db.Find(null,null).Single().Text==other.Text);
            }
            using(var db = new JournalStore(Path.Combine(root,"preview"),clock)) {
                string path = backup+".preview";
                db.Save(old);
                db.Save(other);
                db.Save(new Draft { Text="日期样本", Written="2021-02-03", Precision="day" });
                db.Save(new Draft { Text="末尾样本", Written="2018-03-04", Precision="day" });
                db.Backup(path,password);
                string clean = db.Preview(path,password);
                Assert(clean.Contains("匹配的记录有 0 篇") && clean.Contains("跨设备") && !clean.Contains("写作日期"));
                foreach(var e in db.Find(null,null)) db.Remove(e.Id,false);
                string changes = db.TestConnection.Scalar("SELECT total_changes()");
                string summary = db.Preview(path,password);
                Assert(summary.Contains("匹配的记录有 4 篇") && summary.Contains("2021-02-03") && !summary.Contains("2018-03-04"));
                Assert(summary.Contains("2022-01、2022、") && !summary.Contains("2022-01-01"));
                Assert(!summary.Contains("样本") && !summary.Contains("仅知") && !summary.Contains(old.RequestId));
                Assert(changes == db.TestConnection.Scalar("SELECT total_changes()") && db.Find(null,null).Count == 0);
            }
            // Restrict SQLite pages on this connection only. Never fill the user's drive.
            using(var db = new JournalStore(Path.Combine(root,"quota"), clock)) {
                var draft = new Draft { Text=new string('笺', 32768) };
                db.PutDraft("capture", draft);
                var conn = db.TestConnection;
                string pages = conn.Scalar("PRAGMA page_count");
                Assert(conn.Scalar("PRAGMA max_page_count="+pages) == pages);
                bool full = false;
                try { db.Save(draft); }
                catch(IOException ex) { full = ex.Message.Contains("(13)"); } // SQLITE_FULL
                Assert(full);
                Assert(db.Find(null,null).Count == 0 && db.LoadDraft("capture").Text == draft.Text);
                conn.Exec("PRAGMA max_page_count=1024");
                var saved = db.Save(draft);
                Assert(db.Save(draft).Id == saved.Id && db.Find(null,null).Count == 1 && db.LoadDraft("capture")==null);
                Denied(() => conn.Exec("UPDATE original SET body=X'00'"));
                Assert(db.Get(saved.Id).Text == draft.Text);
            }
            CheckStars(root);
            CheckMedia(root);
            CheckLetters(root);
            Console.WriteLine("Storage: {0} checks passed",count);
            // This directory was freshly generated above, contains synthetic fixtures only.
            foreach(var file in Directory.GetFiles(root,"*",SearchOption.AllDirectories)) File.Delete(file);
            foreach(var dir in Directory.GetDirectories(root,"*",SearchOption.AllDirectories).OrderByDescending(x=>x.Length)) Directory.Delete(dir);
            Directory.Delete(root);
        }
    }
}
#endif
