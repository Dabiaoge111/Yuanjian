#if JOURNAL_TEST
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Yuanjian {
    internal static partial class StorageChecks {
        static bool ContainsPlainMarker(string path, string marker) {
            byte[] data;
            using(var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using(var reader = new BinaryReader(stream)) data=reader.ReadBytes((int)stream.Length);
            // Scan bytes including either alignment for UTF-16LE markers in SQLite pages.
            return new[]{Encoding.UTF8, Encoding.Unicode}.Any(encoding => {
                var sample = encoding.GetBytes(marker);
                for(int i=0; i<=data.Length-sample.Length; ++i) {
                    int j=0;
                    while(j<sample.Length && data[i+j]==sample[j]) ++j;
                    if(j==sample.Length) return true;
                }
                return false;
            });
        }
        static void CheckStars(string root) {
            var folder = Path.Combine(root,"stars");
            var backup = Path.Combine(root,"stars.yjb");
            var export = Path.Combine(root,"star-export");
            var pass = Guid.NewGuid().ToString("N");
            var body = "SJBody" + Guid.NewGuid().ToString("N");
            var rev = "SJRev" + Guid.NewGuid().ToString("N");
            var writing = "SJDraft" + Guid.NewGuid().ToString("N");
            var draft = new Draft {Text=" \r\n🌱 "+body+"\r\n\t ", Written="2024-02-29", Precision="day", Due="2031-06-01"};
            var clock = new LocalClock();
            var fault = new FaultVault();
            string id,other,reply;
            using(var journal = new JournalStore(folder,clock,fault)) {
                id=journal.Save(draft).Id;
                other=journal.Save(new Draft { Text=draft.Text }).Id;
                var db=journal.TestConnection;
                var original=db.Scalar("SELECT hex(body) FROM original WHERE id=?",id);
                Assert(!journal.Get(id).Starred);
                fault.FailAt=1;
                Denied(()=>journal.SetStarred(id,true));
                Assert(!journal.Get(id).Starred);
                journal.SetStarred(id,true);
                journal.SetStarred(id,true);
                Assert(journal.Save(draft).Starred && !journal.Get(other).Starred);
                Assert(journal.Find(body,"2024-02-29").Single().Starred && journal.Get(id).Plan.State=="pending");
                var detached=journal.Get(id);
                detached.Starred=false;
                Assert(journal.Get(id).Starred);
                journal.Revise(id,rev,"全文");
                reply=journal.Save(new Draft {Text="回复 🌱",ParentId=id}).Id;
                journal.SetPrivate(id,true);
                journal.SetStarred(reply,true);
                journal.SetStarred(id,false);
                Assert(journal.Get(reply).Starred && journal.Get(reply).ParentId==id && !journal.Get(id).Starred);
                journal.SetStarred(id,true);
                var e=journal.Get(id);
                Assert(e.Private && e.Starred && e.Plan.State=="read" && e.Revisions.Single().Text==rev);
                Assert(e.Written=="2024-02-29" && e.Text==draft.Text && e.Hash==JournalCodec.Hash(draft.Text));
                Assert(original==db.Scalar("SELECT hex(body) FROM original WHERE id=?",id));
                journal.PutDraft("capture",new Draft { Text=writing });
                journal.Backup(backup,pass);
                byte[] archive=File.ReadAllBytes(backup);
                Denied(()=>journal.Backup(backup,pass));
                Assert(File.ReadAllBytes(backup).SequenceEqual(archive) && !Directory.GetFiles(root,"stars.yjb.*.tmp").Any());
                Assert(journal.Preview(backup,pass).Contains("2 篇收藏"));
                journal.Export(export,new[]{id});
                var json=Path.Combine(export,"journal.json");
                Assert(ContainsPlainMarker(json,body) && ContainsPlainMarker(json,rev) && !ContainsPlainMarker(json,writing));
                Assert(File.ReadAllText(json).Contains("\"Starred\":true") && File.ReadAllText(Path.Combine(export,id+".md"))==draft.Text);
                // A journal produced by a transaction which mutates encrypted detail only.
                db.Exec("BEGIN IMMEDIATE");
                try {
                    db.Exec("DELETE FROM detail WHERE id=?",id);
                    Assert(File.Exists(Path.Combine(folder,"journal.db-journal")));
                    foreach(var marker in new[]{body,rev,writing,pass}) {
                        Assert(!Directory.GetFiles(folder).Any(path=>ContainsPlainMarker(path,marker)));
                        Assert(!ContainsPlainMarker(backup,marker));
                    }
                } finally { db.Exec("ROLLBACK"); }
                Console.WriteLine("PASS storage boundary: random UTF-8/UTF-16LE markers absent in isolated DB, active rollback journal, backup; explicit Markdown/JSON positive controls");
            }
            using(var journal = new JournalStore(folder,clock)) {
                Assert(journal.Get(id).Starred && journal.Get(reply).Starred && !journal.Get(other).Starred);
                journal.Remove(id,false);
                Assert(journal.Get(id)==null && journal.TestConnection.Scalar("SELECT id FROM detail WHERE id=?",id)==null);
                Assert(journal.Get(reply).ParentId==null && journal.Get(reply).Starred);
                Denied(()=>journal.SetStarred(id,true));
            }
            var restored=Path.Combine(root,"star-restore");
            using(var journal = new JournalStore(restored,clock,fault)) {
                fault.FailAt=7; // All three entries inserted, writing the draft fails.
                Denied(()=>journal.Restore(backup,pass));
                Assert(!journal.Find(null,null).Any() && journal.LoadDraft("capture")==null && journal.TestConnection.Scalar("SELECT count(*) FROM detail")=="0");
                journal.Restore(backup,pass);
            }
            using(var journal = new JournalStore(restored,clock)) {
                Assert(journal.Get(id).Starred && journal.Get(id).Private && journal.Get(id).Text==draft.Text && journal.Get(id).Revisions.Single().Text==rev);
                Assert(journal.Get(reply).Starred && journal.Get(reply).ParentId==id && journal.LoadDraft("capture").Text==writing);
                journal.Remove(reply,true);
                Assert(journal.Find("","").Single().Id==other && !journal.Get(other).Starred && journal.TestConnection.Scalar("SELECT count(*) FROM detail")=="1");
            }
            Console.WriteLine("PASS independent encrypted stars, immutable original bytes, fault rollback, reopen, export, restore, detach, cascade");
        }
    }
}
#endif
