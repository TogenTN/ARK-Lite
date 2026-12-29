using System.Diagnostics;
using System.IO;
using ArkLite;
using ArkLite.Delta;

internal static partial class Program
{
    static void Delivery27(string root,Job job)
    {
        foreach(var point in new[]{"after-move","after-recipe"}){
            using var x=new Case27(root);
            var staged=new Library(Path.Combine(x.Lib.Root,"delivery"),AsaInstall.Id);
            Directory.CreateDirectory(staged.Apps);
            var worker=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Directory.GetCurrentDirectory()};
            worker.ArgumentList.Add("worker27");worker.ArgumentList.Add(Path.GetFileName(x.Lib.Root)[8..]);
            worker.ArgumentList.Add(x.Acf);worker.ArgumentList.Add(point);
            using var child=Process.Start(worker)??throw new IOException();
            if(!child.WaitForExit(90000))throw new TimeoutException();
            Assert(child.ExitCode==(point=="after-move"?83:84),"fresh-install process ended at requested step");
            Assert(AsaDelivery.Pending(staged)&&!File.Exists(staged.Acf)&&!Directory.Exists(staged.Stage),"ready for local verification");
            Assert(!AsaDelivery.Pending(staged.For(Catalog.App))&&!AsaDelivery.Pending(x.Lib),"scope recovery to orphaned ASA payload only");
            Assert(AsaDelivery.FindPending([staged.For(Catalog.App)])==staged,"fresh handoff detected on startup");
            Assert(AsaDelivery.FindPending([staged,x.Lib])==null,"startup will not register the game twice");
            void Recover()=>AsaDelivery.Resume(staged,job,()=>{});
            string exe=Path.Combine(staged.Game,AsaCatalog.Exe);
            byte[] bytes=File.ReadAllBytes(exe);var time=File.GetLastWriteTimeUtc(exe);
            File.WriteAllBytes(exe,new byte[bytes.Length]);File.SetLastWriteTimeUtc(exe,time);
            Rejected(Recover,"same length and time, incorrect hash");
            File.WriteAllBytes(exe,bytes);File.SetLastWriteTimeUtc(exe,time);
            var userFile=Path.Combine(staged.Game,"unrelated.txt");
            File.WriteAllText(userFile,"other");
            Rejected(Recover,"foreign files in pending installation");
            File.Move(userFile,Path.Combine(x.Lib.Root,"unrelated.txt"));
            var descriptor=Directory.GetFiles(staged.Work,"*.acf.tmp").Single();
            var content=File.ReadAllBytes(descriptor);
            File.AppendAllText(descriptor,"junk");
            Rejected(Recover,"modified pending ACF");File.WriteAllBytes(descriptor,content);
            File.WriteAllText(staged.Acf,"a different Steam operation");
            Rejected(Recover,"external installation cannot be overwritten");
            Assert(File.ReadAllText(staged.Acf)=="a different Steam operation","external data preserved");
            File.Move(staged.Acf,Path.Combine(x.Lib.Root,"other.acf"));
            using(var cancel=new Job(_=>{})){
                cancel.Cancel();
                try{AsaDelivery.Resume(staged,cancel,()=>{});throw new Exception("cancel missed");}
                catch(OperationCanceledException){}
            }
            Assert(AsaDelivery.Pending(staged)&&!File.Exists(staged.Acf),"cancelled handoff can be resumed");
            Recover();
            var install=AsaInstall.Read(staged)!;
            Assert(install.Ready&&PatchIndex.Matches(x.Set.After,install)&&!File.Exists(staged.Recipe),"recovered installation and metadata");
            Assert(File.ReadAllBytes(staged.Acf).SequenceEqual(content)&&!AsaDelivery.Pending(staged),"exact authorized record");
            Rejected(Recover,"one-time registration");
            foreach(var f in x.Set.After.Files)PatchTransaction.Verify(Path.Combine(staged.Game,f.Name),f,null,default);
            Assert(PatchLedger.Digest(x.Lib.Acf)==x.Acf,"unrelated game untouched");
            Console.WriteLine("PASS child terminated during fresh installation "+point);
        }
    }
}
