namespace ArkLite;

internal enum Branch { PreAquatica, Public }

internal sealed record Pack(uint Depot,uint Dlc,string Title,long LegacySize,long LegacyDownload,
    double PublicGiB,double PublicDownloadGiB,double Fast,double Balanced,double Max,bool Paid=false,bool Ascended=false)
{
    internal long Size(Branch b)=>b==Branch.PreAquatica?LegacySize:(long)(PublicGiB*Storage.GiB);
    internal long Download(Branch b)=>b==Branch.PreAquatica?LegacyDownload:(long)(PublicDownloadGiB*Storage.GiB);
    internal bool Supports(Branch b)=>b==Branch.Public||LegacySize>0;
    internal long Estimate(Branch branch,PackMode mode,long? exactSize=null)
    {
        if(Ascended)return exactSize??Size(branch);
        double gib=mode switch{PackMode.Fast=>Fast,PackMode.Max=>Max,PackMode.Smart=>SmartPack.Estimate(Depot,Fast,Balanced,Max),_=>Balanced};
        double ratio=gib*Storage.GiB/Math.Max(1L,LegacySize);
        long raw=exactSize??Size(branch);
        if(LegacySize==0)ratio=mode switch{PackMode.Fast=>.6,PackMode.Max=>.43,PackMode.Smart=>.48,_=>.54};
        // Public is an extrapolation: the 2025 preaquatica base was actually sampled.
        if(branch==Branch.Public && Dlc==0 && raw>LegacySize)
            return (long)(LegacySize*ratio + (raw-LegacySize)*.72);
        return (long)(raw*Math.Min(1.0,ratio));
    }
}
internal static class Catalog
{
    internal const uint App=346110, Base=346111;
    internal const string Exe=@"ShooterGame\Binaries\Win64\ShooterGame.exe";
    internal const string Acf="appmanifest_346110.acf";
    internal static string Id(this Branch b)=>b switch {Branch.PreAquatica=>"preaquatica",Branch.Public=>"public",_=>throw new ArgumentOutOfRangeException(nameof(b))};
    internal static string Label(this Branch b)=>b==Branch.PreAquatica?"Pre-Aquatica":L.S("Основная");
    internal static string Label(this PackMode m)=>m switch{PackMode.Fast=>L.S("Быстрый"),PackMode.Max=>L.S("Максимум"),PackMode.Smart=>L.S("Умный"),_=>L.S("Баланс")};
    internal static string Algo(this PackMode m)=>m switch{PackMode.Fast=>"XPRESS4K",PackMode.Max=>"LZX",PackMode.Smart=>"AUTO",PackMode.Dense=>"XPRESS16K",_=>"XPRESS8K"};
    internal static readonly PackMode[] Modes=[PackMode.Fast,PackMode.Balanced,PackMode.Max,PackMode.Smart];
    // Raw on disk and compressed network bytes per local Steam depot. Last columns are sample projections in GiB.
    internal static readonly Pack[] Packs=[
        new(Base,0,"The Island",137612167052,44472702960,165.67,57.37,74.073,69.310,55.131),
        new(375354,642250,"Ragnarok",27194803285,3274884752,24.98,3.70,12.166,10.786,6.870),
        new(346114,473850,"The Center",12154932375,1791853344,11.15,2.15,5.300,4.669,3.075),
        new(473854,1100810,"Valguero",22322596997,3079118448,20.27,3.50,10.286,9.062,5.822),
        new(1318685,1270830,"Crystal Isles",50711883620,5877886656,46.16,6.60,21.576,18.570,11.229),
        new(1691801,1691800,"Lost Island",66716657377,11854643952,61.32,13.50,31.648,28.278,18.740),
        new(1887561,1887560,"Fjordur",35570486276,6352608256,32.24,7.10,17.543,15.797,11.227),
        new(375351,512540,"Scorched Earth",9863625959,1535336592,9.05,1.76,4.555,4.036,2.630,true),
        new(375357,708770,"Aberration",18243344563,2073485296,16.39,2.35,7.957,6.902,4.258,true),
        new(473851,887380,"Extinction",20535917590,2578457024,18.98,2.98,8.872,7.802,4.639,true),
        new(473857,1113410,"Genesis 1 + 2",64479046064,9009126768,58.04,10.36,31.213,28.436,19.913,true),
        new(3537070,3537070,"Aquatica",0,0,30.53,4.91,0,0,0,true)
    ];
    internal static Pack ById(uint depot)=>Packs.Single(p=>p.Depot==depot);
    // The simple view uses decimal units. Keep the binary thresholds in the packer unchanged.
    internal static string SimpleSize(long bytes)
    {
        if(bytes >= 1_000_000_000 || bytes == 0)
            return (bytes/1_000_000_000d).ToString("0.#", L.Culture) + L.S(" ГБ");
        if(bytes < 100_000) return L.S("Меньше 1 МБ");
        return (bytes/1_000_000d).ToString("0.#", L.Culture) + L.S(" МБ");
    }
    internal static string GiB(long n)=> (n/(double)Storage.GiB).ToString("0.#",L.Culture)+L.S(" ГиБ");
    internal static string Space(long n) => n< (1L<<30) && n>0 ? L.F($"{n/1048576d:0.#} МиБ"):GiB(n);
}
internal record Selection(Branch Branch,PackMode Mode,uint[] Depots,bool Ascended=false)
{
    internal uint App=>Ascended?AsaInstall.Id:Catalog.App;
    internal Pack[] Items=>(Ascended?AsaCatalog.Packs:Catalog.Packs).Where(p=>Depots.Contains(p.Depot)&&p.Supports(Branch)).ToArray();
    internal long Estimate=>Items.Sum(p=>p.Estimate(Branch,Mode));
    internal long Raw=>Items.Sum(p=>p.Size(Branch));
    internal long Download=>Items.Sum(p=>p.Download(Branch));
    internal void Validate()
    {
        if(!Enum.IsDefined(Branch) || !Catalog.Modes.Contains(Mode) || Depots==null||!Depots.Contains(Ascended?AsaInstall.Base:Catalog.Base)||Depots.Length!=Items.Length||Ascended&&(Branch!=Branch.Public||Mode!=PackMode.Fast))
            throw new InvalidDataException(L.S("Проверь версию, карты и режим."));
    }
}
