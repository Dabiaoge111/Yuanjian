using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Yuanjian {
    public sealed partial class JournalStore : IJournal {
        readonly Sqlite db;
        readonly IVault vault;
        readonly IClock clock;
        public JournalStore(string folder, IClock clock) : this(folder, clock, new WindowsVault()) { }
        internal JournalStore(string folder, IClock clock, IVault vault) {
            this.clock = clock;
            this.vault = vault;
            Directory.CreateDirectory(folder);
            db = new Sqlite(Path.Combine(folder, "journal.db"));
        }
        public void Dispose() { db.Dispose(); }

        class Detail {
            public string ParentId, CurrentText;
            public List<Revision> Revisions;
            public Plan Plan;
            // Older v2 details do not have this optional flag and deserialize to false.
            public bool Private, Starred;
            public List<string> Tags = new List<string>();
            public bool NoRandom;
        }
        static string NewId() { return Guid.NewGuid().ToString("N"); }
        static void Require(bool ok) {
            if(!ok) throw new InvalidDataException("记录不存在或数据格式不正确。");
        }
        static string Required(string value) {
            Require(!string.IsNullOrWhiteSpace(value));
            return value;
        }
        static string Date(string value) {
            DateTime result;
            Require(DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out result));
            return value;
        }
        static string Stamp(DateTimeOffset value) { return value.ToString("o", CultureInfo.InvariantCulture); }
        static string Zone(string zone) {
            return TimeZoneInfo.FindSystemTimeZoneById(Required(zone)).Id;
        }
        static string DraftKey(string parent, bool letter=false) {
            if(letter) { Require(string.IsNullOrEmpty(parent)); return "letter"; }
            return string.IsNullOrEmpty(parent) ? "capture" : "reply:" + parent;
        }
        static bool SealedLetter(Entry e) { return e.IsLetter && (e.Plan==null || e.Plan.State!="read"); }
        static void CheckLetter(Entry e) {
            if(!e.IsLetter)return;
            Require(e.Source=="capture" && e.ParentId==null && e.Precision=="instant" && e.Plan!=null);
            Require(e.Plan.State=="read" || (e.Plan.State=="pending" && !e.Private && e.Revisions.Count==0));
        }
        void CheckDraftOwner(Draft d) {
            // A request cannot be shared between the ordinary editor and a letter.
            // Only read other slots on a letter write. Usual saves inspect at most one row.
            db.Query("SELECT id,body FROM draft WHERE "+(d.IsLetter?"id<>?":"id=?"), row => {
                string otherKey=Sqlite.Text(row,0);
                var other=vault.Open<Draft>("draft/"+otherKey,Sqlite.Blob(row,1));
                Require(other.RequestId!=d.RequestId);
            },"letter");
        }
        static string Precision(string value) {
            Require(value == "year" || value == "month" || value == "day");
            return value;
        }
        static void ValidateDraft(string key, Draft d) {
            Require(d != null && d.Text != null && (key==DraftKey(d.ParentId,d.IsLetter)
                || (!string.IsNullOrEmpty(d.ParentId) && key=="revision:"+d.ParentId)));
            Required(d.RequestId);
            if(!string.IsNullOrEmpty(d.ParentId)) CheckId(d.ParentId);
            if(!string.IsNullOrEmpty(d.Zone)) Zone(d.Zone);
            // CaptureView uses null for absent dates and parses every present value.
            if(d.Due != null) Date(d.Due);
            if(d.Written != null) {
                Require(key == "capture");
                Date(d.Written);
                Precision(d.Precision ?? "day");
            } else Require(string.IsNullOrEmpty(d.Precision));
        }
        void CheckActive(string digest) {
            Require(db.Scalar("SELECT request FROM retired WHERE request=?", digest) == null);
        }
        void PutDetail(Entry e) {
            if(e.NoRandom || e.Tags.Count!=0 || e.Photos.Count!=0) EnableMedia();
            if(e.InitialText!=null) {
                EnableLetters();
                if(db.Scalar("PRAGMA user_version")!="5")db.Exec("PRAGMA user_version=5");
            }
            var detail = new Detail { CurrentText=e.InitialText==null?null:e.Text, ParentId=e.ParentId, Revisions=e.Revisions, Private=e.Private, Starred=e.Starred, Plan=e.Plan, Tags=e.Tags, NoRandom=e.NoRandom };
            db.Exec("INSERT OR REPLACE INTO detail(id,body) VALUES(?,?)", e.Id, vault.Seal("detail/" + e.Id, detail));
        }
        void Insert(Entry e) {
            if(e.IsLetter) { CheckLetter(e); EnableLetters(); }
            var original = new Entry { Id=e.Id, RequestId=e.RequestId, Text=e.InitialText??e.Text, Written=e.Written, Created=e.Created,
                Source=e.Source, Precision=e.Precision, Zone=e.Zone, Hash=JournalCodec.Hash(e.InitialText??e.Text), Photos=e.Photos, IsLetter=e.IsLetter };
            db.Exec("INSERT INTO original(id,request,body) VALUES(?,?,?)", e.Id, JournalCodec.Hash(e.RequestId), vault.Seal("entry/" + e.Id, original));
            PutDetail(e);
        }
        const string SelectEntries = "SELECT o.id,o.body,d.body,o.request FROM original o LEFT JOIN detail d ON o.id=d.id ";
        Entry Read(IntPtr row) {
            string id = Sqlite.Text(row, 0);
            var e = vault.Open<Entry>("entry/" + id, Sqlite.Blob(row, 1));
            Require(e.Id == id && e.Hash == JournalCodec.Hash(e.Text) && Sqlite.Text(row, 3) == JournalCodec.Hash(e.RequestId));
            var detail = vault.Open<Detail>("detail/" + id, Sqlite.Blob(row, 2));
            if(detail.CurrentText!=null) {
                e.InitialText=e.Text;
                e.Text=detail.CurrentText;
                e.Hash=JournalCodec.Hash(e.Text);
            }
            e.ParentId=detail.ParentId;
            e.Revisions=detail.Revisions;
            e.Plan=detail.Plan;
            e.Private=detail.Private;
            e.Starred=detail.Starred;
            e.Tags=detail.Tags;
            e.NoRandom=detail.NoRandom;
            CheckLetter(e);
            return e;
        }
        public Entry Get(string id) {
            if(string.IsNullOrEmpty(id)) return null;
            Entry found = null;
            db.Query(SelectEntries + "WHERE o.id=?", row => { found = Read(row); }, id);
            return found;
        }
        Entry Need(string id) {
            Entry e = Get(id);
            Require(e != null);
            return e;
        }
        public List<Entry> Find(string query, string datePrefix) {
            var result = new List<Entry>();
            db.Query(SelectEntries + "ORDER BY o.rowid DESC", row => {
                var e = Read(row);
                if(!string.IsNullOrEmpty(query) && SealedLetter(e))return;
                int known = e.Precision == "year" ? 4 : e.Precision == "month" ? 7 : 10;
                if(!string.IsNullOrEmpty(datePrefix) && (datePrefix.Length > known ||
                    !e.Written.StartsWith(datePrefix, StringComparison.Ordinal))) return;
                if(string.IsNullOrEmpty(query) || e.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase)>=0) result.Add(e);
            });
            return result.OrderByDescending(e => e.Written, StringComparer.Ordinal).ThenByDescending(e => e.Created, StringComparer.Ordinal).ToList();
        }
        Draft DraftHeader(string key) {
            Draft result = null;
            db.Query("SELECT body FROM draft WHERE id=?", row => {
                result = vault.Open<Draft>("draft/" + key, Sqlite.Blob(row, 0));
            }, Required(key));
            return result;
        }
        public Draft LoadDraft(string key) {
            Draft draft=DraftHeader(key);
            if(draft!=null) foreach(var p in draft.Photos) p.Data=ReadBlob(true,key,p,false);
            return draft;
        }
        void Drop(string key) { db.Exec("DELETE FROM draft WHERE id=?", Required(key)); }
        void WriteDraft(string key, Draft draft) {
            ValidateDraft(key, draft);
            string digest = JournalCodec.Hash(draft.RequestId);
            CheckActive(digest);
            CheckDraftOwner(draft);
            if(!string.IsNullOrEmpty(draft.ParentId)) Require(!SealedLetter(Need(draft.ParentId)));
            Require(db.Scalar("SELECT id FROM original WHERE request=?", digest) == null);
            Draft header=Header(draft);
            EnableDraftFields(header);
            var sealedDraft=vault.Seal("draft/" + key,header);
            if(db.Scalar("SELECT id FROM draft WHERE id=?",key)==null)
                db.Exec("INSERT INTO draft(id,body) VALUES(?,?)",key,sealedDraft);
            else db.Exec("UPDATE draft SET body=? WHERE id=?",sealedDraft,key);
            SyncDraftPhotos(key,header.Photos,draft.Photos);
        }
        public void PutDraft(string key, Draft draft) {
            db.Atomic(true, delegate {
                if(draft == null) Drop(key);
                else WriteDraft(key, draft);
            });
        }
        public Entry Save(Draft draft) {
            Draft d=Header(draft);
            string key=DraftKey(d.ParentId,d.IsLetter);
            if(d.IsLetter) {
                ValidateDraft(key,d);
                Date(d.Due);
            }
            if(d.Photos.Count==0) Required(d.Text);
            Required(d.RequestId);
            Entry saved = null;
            db.Atomic(true, delegate {
                string digest = JournalCodec.Hash(d.RequestId);
                CheckActive(digest);
                string existing = db.Scalar("SELECT id FROM original WHERE request=?", digest);
                if(existing != null) {
                    saved = Need(existing);
                    Require((saved.InitialText??saved.Text) == d.Text && saved.RequestId == d.RequestId && DraftKey(saved.ParentId,saved.IsLetter)==key);
                    if(d.IsLetter) Require(saved.Plan.Date==d.Due && (string.IsNullOrEmpty(d.Zone) || saved.Plan.Zone==Zone(d.Zone)));
                    Require(saved.Photos.Select(p=>p.Hash).SequenceEqual(d.Photos.Select(p=>p.Hash)));
                    return;
                }
                CheckDraftOwner(d);
                Entry parent = string.IsNullOrEmpty(d.ParentId) ? null : Need(d.ParentId);
                if(parent!=null)Require(!SealedLetter(parent));
                #if JOURNAL_TEST || REVISIT_TEST || CAPTURE_CHECKS
                bool backfill = !string.IsNullOrEmpty(d.Written); // historical fixtures
#else
                Require(d.Written==null && d.Precision==null);
                bool backfill=false;
#endif
                Require(!backfill || parent == null);
                string zone = Zone(string.IsNullOrEmpty(d.Zone) ? clock.Zone : d.Zone);
                DateTimeOffset now = clock.Now;
                if(d.IsLetter)Require(String.CompareOrdinal(d.Due,
                    TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now,zone).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture))>0);
                DateTimeOffset created=now;
                // Use one additional tick to break clock-resolution ties, retaining the original Written value.
                db.Query(SelectEntries+"ORDER BY o.rowid DESC LIMIT 1",row=>{
                    var last=Read(row);
                    var previous=DateTimeOffset.Parse(last.Created,CultureInfo.InvariantCulture);
                    if(previous>=now && previous-now<TimeSpan.FromSeconds(1)) created=previous.AddTicks(1);
                });
                saved = new Entry {
                    Id=NewId(), RequestId=d.RequestId, Text=d.Text, Hash=JournalCodec.Hash(d.Text), IsLetter=d.IsLetter,
                    Photos=d.Photos, Tags=TagRules.Normalize(TagRules.Parse(d.Text).Concat(d.Tags)),
                    Source=parent != null ? "reply" : backfill ? "backfill" : "capture",
                    Written=backfill ? Date(d.Written) : Stamp(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, zone)),
                    Precision=backfill ? Precision(d.Precision ?? "day") : "instant",
                    Created=Stamp(created), Zone=zone, ParentId=parent == null ? null : parent.Id
                };
                if(!string.IsNullOrEmpty(d.Due))
                    saved.Plan = new Plan {Id=NewId(), Date=Date(d.Due), Zone=zone, State="pending"};
                Insert(saved);
                for(int i=0;i<d.Photos.Count;i++) StoreBlob(false,saved.Id,d.Photos[i],draft.Photos[i].Data);
                if(parent != null && parent.Plan != null && Active(parent.Plan)) {
                    parent.Plan.State="read";
                    PutDetail(parent);
                }
                Draft stored = DraftHeader(key);
                if(stored != null && stored.RequestId == d.RequestId) Drop(key);
            });
            return saved;
        }
        static bool Active(Plan p) { return p.State == "pending" || p.State == "later"; }
        void Change(string id, Action<Entry> edit) {
            db.Atomic(true, delegate {
                Entry e = Need(id);
                edit(e);
                PutDetail(e);
            });
        }
        public void EditBody(string id,string expectedHash,string text) {
            db.Atomic(true,delegate {
                var e=Need(id);
                Require(!SealedLetter(e) && text!=null && (e.Photos.Count!=0 || !String.IsNullOrWhiteSpace(text)));
                if(e.Text==text)return;
                Require(e.Hash==expectedHash);
                if(e.InitialText==null)e.InitialText=e.Text;
                e.Text=text;
                e.Hash=JournalCodec.Hash(text);
                PutDetail(e);
            });
        }
