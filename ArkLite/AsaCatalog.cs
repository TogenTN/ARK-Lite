namespace ArkLite;

// Offline size and download estimates from Steam build 27640054. The installer re-reads manifests.
internal static class AsaCatalog
{
    internal const string Exe=@"ShooterGame\Binaries\Win64\ArkAscended.exe";
    internal static readonly Pack[] Packs=[
        Map(AsaInstall.Base,230173663512,211708371840),Map(2827030,8792149507,8504227216),
        Map(2849450,5931134184,5833299056),Map(3059650,6781798664,6711341872),
        Map(3349320,5323180022,5207429136),Map(3483400,8480598713,7879908544),
        Map(3675020,12025454661,11564504864),Map(3583650,38297100002,34161853760),
        Map(3982310,19102074705,18375233424),Map(4558470,17703189075,17283531936),
        Map(4558490,25445263418,22094406112)
    ];
    static Pack Map(uint depot,long size,long network)
    {
        uint dlc=depot==AsaInstall.Base?0:depot;
        var title=dlc==0?"The Island":new AsaDepot(depot,0,size,dlc).Map??throw new ArgumentException();
        return new(depot,dlc,title,0,0,size/(double)Storage.GiB,network/(double)Storage.GiB,0,0,0,Ascended:true);
    }
    internal static Selection Pick(IEnumerable<uint> ids)=>new(Branch.Public,PackMode.Fast,ids.ToArray(),true);
}
