using System.Windows;
using static ArkLite.Ui;

namespace ArkLite;

// A separate inventory, independent of the Steam manifest, journal and compression plan.
// Query file sizes only. A reparse point may lead outside the selected folder.
internal sealed record SpaceReport(long Files, long Plain, long OnDisk, int Skipped)
{
    internal FolderGroup[] Groups {get;init;}=[];
    internal long Saved => Math.Max(0, Plain - OnDisk);
    internal double Percent => Plain > 0 ? 100d * Saved / Plain : 0;

    internal static SpaceReport Read(string root,Job job,bool quiet=false)
    {
        job.Token.ThrowIfCancellationRequested();
        root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        PathRules.CheckNoLinks(root);
        int cluster=Storage.Cluster(root);
        var breakdown=new DiskBreakdown();
        long files=0,plain=0,disk=0;
        int skipped=0;
        var dirs=new Stack<string>();
        dirs.Push("");
        var index=new DirectoryIndex();
        const int capacity=512;
        var queries=new (string Path,long Before,(Area,string) Group)[capacity];
        var sizes=new long[capacity];
        int queued=0;
        int workers=!quiet&&PackPlan.Detect(root)==DriveClass.Solid?Math.Clamp(Environment.ProcessorCount,1,6):1;
        var options=new ParallelOptions{CancellationToken=job.Token,MaxDegreeOfParallelism=workers};
        void CheckProgress()
        {
            job.WaitAsync().GetAwaiter().GetResult();
            job.Pace(0);
            if(job.Due)job.Report(new(L.S("Измеряю папку ARK"),L.F($"Проверено файлов — {files:N0}"),plain,
                Files:(int)Math.Min(int.MaxValue,files),Unit:ProgressUnit.Scan));
        }
        void Add(long before,long actual,(Area,string) group)
        {
            plain+=before;disk+=actual;files++;
            breakdown.Add(group,actual);
        }
        void ReadSize(int i)
        {
            if((i&15)==0)job.WaitAsync().GetAwaiter().GetResult();
            try{sizes[i]=Storage.Round(Storage.Allocated(queries[i].Path),cluster);}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException or Win32Exception){sizes[i]=-1;}
        }
        void Flush()
        {
            if(queued==0)return;
            if(workers==1||queued<16){for(int i=0;i<queued;i++)ReadSize(i);}
            else Parallel.For(0,queued,options,ReadSize);
            for(int i=0;i<queued;i++){
                if(sizes[i]<0){skipped++;continue;}
                Add(queries[i].Before,sizes[i],queries[i].Group);
            }
            queued=0;
            CheckProgress();
        }
        int count=0;
        while(dirs.TryPop(out var relativeDir)){
            CheckProgress();
            try{
                string dir=relativeDir.Length==0?root:Path.Combine(root,relativeDir);
                if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0){skipped++;continue;}
                index.Read(dir);
                foreach(var item in index.Items){
                    if((count++&63)==0)CheckProgress();
                    if((item.Attr&FileAttributes.ReparsePoint)!=0){skipped++;continue;}
                    string key=Path.Combine(relativeDir,item.Name);
                    if((item.Attr&FileAttributes.Directory)!=0){dirs.Push(key);continue;}
                    long before=Storage.Round(item.Length,cluster);
                    var group=DiskBreakdown.Locate(key);
                    // Directory allocation for WOF may be zero even when its
                    // compressed stream occupies space. Resolve all exceptions.
                    const FileAttributes special=FileAttributes.Compressed|FileAttributes.SparseFile|FileAttributes.Offline|FileAttributes.Encrypted;
                    if(item.Disk==before&&item.Tag==0&&(item.Attr&special)==0)Add(before,before,group);
                    else{
                        queries[queued++]=(Path.Combine(dir,item.Name),before,group);
                        if(queued==capacity)Flush();
                    }
                }
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or Win32Exception){skipped++;}
        }
        Flush();
        job.Token.ThrowIfCancellationRequested();
        return new(files,plain,disk,skipped){Groups=breakdown.Rows};
    }
}