#if JOURNAL_TEST || REVISIT_TEST || CAPTURE_CHECKS
        public void Revise(string id, string text, string range) {
            Change(id, e => {
                Require(!SealedLetter(e));
                e.Revisions.Add(new Revision {Id=NewId(), Text=Required(text), Created=Stamp(clock.Now),
                    Range=string.IsNullOrWhiteSpace(range) ? "全文" : range});
                Drop("revision:" + id);
            });
        }
#endif
        public void SetPrivate(string id, bool value) {
#if !JOURNAL_TEST && !REVISIT_TEST && !CAPTURE_CHECKS
            Require(!value);
#endif
            Change(id, e => {
                Require(!SealedLetter(e));
                e.Private=value;
                if(value && e.Plan != null && Active(e.Plan)) e.Plan.State="cancelled";
            });
        }
        public void SetStarred(string id, bool value) {
            Change(id, e => e.Starred=value);
        }
        public void SetNoRandom(string id,bool value) { Change(id,e=>e.NoRandom=value); }
        public void SetTags(string id,IEnumerable<string> tags) {
            Change(id,e=>{ Require(!SealedLetter(e)); e.Tags=TagRules.Normalize(tags); });
        }
        public void Schedule(string id, string date, string zone, string state) {
            Change(id, e => {
                if(e.IsLetter)Require(state=="read");
                if(state == "cancelled" || state == "read") {
                    Require(e.Plan != null);
                    e.Plan.State=state;
                    return;
                }
                Require(!e.Private && (state == "pending" || state == "later"));
                if(state == "later") Require(e.Plan != null && Active(e.Plan));
                e.Plan=new Plan {Id=state == "later" ? e.Plan.Id : NewId(), State=state, Date=Date(date),
                    Zone=Zone(string.IsNullOrEmpty(zone) ? (e.Plan == null ? clock.Zone : e.Plan.Zone) : zone)};
            });
        }
        public void Remove(string id, bool wholeThread) {
            db.Atomic(true, delegate {
                var entries = Find(null, null);
                var removed = new HashSet<string> { Need(id).Id };
                if(wholeThread) {
                    var parents = entries.ToDictionary(e => e.Id);
                    var children = entries.ToLookup(e => e.ParentId);
                    var queue = new Queue<string>(removed);
                    while(queue.Count > 0) {
                        string current = queue.Dequeue();
                        string parent = parents[current].ParentId;
                        if(parent != null && removed.Add(parent)) queue.Enqueue(parent);
                        foreach(var e in children[current]) if(removed.Add(e.Id)) queue.Enqueue(e.Id);
                    }
                }
                foreach(var e in entries) {
                    if(removed.Contains(e.Id)) {
                        Drop(DraftKey(e.Id));
                        Drop("revision:" + e.Id);
                        db.Exec("DELETE FROM original WHERE id=?", e.Id);
                    } else if(removed.Contains(e.ParentId)) {
                        e.ParentId=null;
                        PutDetail(e);
                    }
                }
            });
        }
    }
}
