using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Yuanjian {
    // v2 authenticates the entire framed stream before any decryption. Only metadata
    // uses JSON. Each photo is streamed in manifest order, never serialized as numbers.
    internal static partial class Archive {
        static readonly byte[] MediaMagic=Encoding.ASCII.GetBytes("YJBAK002");
        static void WithKeys(string password,byte[] salt,Action<byte[],byte[]> action) {
            var key=new byte[32];
            var auth=new byte[32];
            try { Derive(password,salt,key,auth); action(key,auth); }
            finally { Array.Clear(key,0,key.Length); Array.Clear(auth,0,auth.Length); }
        }
        public static void WriteMedia(string path,string password,Action<BinaryWriter> write) {
            var salt=new byte[16];
            var iv=new byte[16];
            using(var rng=RandomNumberGenerator.Create()) {rng.GetBytes(salt);rng.GetBytes(iv);}
            WithKeys(password,salt,delegate(byte[] key,byte[] auth) {
                using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
                using(var mac=new HMACSHA256(auth))
                using(var aes=Aes.Create()) {
                    file.Write(MediaMagic,0,8); file.Write(salt,0,16); file.Write(iv,0,16);
                    using(var enc=aes.CreateEncryptor(key,iv))
                    using(var cipher=new CryptoStream(file,enc,CryptoStreamMode.Write,true))
                    using(var writer=new BinaryWriter(cipher,Encoding.UTF8,true)) {
                        write(writer);
                        writer.Flush();
                        cipher.FlushFinalBlock();
                    }
                    file.Position=0;
                    byte[] tag=mac.ComputeHash(file);
                    file.Write(tag,0,tag.Length);
                    file.Flush(true);
                }
            });
        }
        sealed class Payload : Stream {
            readonly Stream source;
            public Payload(Stream file) { source=file; }
            public override int Read(byte[] buffer,int offset,int count) {
                return source.Read(buffer,offset,(int)Math.Min(count,source.Length-Tag-source.Position));
            }
            public override bool CanRead {get{return true;}}
            public override bool CanSeek {get{return false;}}
            public override bool CanWrite {get{return false;}}
            public override long Length {get{return source.Length-Tag;}}
            public override long Position {get{return source.Position;}set{throw new NotSupportedException();}}
            public override void Flush() {}
            public override long Seek(long offset,SeekOrigin origin) {throw new NotSupportedException();}
            public override void SetLength(long n) {throw new NotSupportedException();}
            public override void Write(byte[] bytes,int offset,int n) {throw new NotSupportedException();}
        }
        public static bool ReadMedia(string path,string password,Action<BinaryReader> read) {
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var reader=new BinaryReader(file)) {
                if(file.Length<Header+Tag+16 || (file.Length-Header-Tag)%16!=0) throw new InvalidDataException(Error);
                foreach(byte expected in MediaMagic) if(reader.ReadByte()!=expected) return false;
                byte[] salt=reader.ReadBytes(16),iv=reader.ReadBytes(16);
                WithKeys(password,salt,delegate(byte[] key,byte[] auth) {
                    file.Position=0;
                    using(var payload=new Payload(file))
                    using(var mac=new HMACSHA256(auth))
                    using(var aes=Aes.Create()) {
                        var tag=mac.ComputeHash(payload);
                        int diff=0;
                        foreach(byte expected in tag) diff|=expected^reader.ReadByte();
                        if(diff!=0)throw new InvalidDataException(Error);
                        file.Position=Header;
                        using(var dec=aes.CreateDecryptor(key,iv))
                        using(var cipher=new CryptoStream(payload,dec,CryptoStreamMode.Read))
                        using(var plain=new BinaryReader(cipher)) {
                            read(plain);
                            if(cipher.ReadByte()!=-1) throw new InvalidDataException(Error);
                        }
                    }
                });
                return true;
            }
        }
    }
}