internal sealed partial class Launcher
{
    void MeasureFolder(Installed game)
    {
        if (Busy()) return;
        if (preview) { lastInventory=ExampleLog(); historyUnavailable=false; ShowSpaceReport(ExampleSpace); return; }
        RunOperation(job =>
        {
            long before=LogStamp(game.Lib);
            var report = SpaceReport.Read(game.Lib.Game,job,quiet);
            DiskLog? log=null;
            bool failed=false;
            try{
                if(report.Skipped==0&&report.Files>0){
                    if(!game.Lib.IsTransferring&&Installed.Read(game.Lib) is {Complete:true} after&&after.Mark==game.Mark&&before==LogStamp(game.Lib))
                        log=DiskLog.Record(game.Lib,report,game.Build,DiskPoint.Stamp(game,before));
                    else failed=true;
                }else log=DiskLog.Load(game.Lib);
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception or FormatException){failed=true;}
            return Task.FromResult<Action>(() => {
                lastInventory=log;historyUnavailable=failed;
                if(!failed&&report.Skipped==0&&report.Files>0)
                    AddEvent(false,GameEvent.Measured,game.Build,report.Saved,report.OnDisk);
                if(!folded)Draw();
                OperationMessage(L.S("Готово"),"",()=>ShowSpaceReport(report));
            });
        },extra:true,kind:Operation.Analyze);
    }

    void ShowSpaceReport(SpaceReport result)
    {
        var c = Dialog(L.S("Вся папка ARK"), 688, 658);
        c.T(L.F($"Проверено файлов — {result.Files:N0}"), 31, 70, 620, 15, Sub);
        c.Box(30, 112, 628, 111, Card, 12, Line);
        c.T(L.S("Без сжатия · оценка"), 51, 128, 270, 15, Sub);
        c.T("≈ " + Catalog.SimpleSize(result.Plain), 50, 154, 266, 26, Text, 650);
        c.Icon("arrow", 306, 153, 25, Sub);
        c.T(L.S("На диске"), 359, 128, 270, 15, Sub);
        c.T(Catalog.SimpleSize(result.OnDisk), 357, 154, 269, 26, Mint, 700);
        c.T(L.F($"Экономия {Catalog.SimpleSize(result.Saved)} · {result.Percent:0.#}%"), 31, 242, 625, 21, Mint, 650);
        PaintDiskSections(c,result);
        if (result.Skipped == 0)
            c.Para(L.S("Здесь учтена вся папка ARK, включая моды и сохранения. Размер без сжатия рассчитан по файлам. Игра не изменена."), 31, 489, 626, 73, 15);
        else
            c.Para(L.F($"Неполный замер. Пропущено файлов или папок — {result.Skipped:N0}. Файлы не изменялись."), 31, 489, 626, 73, 15, Gold);
        if(historyUnavailable)c.Para(L.S("Замер не сохранён в историю."),31,583,364,54,15,Gold);
        else if(lastInventory is {Samples.Length:>0} history)
            c.Action(L.S("История замеров"),30,577,293,51,()=>HistoryView(history,()=>ShowSpaceReport(result)),"disk");
        c.Action(L.S("Готово"), 424, 577, 234, 51, Dismiss, "check", true);
    }

    void SteamNotice(bool host = false)
    {
        view.Icon("shield", 40, 762, 20, Mint);
        view.T(host ? L.S("Для сервера вход не нужен. Для игры используй свой клиент Steam.")
                    : L.S("Для сжатия и запуска локального сервера вход в Steam не нужен."),
               70, 759, 747, 16, Sub, 500);
        view.Action(L.S("Когда нужен вход?"), 833, 751, 252, 41, SteamSignInHelp, "info", false, true, Mint, 16);
    }

    void SteamSignInHelp()
    {
        var c = Dialog(L.S("Когда нужен вход?"), 692, 479);
        void Row(int y, string icon, string title, string text)
        {
            c.Icon(icon, 32, y + 3, 23, Mint);
            c.T(title, 70, y, 580, 18, Text, 650);
            c.Para(text, 70, y + 31, 578, 63, 15);
        }
        Row(80, "shield", L.S("Без входа в ARK Lite"),
            L.S("Сжимай установленную игру, измеряй папку и запускай локальный сервер без входа в Steam."));
        Row(185, "game", L.S("Через клиент Steam"),
            L.S("Для установки через Steam и запуска самой игры войди в свой аккаунт в клиенте Steam."));
        Row(290, "qr", L.S("Через Steam Guard"),
            L.S("QR-код нужен для загрузки игры и DLC, экономного обновления Ascended и каталога серверов. Пароль Steam не нужен."));
        c.Action(L.S("Понятно"), 425, 405, 236, 49, Dismiss, "check", true);
    }
}
