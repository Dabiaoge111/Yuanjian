using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Yuanjian {
    public sealed partial class JournalStore {
        class Snapshot {
            public int Version;
            public string Created;
            public List<Entry> Entries;
            public Dictionary<string,string> Initials=new Dictionary<string,string>();
            public Dictionary<string, Draft> Drafts;
            // Optional in v1 archives created before replay protection was introduced.
            public List<string> Retired = new List<string>();
        }
        Snapshot SnapshotAll() {
            var data = new Snapshot { Version=2, Created=Stamp(clock.Now), Drafts=new Dictionary<string, Draft>() };
            data.Entries = Find(null, null);
            db.Query("SELECT request FROM retired", row => data.Retired.Add(Sqlite.Text(row, 0)));
            db.Query("SELECT id,body FROM draft", row => {
                var key = Sqlite.Text(row, 0);
                data.Drafts.Add(key, vault.Open<Draft>("draft/"+key, Sqlite.Blob(row, 1)));
            });
            if(data.Entries.Any(e=>e.IsLetter) || data.Drafts.Values.Any(NeedsV4)) data.Version=3;
            foreach(var e in data.Entries)if(e.InitialText!=null)data.Initials.Add(e.Id,e.InitialText);
            if(data.Initials.Count>0)data.Version=4;
            return data;
        }
        static void WriteNew(string path, byte[] bytes) {
            using(var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
        }
        public void Export(string folder, string[] ids) {
            db.Atomic(false,()=>ExportSnapshot(folder,ids));
        }
        void ExportSnapshot(string folder,string[] ids) {
            var entries = Find(null, null);
            if(ids != null) {
                var selection = new HashSet<string>(ids);
                entries = entries.Where(e => selection.Contains(e.Id)).ToList();
                Require(entries.Count == selection.Count);
                foreach(var e in entries) if(!selection.Contains(e.ParentId)) e.ParentId=null;
            }
            // Only explicitly selected plain originals and their revisions, never drafts.
            Directory.CreateDirectory(folder);
            if(Directory.EnumerateFileSystemEntries(folder).Any()) throw new IOException("请另选一个空目录。");
            var resources=ExportMedia(folder,entries);
            byte[] json = JournalCodec.Encode(new { Version=1, Created=Stamp(clock.Now), Entries=entries, Resources=resources });
            try {
                foreach(var e in entries) {
                    CheckId(e.Id);
                    byte[] text = JournalCodec.Utf8.GetBytes(e.Text);
                    try { WriteNew(Path.Combine(folder, e.Id+".md"), text); }
                    finally { Array.Clear(text, 0, text.Length); }
                }
                WriteNew(Path.Combine(folder, "journal.json"), json);
            } finally { Array.Clear(json, 0, json.Length); }
        }
        static void CheckId(string value) {
            Guid id;
            Require(Guid.TryParseExact(value, "N", out id) && value == id.ToString("N"));
        }
        static void CheckStamp(string stamp) {
            DateTimeOffset parsed;
            Require(DateTimeOffset.TryParseExact(stamp, "o", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed));
        }
        static void Validate(Snapshot data) {
            Require(data != null && data.Version>=1 && data.Version<=4 && data.Entries != null && data.Drafts != null);
            Require(data.Initials!=null && (data.Version==4 || data.Initials.Count==0));
            CheckStamp(data.Created);
            var ids = new HashSet<string>();
            var requests = new HashSet<string>();
            var parents = new Dictionary<string, string>();
            var unopened = new HashSet<string>();
            foreach(var e in data.Entries) {
                Require(e != null && ids.Add(e.Id) && requests.Add(Required(e.RequestId)));
                CheckId(e.Id);
                CheckStamp(e.Created);
                Zone(e.Zone);
                ValidateMedia(e.Photos,e.Tags);
                Require(e.Text!=null && e.Hash==JournalCodec.Hash(e.Text));
                if(e.Photos.Count==0) Required(e.Text); else Require(data.Version>=2);
                Require(e.Revisions != null && (e.Source == "reply" || e.ParentId == null));
                if(e.IsLetter) {
                    Require(data.Version>=3);
                    CheckLetter(e);
                    if(SealedLetter(e)) unopened.Add(e.Id);
                }
                if(e.Source == "backfill") { Date(e.Written); Precision(e.Precision); }
                else {
                    Require((e.Source == "capture" || e.Source == "reply") && e.Precision == "instant");
                    CheckStamp(e.Written);
                }
                string initial;
                if(data.Initials.TryGetValue(e.Id,out initial)) {
                    Require(initial!=null && (e.Photos.Count>0 || !String.IsNullOrWhiteSpace(initial)) && !SealedLetter(e));
                    e.InitialText=initial;
                }
                parents.Add(e.Id, e.ParentId);
                foreach(var r in e.Revisions) {
                    Require(r != null && ids.Add(r.Id));
                    CheckId(r.Id); CheckStamp(r.Created); Required(r.Text); Required(r.Range);
                }
                Plan p = e.Plan;
                if(p != null) {
                    Require(ids.Add(p.Id) && (Active(p) ? !e.Private : p.State == "read" || p.State == "cancelled"));
                    CheckId(p.Id); Date(p.Date); Zone(p.Zone);
                    if(!string.IsNullOrEmpty(p.LastNotified)) Date(p.LastNotified);
                }
            }
            var visited = new HashSet<string>();
            foreach(var id in parents.Keys) {
                Require(!unopened.Contains(parents[id]));
                var ancestors = new HashSet<string>();
                string k = id;
                while(k != null && !visited.Contains(k)) {
                    Require(ancestors.Add(k) && parents.ContainsKey(k));
                    k = parents[k];
                }
                visited.UnionWith(ancestors);
            }
            foreach(var item in data.Drafts) {
                Draft d = item.Value;
                ValidateDraft(item.Key, d);
                ValidateMedia(d.Photos,d.Tags);
                if(d.Photos.Count>0) Require(data.Version>=2);
                if(NeedsV4(d)) Require(data.Version>=3);
                Require(requests.Add(d.RequestId));
                if(!string.IsNullOrEmpty(d.ParentId)) Require(parents.ContainsKey(d.ParentId) && !unopened.Contains(d.ParentId));
            }
            Require(data.Retired != null);
            Require(data.Initials.Keys.All(parents.ContainsKey));
            var hashes = new HashSet<string>(requests.Select(JournalCodec.Hash));
            foreach(string digest in data.Retired) {
                Require(digest != null && digest.Length == 64 && hashes.Add(digest)
                    && digest.All(c => "0123456789abcdef".Contains(c)));
            }
        }
        public string Preview(string file, string password) {
            var data = ReadSnapshot(file, password,false);
            var retired = new HashSet<string>();
            db.Query("SELECT request FROM retired", row => retired.Add(Sqlite.Text(row, 0)));
            var matches = data.Entries.Where(e => retired.Contains(JournalCodec.Hash(e.RequestId))).ToList();
            int drafts = data.Drafts.Values.Count(d => retired.Contains(JournalCodec.Hash(d.RequestId)));
            string sample = matches.Count == 0 ? "" : "\n写作日期  " + string.Join("、", matches.Take(3)
                .Select(e => e.Written.Substring(0, e.Precision == "year" ? 4 : e.Precision == "month" ? 7 : 10)))
                + (matches.Count > 3 ? " 等" : "");
            return string.Format(CultureInfo.InvariantCulture,
                "备份时间 {0}\n共 {1} 篇（含 {2} 封回信、{11} 封时光信），{3} 份修订，{4} 条有效预约，{5} 份草稿，{9} 篇收藏，{10} 张图片（含草稿）。\n\n" +
                "与本库删除历史匹配的记录有 {6} 篇，相关草稿有 {7} 份。{8}\n" +
                "恢复会带回备份中的已删内容。跨设备或旧版本的删除历史可能不完整。\n" +
                "只能恢复至无记录、无草稿的空库。",
                data.Created, data.Entries.Count, data.Entries.Count(e => e.Source == "reply"),
                data.Entries.Sum(e => e.Revisions.Count), data.Entries.Count(e => e.Plan != null && Active(e.Plan)), data.Drafts.Count,
                matches.Count, drafts, sample, data.Entries.Count(e => e.Starred),
                data.Entries.Sum(e=>e.Photos.Count)+data.Drafts.Values.Sum(d=>d.Photos.Count),
                data.Entries.Count(e=>e.IsLetter));
        }
    }
}
