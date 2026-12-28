using System.IO;
using ArkLite;
internal static partial class Program
{
    static void CheckIndex(string root)
    {
        string file=Path.Combine(root,"wof-"+Guid.NewGuid().ToString("N")+".uasset");
        var data=new byte[1048682]; new Random(7).NextBytes(data.AsSpan(0,10000));File.WriteAllBytes(file,data);
        try{
            var idx=new DirectoryIndex();
            void Check(){
                if(!idx.List(root))throw new IOException("directory query failed");
                var i=idx.Items.Single(x=>x.Name==Path.GetFileName(file));
                using var handle=File.OpenRead(file);
                Console.WriteLine($"{Storage.Mode(file)} / allocated={Storage.Allocated(file)} / {i} / {Storage.Identify(handle.SafeFileHandle)}");
            }
            Check();
            foreach(var m in Catalog.Modes){
                using(var s=File.OpenRead(file))Storage.Pack(s.SafeFileHandle,m);
                Check();
                using(var s=File.OpenRead(file))Storage.Restore(s.SafeFileHandle);
            }
            Check();
        } finally {File.Delete(file);}
    }
}
