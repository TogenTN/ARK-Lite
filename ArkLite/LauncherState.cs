namespace ArkLite;

// Kept apart from workspace-v25 so a 2.7 rollback can still read every old preference.
internal sealed record LauncherStyle(
    bool Ascended=false,bool Compact=false,bool ToTray=false,bool NotifyFriends=true,
    bool NotifyGames=true,int Limit=0,bool? IslandAsa=null,bool? IslandAse=null,int Cpu=0)
{
    internal static readonly int[] Limits=[0,25,50,100,200];
    internal LauncherStyle Checked()=>this with{Limit=Limits.Contains(Limit)?Limit:0,Cpu=LoadBudget.CpuLevels.Contains(Cpu)?Cpu:0};
    internal bool Island(bool asa,bool old)=>asa?IslandAsa??!old:IslandAse??old;
    internal LauncherStyle Picture(bool asa,bool island)=>asa?this with{IslandAsa=island}:this with{IslandAse=island};
}

internal enum GameEvent { Installed, Updated, Compressed, Restored, Measured, LauncherPatch, AutoCompressed }
internal sealed record GameEntry(bool Asa,GameEvent Kind,long When,uint Build,long Saved=0,long Size=0)
{
    internal bool Sane=>Enum.IsDefined(Kind)&&When>0&&When<=DateTime.MaxValue.Ticks&&Saved>=0&&Size>=0;
}
internal sealed record GameTimeline(GameEntry[] Items)
{
    internal const int Maximum=80;
    internal GameTimeline Append(GameEntry entry)
    {
        if(!entry.Sane)throw new InvalidDataException();
        return new([entry,..Items.Take(Maximum-1)]);
    }
    internal GameTimeline For(bool asa)=>new(Items.Where(x=>x.Asa==asa).ToArray());
    internal static GameTimeline Read(string path)
    {
        if(!File.Exists(path))return new([]);
        var log=LocalStore.Read<GameTimeline>(path,96*1024);
        if(log.Items is not {Length:<=Maximum}||log.Items.Any(x=>x==null||!x.Sane))throw new InvalidDataException();
        return log;
    }
}

internal sealed partial class Launcher
{
    LauncherStyle style=new();
    GameTimeline timeline=new([]);
    bool timelineFault;
    static string AppearanceFile=>Path.Combine(LocalStore.Folder,"launcher-v28.json");
    static string TimelineFile=>Path.Combine(LocalStore.Folder,"activity-v28.json");
    static bool LocalError(Exception e)=>e is IOException or UnauthorizedAccessException or InvalidDataException
        or ArgumentException or JsonException or Win32Exception or NotSupportedException;
    void LoadUiState()
    {
        if(preview)return;
        try{if(File.Exists(AppearanceFile))style=LocalStore.Read<LauncherStyle>(AppearanceFile,8192).Checked();}
        catch(Exception e)when(LocalError(e)){style=new();}
        try{timeline=GameTimeline.Read(TimelineFile);}
        catch(Exception e)when(LocalError(e)){timelineFault=true;}
    }
    void ChooseStyle(LauncherStyle next)
    {
        var valid=next.Checked();
        if(!preview)LocalStore.Save(AppearanceFile,valid);
        style=valid;
    }
    void AddEvent(bool asa,GameEvent kind,uint build,long saved=0,long size=0)
    {
        if(timelineFault)return;
        try{
            var next=timeline.Append(new(asa,kind,DateTime.UtcNow.Ticks,build,Math.Max(0,saved),Math.Max(0,size)));
            if(!preview)LocalStore.Save(TimelineFile,next);
            timeline=next;
        }catch(Exception e)when(LocalError(e)){timelineFault=true;}
    }
}
