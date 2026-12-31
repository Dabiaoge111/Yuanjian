using System;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Yuanjian {
    // Keep serialization and domain hashes independent of the Windows key provider.
    internal static class JournalCodec {
        internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static JavaScriptSerializer Json() {
            return new JavaScriptSerializer { MaxJsonLength = 128 * 1024 * 1024, RecursionLimit = 24 };
        }
        public static byte[] Encode(object value) { return Utf8.GetBytes(Json().Serialize(value)); }
        public static T Decode<T>(byte[] bytes) { return Json().Deserialize<T>(Utf8.GetString(bytes)); }
        public static string Hash(string text) {
            byte[] buffer = Utf8.GetBytes(text);
            try {
                using(var sha = SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(buffer)).Replace("-", "").ToLowerInvariant();
            } finally { Array.Clear(buffer, 0, buffer.Length); }
        }
    }

    internal interface IVault {
        byte[] Seal(string key, object value);
        T Open<T>(string key, byte[] blob);
    }

    internal sealed class WindowsVault : IVault {
        private static byte[] Context(string key) {
            return JournalCodec.Utf8.GetBytes("Yuanjian.v1/" + key);
        }
        public byte[] Seal(string key, object value) {
            if(value is byte[]) return ProtectedData.Protect((byte[])value, Context(key), DataProtectionScope.CurrentUser);
            var plain = JournalCodec.Encode(value);
            try { return ProtectedData.Protect(plain, Context(key), DataProtectionScope.CurrentUser); }
            finally { Array.Clear(plain, 0, plain.Length); }
        }
        public T Open<T>(string key, byte[] blob) {
            var plain = ProtectedData.Unprotect(blob, Context(key), DataProtectionScope.CurrentUser);
            if(typeof(T)==typeof(byte[])) return (T)(object)plain;
            try { return JournalCodec.Decode<T>(plain); }
            finally { Array.Clear(plain, 0, plain.Length); }
        }
    }
}
