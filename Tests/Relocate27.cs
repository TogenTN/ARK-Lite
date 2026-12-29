using ArkLite;
using ArkLite.Delta;
using SteamKit2;
using System.IO;
using System.Security.Cryptography;

internal static partial class Program
{
    // Mixed-direction moves, duplicated values, holes, short downloads, shifted
    // block boundaries and cuts inside a reorder. A destination that changed must
    // be a complete authentic target block. Missing data can be fetched later.
    static void Relocate27(string root)
    {
        string temp=Fixture(root);
        var lib=new Library(temp,AsaInstall.Id);
        try{
            Directory.CreateDirectory(lib.Parts);
            using var job=new Job(_=>{});
            long reused=0;int inspected=0;
            for(int seed=0;seed<25;seed++){
                var random=new Random(9471+seed);
                bool stress=seed==24;
                byte[] Data(int i){
                    int n=stress?1<<20:random.Next(2000,124000);
                    var a=new byte[n];if(i%11!=1)random.NextBytes(a);return a;
                }
                var pool=Enumerable.Range(0,stress?80:47).Select(Data).ToArray();
                int[] prior=Enumerable.Range(0,pool.Length-3).ToArray();
                if(!stress){prior[5]=1;prior[23]=10;}
                int[] after=prior.ToArray();
                if(stress)Array.Reverse(after);
                else{
                    random.Shuffle(after);
                    if(seed%3==0)after[14]=pool.Length-1;
                    if(seed%4==1)after=after.Skip(4).ToArray();
                    if(seed%5==1)after=[..after,11,24,pool.Length-2];
                }
                Payload Build(int[] order){
                    long length=0;var parts=new List<DepotManifest.ChunkData>();
                    using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
                    foreach(int i in order){
                        var bytes=pool[i];
                        parts.Add(new(SHA1.HashData(bytes),0,(ulong)length,(uint)bytes.Length,(uint)bytes.Length));
                        hash.AppendData(bytes);length+=bytes.Length;
                    }
                    return new(AsaInstall.Base,Case27.Pack,length,hash.GetHashAndReset(),parts.ToArray());
                }
                var old=Build(prior);var target=Build(after);
                string name=Path.Combine(lib.Parts,AsaPartial.PartialName(target.Name,Convert.ToHexString(target.Digest)));
                bool sparse=seed%2==1;
                if(sparse)Assert(SparseStream.Create(name),"sparse reordering fixture");
                using var file=new FileStream(name,sparse?FileMode.Open:FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1);
                foreach(var k in prior)file.Write(pool[k]);
                if(!stress&&seed%3!=0)file.SetLength(old.Length*(55+seed)/83);
                if(seed%7==2)Bytes.Write(file,6000,new byte[4901]);
                file.Flush(true);
                var original=new byte[checked((int)file.Length)];Bytes.Read(file,0,original);
                var expected=new HashSet<int>();
                int wait=0;
                try{
                    AsaRelocate.Reuse(file,old,target,lib,()=>{
                        if(++wait==(stress?36:5))throw new Interrupted27();
                    },job);
                    throw new Exception("expected interrupted movement");
                }catch(Interrupted27){}
                void Confirm(){
                    Assert(file.Length==original.Length,"never grow the baseline during migration");
                    int i=0;
                    foreach(var block in target.Chunks){
                        int start=checked((int)block.Offset);
                        int size=checked((int)block.UncompressedLength);
                        if(start>=file.Length)break;
                        int have=(int)Math.Min(size,file.Length-start);
                        var b=new byte[have];Bytes.Read(file,start,b);
                        bool correct=b.AsSpan().SequenceEqual(pool[after[i]]);
                        Assert(correct||b.AsSpan().SequenceEqual(original.AsSpan(start,have)),"write only verified payloads");
                        if(expected.Contains(i))Assert(correct,"do not destroy a verified target on resume");
                        if(correct)expected.Add(i);
                        inspected++;i++;
                    }
                }
                Confirm();
                reused+=AsaRelocate.Reuse(file,old,target,lib,()=>{},job);
                Confirm();
                Assert(expected.Count>0,"a compatible transfer retains data");
                if(!stress&&seed%3==0)Assert(expected.Count>=5,"bounded overlap cache retains both directions");
            }
            Console.WriteLine($"Checked {inspected} block observations in 25 interrupted reorders, {reused} bytes promoted after the stops");
        }finally{EndFixture(root,temp);}
    }
}
