namespace ArkLite;

// Size hints are an offline snapshot. Authenticated installation always re-reads the current manifests.
internal static class AsaCatalog
{
    internal const string Exe=@"ShooterGame\Binaries\Win64\ArkAscended.exe";
    internal static readonly Pack[] Packs=[
        Map(AsaInstall.Base,230173663512),Map(2827030,8792149507),Map(2849450,5931134184),
        Map(3059650,6781798664),Map(3349320,5323180022),Map(3483400,8480598713),
        Map(3675020,12025454661),Map(3583650,38297100002),Map(3982310,19102074705),
        Map(4558470,17703189075),Map(4558490,25445263418)
    ];
    static Pack Map(uint depot,long size)
    {
        uint dlc=depot==AsaInstall.Base?0:depot;
        var title=dlc==0?"The Island":new AsaDepot(depot,0,size,dlc).Map??throw new ArgumentException();
        return new(depot,dlc,title,0,0,size/(double)Storage.GiB,0,0,0,0,Ascended:true);
    }
    internal static Selection Pick(IEnumerable<uint> ids)=>new(Branch.Public,PackMode.Fast,ids.ToArray(),true);
}
