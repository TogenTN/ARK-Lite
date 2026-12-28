using System.IO;
using System.Security.Cryptography;
using System.Diagnostics;
using SteamKit2;
using ArkLite;

internal static partial class Program
{
    static void Sample(string steam,string root,int n)
    {
        var game=Path.Combine(steam,"steamapps","common","ARK");
        var acf=KeyValue.LoadFromString(File.ReadAllText(Path.Combine(steam,"steamapps","appmanifest_346110.acf")))!;
        var rand=new Random(1025);
        var modes=new[]{PackMode.Fast,PackMode.Balanced,PackMode.Max};
        foreach(var dep in acf["InstalledDepots"].Children)
        {
            var file=Path.Combine(steam,"depotcache",dep.Name+"_"+dep["manifest"].Value+".manifest");
            if(!File.Exists(file))continue;
            using var fs=File.OpenRead(file);
            var m=DepotManifest.Deserialize(fs);
            var entries=m.Files!.Where(x=>PathRules.Eligible(x.FileName,(long)x.TotalSize)).ToList();
            long eligible=entries.Sum(x=>(long)x.TotalSize);
            long total=(long)m.TotalUncompressedSize;
            Console.WriteLine($"Depot {dep.Name} {total} {(long)m.TotalCompressedSize} {eligible} {entries.Count}");
            if(eligible==0||n==0)continue;
            int count=dep.Name=="346111"?n:Math.Max(48,n/10);
            int index=0, completed=0;
            long start=0, tested=0;
            var times=new double[modes.Length];
            var ratios=new List<double>[] {new(),new(),new()};
            string scratch=Path.Combine(root,"sample-"+Guid.NewGuid().ToString("N")+".tmp");
            var buffer=new byte[1024*1024];
            for(int i=0;i<count;i++){
                if(Storage.Free(root)<340L*1024*1024)throw new Exception("disk");
                long pos=(long)((i+rand.NextDouble())*eligible/count);
                while(index+1<entries.Count && start+(long)entries[index].TotalSize<=pos)start+=(long)entries[index++].TotalSize;
                var f=entries[index];
                string source=PathRules.FileUnder(game,f.FileName);
                if(!File.Exists(source)||new FileInfo(source).Length!=(long)f.TotalSize)continue;
                PathRules.CheckNoLinks(source);
                using var input=File.OpenRead(source);
                int length=(int)Math.Min(input.Length,buffer.Length);
                input.Position=(long)((pos-start)/(double)input.Length*(input.Length-length))/32768*32768;
                input.ReadExactly(buffer,0,length);
                byte[] hash=SHA256.HashData(buffer.AsSpan(0,length));
                try{
                    using(var write=File.Open(scratch,FileMode.CreateNew,FileAccess.Write))write.Write(buffer,0,length);
                    for(int j=0;j<modes.Length;j++){
                        using var temp=File.Open(scratch,FileMode.Open,FileAccess.Read,FileShare.Read);
                        var sw=Stopwatch.StartNew();
                        bool pack=Storage.Pack(temp.SafeFileHandle,modes[j]);
                        times[j]+=sw.Elapsed.TotalSeconds;
                        var disk=Storage.Round(Storage.Allocated(scratch),4096);
                        if(!hash.SequenceEqual(SHA256.HashData(temp)))throw new InvalidDataException("hash after pack");
                        if(pack && Storage.Mode(scratch)!=null)Storage.Restore(temp.SafeFileHandle);
                        temp.Position=0;
                        if(!hash.SequenceEqual(SHA256.HashData(temp)))throw new InvalidDataException("hash after restore");
                        ratios[j].Add(disk/(double)length);
                    }
                }finally{if(File.Exists(scratch))File.Delete(scratch);}
                completed++;tested+=length;
                if((i+1)%200==0)Console.WriteLine($" {i+1}/{count}");
            }
            Console.WriteLine($"  samples {completed} bytes {tested}");
            for(int j=0;j<modes.Length;j++){
                double avg=ratios[j].Average(); double se=Math.Sqrt(ratios[j].Average(x=>(x-avg)*(x-avg))/completed);
                Console.WriteLine($"  {modes[j]} {avg:F5} ±{se*2:F5} effective {((total-eligible)+eligible*avg)/Storage.GiB:F3} GiB time {times[j]:F2}");
            }
        }
    }
}
