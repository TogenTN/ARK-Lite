using System.IO;
using System.Security.Cryptography;
using ArkLite;
using ArkLite.Delta;

internal static partial class Program
{
    // Compare output from different builds using the same local manifest history.
    // Only the temporary fixture receives writes, even when reading the real catalog.
    static void Compatibility27(string root,string? steam)
    {
        void Inspect(string label,PatchSet plan){
            string scratch=Fixture(root);
            try{
                foreach(var file in new[]{plan.Before,plan.After}){
                    string name=Path.Combine(scratch,file.Build+".bin");
                    string id=PatchIndex.Id(file);
                    Assert(PatchIndex.Save(name,file)==id,"serialized index body");
                    Assert(PatchIndex.Id(PatchIndex.Read(name,id))==id,"loaded index body");
                    using var input=File.OpenRead(name);
                    Console.WriteLine($"{label} {file.Build} {id} {Convert.ToHexString(SHA256.HashData(input))}");
                }
                Console.WriteLine($"{label} {plan.Changes.Length} {plan.Peak} {plan.Network} {plan.Reuse} {plan.Units}");
                foreach(var edit in plan.Changes)
                    Console.WriteLine($"{edit.Name} {edit.Expansion} {edit.Transient} {edit.Retained} {(edit.Delta==null?"-":Convert.ToHexString(edit.Delta.Seal))}");
            }finally{EndFixture(root,scratch);}
        }
        using(var simple=new Case27(root))Inspect("simple",simple.Set);
        using(var wide=new Case27(root,wide:true))Inspect("wide",wide.Set);
        if(steam!=null){
            var (_,old,latest)=History27(steam);
            Inspect("steam",PatchSet.Compare(old,latest,f=>f.Length));
        }
        Console.WriteLine("PASS index and patch layout compatibility probe");
    }
}
