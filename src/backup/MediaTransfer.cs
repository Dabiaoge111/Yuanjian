using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Yuanjian {
    public sealed partial class JournalStore {
        const int MetaLimit=128*1024*1024;
        List<object> ExportMedia(string folder,IEnumerable<Entry> entries) {
            var resources=new List<object>();
            foreach(var e in entries) {
                CheckId(e.Id);
                ValidateMedia(e.Photos,e.Tags);
                foreach(var p in e.Photos) {
                    Directory.CreateDirectory(Path.Combine(folder,"resources"));
                    string path="resources/"+(resources.Count+1).ToString("D8",System.Globalization.CultureInfo.InvariantCulture)+"."+p.Format;
                    WriteNew(Path.Combine(folder,path),ReadBlob(false,e.Id,p,false));
                    resources.Add(new {EntryId=e.Id,PhotoId=p.Id,Path=path});
                }
            }
            return resources;
        }
        public void Backup(string file,string password) {
            string temp=file+"."+NewId()+".tmp";
            try {
                db.Atomic(false,delegate {
                    Snapshot data=SnapshotAll();
                    Validate(data);
                    Archive.WriteMedia(temp,password,writer=>{
                        var json=JournalCodec.Encode(data);
                        try {
                            Require(json.Length<=MetaLimit);
                            writer.Write(json.Length);
                            writer.Write(json);
                        } finally {Array.Clear(json,0,json.Length);}
                        foreach(var e in data.Entries.AsEnumerable().Reverse())
                            foreach(var p in e.Photos) writer.Write(ReadBlob(false,e.Id,p,false));
                        foreach(var d in data.Drafts.OrderBy(item=>item.Key,StringComparer.Ordinal))
                            foreach(var p in d.Value.Photos) writer.Write(ReadBlob(true,d.Key,p,false));
                    });
                });
                File.Move(temp,file);
            } finally {if(File.Exists(temp))File.Delete(temp);}
        }
        static Snapshot Manifest(byte[] plain,bool streaming) {
            try {
                Snapshot data=JournalCodec.Decode<Snapshot>(plain);
                Validate(data);
                Require(streaming ? data.Version>=2 : data.Version==1);
                return data;
            } finally {Array.Clear(plain,0,plain.Length);}
        }
        Snapshot ReadSnapshot(string file,string password,bool restore) {
            Snapshot result=null;
            if(!Archive.ReadMedia(file,password,reader=>{
                int size=reader.ReadInt32();
                Require(size>0 && size<=MetaLimit);
                result=Manifest(reader.ReadBytes(size),true);
                Apply(result,reader,restore);
            })) {
                result=Manifest(Archive.Read(file,password),false);
                if(restore)Apply(result,null,true);
            }
            return result;
        }
        void Apply(Snapshot data,BinaryReader reader,bool restore) {
            if(restore)
                foreach(var digest in data.Retired) db.Exec("INSERT OR IGNORE INTO retired(request) VALUES(?)",digest);
            foreach(var e in data.Entries.AsEnumerable().Reverse()) {
                if(restore) {
                    db.Exec("DELETE FROM retired WHERE request=?",JournalCodec.Hash(e.RequestId));
                    Insert(e);
                }
                foreach(var p in e.Photos) {
                    byte[] image=reader.ReadBytes(p.Size);
                    if(restore)StoreBlob(false,e.Id,p,image);
                    else VerifyImage(p,image);
                }
            }
            foreach(var item in data.Drafts.OrderBy(pair=>pair.Key,StringComparer.Ordinal)) {
                Draft draft=item.Value;
                if(restore) {
                    db.Exec("DELETE FROM retired WHERE request=?",JournalCodec.Hash(draft.RequestId));
                    ValidateDraft(item.Key,draft);
                    EnableDraftFields(draft);
                    db.Exec("INSERT INTO draft(id,body) VALUES(?,?)",item.Key,vault.Seal("draft/"+item.Key,draft));
                }
                foreach(var p in draft.Photos) {
                    byte[] image=reader.ReadBytes(p.Size);
                    if(restore)StoreBlob(true,item.Key,p,image);
                    else VerifyImage(p,image);
                }
            }
        }
        public void Restore(string file,string password) {
            db.Atomic(true,delegate {
                if(db.Scalar("SELECT id FROM original LIMIT 1")!=null || db.Scalar("SELECT id FROM draft LIMIT 1")!=null)
                    throw new InvalidOperationException("当前资料库含有记录或草稿，不能覆盖。请选择空库恢复。");
                ReadSnapshot(file,password,true);
            });
        }
    }
}
