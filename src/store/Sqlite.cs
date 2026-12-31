using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Yuanjian {
    // UTF-16 bindings for Windows' built-in SQLite. No caller-controlled SQL fragments.
    internal sealed class Sqlite : IDisposable {
        const string Lib = "winsqlite3.dll";
        const CallingConvention CC = CallingConvention.Cdecl;
        [DllImport(Lib, CallingConvention=CC, CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int sqlite3_open16(string file, out IntPtr db);
        [DllImport(Lib, CallingConvention=CC)] static extern int sqlite3_close(IntPtr db);
        [DllImport(Lib, CallingConvention=CC, CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int bytes, out IntPtr statement, IntPtr tail);
        [DllImport(Lib, CallingConvention=CC, CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int sqlite3_bind_text16(IntPtr stmt, int idx, string value, int bytes, IntPtr free);
        [DllImport(Lib, CallingConvention=CC)]
        static extern int sqlite3_bind_blob(IntPtr stmt, int idx, byte[] value, int bytes, IntPtr free);
        [DllImport(Lib, CallingConvention=CC)] static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Lib, CallingConvention=CC)] static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Lib, CallingConvention=CC)] static extern int sqlite3_column_bytes(IntPtr stmt, int idx);
        [DllImport(Lib, CallingConvention=CC)] static extern IntPtr sqlite3_column_blob(IntPtr stmt, int idx);
        [DllImport(Lib, CallingConvention=CC)] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int idx);

        IntPtr db;
        static void Check(int result) {
            if(result != 0) throw new IOException("本机存储操作失败 (" + result + ")，请检查磁盘空间与文件权限后重试。");
        }
        internal Sqlite(string file) {
            try {
                Check(sqlite3_open16(file, out db));
                Exec("PRAGMA busy_timeout=2000");
                Exec("PRAGMA temp_store=MEMORY");
                Exec("PRAGMA foreign_keys=ON");
                Exec("PRAGMA secure_delete=ON");
                Exec("PRAGMA synchronous=FULL");
                Exec("PRAGMA trusted_schema=OFF");
                Atomic(true, delegate {
                    var version = Scalar("PRAGMA user_version");
                    if(version == "2" || version == "3" || version == "4" || version == "5") return;
                    if(version == "0" && Scalar("SELECT name FROM sqlite_master LIMIT 1") == null) {
                        Exec("CREATE TABLE original(id TEXT PRIMARY KEY NOT NULL, request TEXT UNIQUE NOT NULL, body BLOB NOT NULL)");
                        Exec("CREATE TRIGGER immutable BEFORE UPDATE ON original BEGIN SELECT RAISE(ABORT,'immutable'); END");
                        Exec("CREATE TABLE detail(id TEXT PRIMARY KEY REFERENCES original(id) ON DELETE CASCADE, body BLOB NOT NULL)");
                        Exec("CREATE TABLE draft(id TEXT PRIMARY KEY NOT NULL, body BLOB NOT NULL)");
                    } else if(version != "1")
                        throw new InvalidDataException("本地存储版本不兼容。");
                    // v1 -> v2. Keep only request digests, never deleted content or entry IDs.
                    Exec("CREATE TABLE retired(request TEXT PRIMARY KEY NOT NULL)");
                    Exec("CREATE TRIGGER retire AFTER DELETE ON original BEGIN INSERT INTO retired(request) VALUES(OLD.request); END");
                    Exec("PRAGMA user_version=2");
                });
            }
            catch { Dispose(); throw; }
        }

        internal static string Text(IntPtr stmt, int i) {
            return Marshal.PtrToStringUni(sqlite3_column_text16(stmt, i));
        }
        internal static byte[] Blob(IntPtr stmt, int i) {
            int n = sqlite3_column_bytes(stmt, i);
            var p = sqlite3_column_blob(stmt, i);
            if(n <= 0 || p == IntPtr.Zero) throw new InvalidDataException("记录不完整。");
            var bytes = new byte[n];
            Marshal.Copy(p, bytes, 0, n);
            return bytes;
        }
        internal string Scalar(string sql, params object[] args) {
            string result = null;
            Query(sql, row => { result = Text(row, 0); }, args);
            return result;
        }
        internal void Exec(string sql, params object[] args) { Query(sql, null, args); }
        internal void Query(string sql, Action<IntPtr> read, params object[] args) {
            lock(this) {
                if(db == IntPtr.Zero) throw new ObjectDisposedException("Journal");
                IntPtr stmt;
                Check(sqlite3_prepare16_v2(db, sql, -1, out stmt, IntPtr.Zero));
                try {
                    var copy = new IntPtr(-1);
                    for(int i=0; i<args.Length; ++i) {
                        var b = args[i] as byte[];
                        if(b != null) Check(sqlite3_bind_blob(stmt, i+1, b, b.Length, copy));
                        else Check(sqlite3_bind_text16(stmt, i+1, (string)args[i], -1, copy));
                    }
                    int code;
                    while((code = sqlite3_step(stmt)) == 100) if(read != null) read(stmt);
                    if(code != 101) Check(code);
                }
                finally { sqlite3_finalize(stmt); }
            }
        }
        internal void Atomic(bool write, Action action) {
            lock(this) {
                Exec(write ? "BEGIN IMMEDIATE" : "BEGIN");
                try { action(); Exec("COMMIT"); }
                catch {
                    try { Exec("ROLLBACK"); } catch (IOException) { /* SQLITE_FULL may auto-rollback */ }
                    throw;
                }
            }
        }
        public void Dispose() {
            lock(this) {
                if(db != IntPtr.Zero) {
                    Check(sqlite3_close(db));
                    db = IntPtr.Zero;
                }
            }
        }
    }
}
