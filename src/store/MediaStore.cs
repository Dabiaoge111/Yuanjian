using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Yuanjian {
    public sealed partial class JournalStore {
        // Same transaction as the first write of fields older clients cannot preserve.
        void EnableMedia() {
            if(db.Scalar("PRAGMA user_version")!="2") return;
            db.Exec("CREATE TABLE photo(owner TEXT NOT NULL REFERENCES original(id) ON DELETE CASCADE, id TEXT NOT NULL, body BLOB NOT NULL, preview BLOB NOT NULL, PRIMARY KEY(owner,id))");
            db.Exec("CREATE TRIGGER immutable_photo BEFORE UPDATE ON photo BEGIN SELECT RAISE(ABORT,'immutable'); END");
            db.Exec("CREATE TABLE draft_photo(owner TEXT NOT NULL REFERENCES draft(id) ON DELETE CASCADE, id TEXT NOT NULL, body BLOB NOT NULL, PRIMARY KEY(owner,id))");
            db.Exec("PRAGMA user_version=3");
        }
        static bool NeedsV4(Draft d) { return d.IsLetter || !string.IsNullOrEmpty(d.PendingTag); }
        void EnableLetters() {
            var version=db.Scalar("PRAGMA user_version");
            if(version=="4" || version=="5")return;
            EnableMedia();
            // An older client ignores unknown JSON fields. Fail closed before opening this space.
            db.Exec("PRAGMA user_version=4");
        }
        void EnableDraftFields(Draft d) {
            if(NeedsV4(d)) EnableLetters();
            else if(d.Photos.Count!=0 || d.Tags.Count!=0) EnableMedia();
        }
        static string Digest(byte[] bytes) {
            using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
        }
        static Draft Header(Draft d) {
            Require(d!=null && d.Text!=null && d.Photos!=null && d.Photos.Count<=9);
            var header=new Draft {RequestId=d.RequestId,Text=d.Text,Written=d.Written,Precision=d.Precision,ParentId=d.ParentId,
                Due=d.Due,Zone=d.Zone,Tags=TagRules.Normalize(d.Tags),IsLetter=d.IsLetter,PendingTag=d.PendingTag};
            foreach(var p in d.Photos) {
                Require(p!=null && p.Data!=null && p.Data.Length>0 && p.Data.Length<=20*1024*1024);
                var metadata=new Photo {Id=p.Id,Hash=Digest(p.Data),Size=p.Data.Length,Format=p.Format};
                if(p.Hash!=null) Require(string.Equals(p.Hash,metadata.Hash,StringComparison.OrdinalIgnoreCase));
                header.Photos.Add(metadata);
            }
            ValidateMedia(header.Photos,header.Tags);
            return header;
        }
        static void ValidateMedia(List<Photo> photos,List<string> tags) {
            Require(tags!=null && tags.SequenceEqual(TagRules.Normalize(tags)));
            Require(photos!=null && photos.Count<=9);
            var seen=new HashSet<string>();
            foreach(var p in photos) {
                Require(p!=null && p.Data==null && seen.Add(p.Id));
                CheckId(p.Id);
                Require(p.Hash!=null && p.Hash.Length==64 && p.Hash.All(c=>"0123456789ABCDEF".Contains(c)));
                Require(p.Size>0 && p.Size<=20*1024*1024 && (p.Format=="png" || p.Format=="jpg"));
            }
        }
        static string BlobKey(bool draft,string owner,Photo p) {
            return (draft?"draft-photo/":"photo/")+owner+"/"+p.Id+"/"+p.Hash;
        }
        static void VerifyImage(Photo p,byte[] bytes) {
            Require(bytes!=null && bytes.Length==p.Size && Digest(bytes)==p.Hash && PhotoCodec.Import(bytes).Format==p.Format);
        }
        void StoreBlob(bool draft,string owner,Photo p,byte[] bytes) {
            VerifyImage(p,bytes);
            var key=BlobKey(draft,owner,p);
            byte[] body=vault.Seal(key,bytes);
            if(draft) db.Exec("INSERT INTO draft_photo(owner,id,body) VALUES(?,?,?)",owner,p.Id,body);
            else db.Exec("INSERT INTO photo(owner,id,body,preview) VALUES(?,?,?,?)",owner,p.Id,body,
                vault.Seal(key+"/preview",PhotoCodec.Thumbnail(bytes)));
        }
        void SyncDraftPhotos(string key,List<Photo> metadata,List<Photo> input) {
            if(db.Scalar("PRAGMA user_version")=="2")return;
            var prior=new HashSet<string>();
            db.Query("SELECT id FROM draft_photo WHERE owner=?",row=>prior.Add(Sqlite.Text(row,0)),key);
            for(int i=0;i<metadata.Count;i++) {
                var p=metadata[i];
                if(!prior.Remove(p.Id)) StoreBlob(true,key,p,input[i].Data);
                else ReadBlob(true,key,p,false); // reject collisions and missing or damaged bytes
            }
            foreach(var id in prior) db.Exec("DELETE FROM draft_photo WHERE owner=? AND id=?",key,id);
        }
        byte[] ReadBlob(bool draft,string owner,Photo p,bool thumbnail) {
            string query=draft?"SELECT body FROM draft_photo":thumbnail?"SELECT preview FROM photo":"SELECT body FROM photo";
            string key=BlobKey(draft,owner,p)+(thumbnail?"/preview":"");
            byte[] bytes=null;
            db.Query(query+" WHERE owner=? AND id=?",row=>bytes=vault.Open<byte[]>(key,Sqlite.Blob(row,0)),owner,p.Id);
            Require(bytes!=null && (thumbnail || (bytes.Length==p.Size && Digest(bytes)==p.Hash)));
            return bytes;
        }
        public byte[] ReadPhoto(string entryId,string photoId,bool thumbnail) {
            Photo p=Need(entryId).Photos.SingleOrDefault(item=>item.Id==photoId);
            Require(p!=null);
            return ReadBlob(false,entryId,p,thumbnail);
        }
    }
}
