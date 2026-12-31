using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Yuanjian {
    // v1: magic[8] | random salt[16] | IV[16] | AES-256-CBC ciphertext | HMAC-SHA256[32].
    // PBKDF2-SHA256 derives separate encryption and MAC keys. Authenticate before decrypting.
    internal static partial class Archive {
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("YJBAK001");
        const int Header = 40, Tag = 32, Limit = 128 * 1024 * 1024;
        const string Error = "备份口令不正确、文件已损坏或版本不兼容。";
        [DllImport("bcrypt.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int BCryptOpenAlgorithmProvider(out IntPtr handle, string algorithm, string implementation, int flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptDeriveKeyPBKDF2(IntPtr handle, byte[] password, int len, byte[] salt, int saltLen,
            ulong iterations, [Out] byte[] output, int outputLen, int flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptCloseAlgorithmProvider(IntPtr handle, int flags);

        static void Derive(string password, byte[] salt, byte[] encryption, byte[] auth) {
            if(string.IsNullOrWhiteSpace(password)) throw new ArgumentException("请设置独立备份口令。");
            byte[] pass = JournalCodec.Utf8.GetBytes(password);
            var keys = new byte[64];
            IntPtr alg = IntPtr.Zero;
            try {
                if(BCryptOpenAlgorithmProvider(out alg, "SHA256", null, 8) != 0 ||
                   BCryptDeriveKeyPBKDF2(alg, pass, pass.Length, salt, salt.Length, 600000, keys, keys.Length, 0) != 0)
                    throw new CryptographicException("无法使用系统口令派生功能。");
                Buffer.BlockCopy(keys, 0, encryption, 0, 32);
                Buffer.BlockCopy(keys, 32, auth, 0, 32);
            } finally {
                if(alg != IntPtr.Zero) BCryptCloseAlgorithmProvider(alg, 0);
                Array.Clear(keys, 0, keys.Length);
                Array.Clear(pass, 0, pass.Length);
            }
        }
        public static byte[] Transform(byte[] input, string password, bool encrypt) {
            var salt = new byte[16];
            var iv = new byte[16];
            var key = new byte[32];
            var auth = new byte[32];
            if(encrypt) {
                if(input.Length > Limit) throw new InvalidDataException("备份数据超过 128 MiB。");
                using(var rng = RandomNumberGenerator.Create()) { rng.GetBytes(salt); rng.GetBytes(iv); }
            } else {
                if(input.Length < Header+16+Tag || (input.Length-Header-Tag)%16 != 0 || input.Length > Header+Limit+16+Tag)
                    throw new InvalidDataException(Error);
                for(int i=0; i<Magic.Length; i++) if(input[i]!=Magic[i]) throw new InvalidDataException(Error);
                Buffer.BlockCopy(input, 8, salt, 0, 16);
                Buffer.BlockCopy(input, 24, iv, 0, 16);
            }
            try {
                Derive(password, salt, key, auth);
                using(var hmac = new HMACSHA256(auth))
                using(var aes = Aes.Create()) {
                    aes.Mode=CipherMode.CBC;
                    aes.Padding=PaddingMode.PKCS7;
                    if(encrypt) {
                        byte[] cipher;
                        using(var enc = aes.CreateEncryptor(key, iv)) cipher = enc.TransformFinalBlock(input, 0, input.Length);
                        byte[] output = new byte[Header + cipher.Length + Tag];
                        Buffer.BlockCopy(Magic, 0, output, 0, 8);
                        Buffer.BlockCopy(salt, 0, output, 8, 16);
                        Buffer.BlockCopy(iv, 0, output, 24, 16);
                        Buffer.BlockCopy(cipher, 0, output, Header, cipher.Length);
                        Buffer.BlockCopy(hmac.ComputeHash(output, 0, output.Length-Tag), 0, output, output.Length-Tag, Tag);
                        return output;
                    }
                    var tag = hmac.ComputeHash(input, 0, input.Length-Tag);
                    int diff = 0;
                    for(int i=0; i<Tag; ++i) diff |= tag[i] ^ input[input.Length-Tag+i];
                    if(diff != 0) throw new InvalidDataException(Error);
                    using(var dec = aes.CreateDecryptor(key, iv)) return dec.TransformFinalBlock(input, Header, input.Length-Header-Tag);
                }
            } finally {
                Array.Clear(key, 0, key.Length);
                Array.Clear(auth, 0, auth.Length);
            }
        }
        public static byte[] Read(string file, string password) {
            using(var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                if(fs.Length > Header+Limit+16+Tag) throw new InvalidDataException(Error);
                using(var reader = new BinaryReader(fs))
                    return Transform(reader.ReadBytes((int)fs.Length), password, false);
            }
        }
    }
}
