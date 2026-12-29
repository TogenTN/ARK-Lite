using System.IO;
using System.Runtime.InteropServices;
using ArkLite;

internal static partial class Program
{
    // Actual shell links, confined to an isolated test directory. No sign-in registration.
    static void LoginChecks(string root)
    {
        string dir=Fixture(root);
        try{
            var startup=Path.Combine(dir,"Тест автозапуска 登录");
            string Fake(string folder){
                string exe=Path.Combine(dir,folder,"ArkLite.exe");
                Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
                File.WriteAllText(exe,"placeholder, never executed");return exe;
            }
            string path=Fake("ARK Lite версия 1 测试");
            var a=new LoginStart(startup,path);
            var before=a.Read();
            Assert(before.State==LoginState.Off&&!Directory.Exists(startup),"no write on settings read");
            a.Change(before);
            var on=a.Read();
            Assert(on.State==LoginState.On&&on.Identity.HasValue,"real shortcut created");
            Assert(Directory.GetFiles(startup).SequenceEqual([a.Shortcut]),"only a normal shell shortcut");
            Assert(new LoginStart(startup,path).Read()==on,"read after restart");
            // WScript.Shell.CreateShortcut can silently open an empty shortcut if
            // the path contains characters outside the system ANSI code page.
            // Read the existing link through the Unicode Shell automation API.
            object shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true)!)!;
            object? folder=null,item=null,link=null;
            try{
                folder=((dynamic)shell).NameSpace(startup);
                item=((dynamic)folder).ParseName(Path.GetFileName(a.Shortcut));
                link=((dynamic)item).GetLink;
                dynamic record=link;
                Assert((string)record.Arguments==LoginStart.Argument,"only launcher startup argument");
                Assert(string.Equals((string)record.Path,path,StringComparison.OrdinalIgnoreCase)&&
                    string.Equals((string)record.WorkingDirectory,Path.GetDirectoryName(path),StringComparison.OrdinalIgnoreCase),
                    "startup links to the exact chosen launcher and working directory");
            }finally{
                if(link!=null)Marshal.FinalReleaseComObject(link);
                if(item!=null)Marshal.FinalReleaseComObject(item);
                if(folder!=null)Marshal.FinalReleaseComObject(folder);
                Marshal.FinalReleaseComObject(shell);
            }
            Rejected(()=>a.Change(before),"reject a stale click");
            var b=new LoginStart(startup,Fake("ARK Lite 2"));
            Assert(b.Read().State==LoginState.OtherVersion&&a.Read()==on,"old version preserved on read");
            b.Change(b.Read());
            Assert(b.Read().State==LoginState.On&&a.Read().State==LoginState.OtherVersion,"explicit migration");
            Rejected(()=>a.Change(on),"old view cannot remove new version");
            var enabled=b.Read();
            b.Change(enabled);
            Assert(!Directory.EnumerateFileSystemEntries(startup).Any()&&b.Read().State==LoginState.Off,"off removes only the owned shortcut");
            File.WriteAllText(b.Shortcut,"untouched");
            Rejected(()=>b.Change(enabled),"do not remove a replaced link");
            Assert(b.Read().State==LoginState.Conflict,"name collision is visible");
            Rejected(()=>b.Change(b.Read()),"never replace an unrelated link");
            Assert(File.ReadAllText(b.Shortcut)=="untouched","foreign link preserved");
            Assert(new LoginStart("",path).Read().State==LoginState.Unavailable,"empty folder refused");
            Assert(new LoginStart(startup,Path.Combine(dir,"Tests.exe")).Read().State==LoginState.Unavailable,"unrelated target refused");
            Console.WriteLine("PASS "+checks+" login shortcut checks");
        }finally{EndFixture(root,dir);}
    }
}
