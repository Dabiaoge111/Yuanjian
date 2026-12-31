using System;
using System.IO;
using Microsoft.Win32;

namespace Yuanjian
{
    // Shared with the installer. Test calls use a private stand-in for the single Run value.
    public static class LoginStart
    {
        const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run", Name="Yuanjian.P03";
        static string Command(string exe)
        {
            return "\""+Path.GetFullPath(exe)+"\" --silent";
        }
        static string Read(string root,bool test)
        {
            if(test) {
                string path=Path.Combine(root,"login-start.txt");
                return File.Exists(path)?File.ReadAllText(path):null;
            }
            using(var key=Registry.CurrentUser.OpenSubKey(Run))
                return key==null?null:key.GetValue(Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        }
        public static bool Configured(string root,bool test)
        {
            return !String.IsNullOrWhiteSpace(Read(root,test));
        }
        public static bool Enabled(string root,string exe,bool test)
        {
            return String.Equals(Read(root,test),Command(exe),StringComparison.OrdinalIgnoreCase);
        }
        public static void Set(string root,string exe,bool test,bool enabled)
        {
            var command=Command(exe);
            if(enabled && command.Length>260)throw new PathTooLongException();
            if(test) {
                var path=Path.Combine(root,"login-start.txt");
                if(enabled) {Directory.CreateDirectory(root);File.WriteAllText(path,command);}
                else File.Delete(path);
            } else if(enabled) {
                using(var key=Registry.CurrentUser.CreateSubKey(Run))
                    key.SetValue(Name,command,RegistryValueKind.String);
            } else {
                using(var key=Registry.CurrentUser.OpenSubKey(Run,true))
                    if(key!=null)key.DeleteValue(Name,false);
            }
            if(Enabled(root,exe,test)!=enabled)throw new IOException();
        }
        public static void RemoveIfOwned(string root,string exe,bool test)
        {
            if(Enabled(root,exe,test))Set(root,exe,test,false);
        }
    }
}
