using ArkLite;
internal static partial class Program
{
    static void Check24(string root)
    {
        var folder=Fixture(root);
        try{
            Packages24(folder);
            Lobby24(folder);
            Bench24(folder);
            Compression24(folder).GetAwaiter().GetResult();
        }finally{EndFixture(root,folder);}
        Console.WriteLine("PASS "+checks+" ARK Lite 2.4 assertions.");
    }
}
