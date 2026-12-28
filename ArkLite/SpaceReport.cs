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

    internal static SpaceReport Read(string root, Job job)
    {
        PathRules.CheckNoLinks(root);
        int cluster = Storage.Cluster(root);
        var breakdown=new DiskBreakdown();
        int prefix=Path.TrimEndingDirectorySeparator(root).Length+1;
        long files = 0, plain = 0, disk = 0;
        int skipped = 0;
        var dirs = new Stack<DirectoryInfo>();
        dirs.Push(new DirectoryInfo(root));
        void CheckProgress()
        {
            job.WaitAsync().GetAwaiter().GetResult();
            if (job.Due)
                job.Report(new(L.S("Измеряю папку ARK"), L.F($"Проверено файлов — {files:N0}"),
                    Files: (int)Math.Min(int.MaxValue, files), Unit: ProgressUnit.Scan));
        }
        while (dirs.TryPop(out var dir))
        {
            CheckProgress();
            try
            {
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                foreach (var item in dir.EnumerateFileSystemInfos())
                {
                    if ((files & 63) == 0) CheckProgress();
                    if ((item.Attributes & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                    if (item is DirectoryInfo child) { dirs.Push(child); continue; }
                    if (item is not FileInfo file) continue;
                    try
                    {
                        long bytes = Storage.Allocated(file.FullName);
                        plain += Storage.Round(file.Length, cluster);
                        var actual=Storage.Round(bytes, cluster);
                        disk += actual;
                        breakdown.Add(file.FullName[prefix..],actual);
                        files++;
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
                    {
                        skipped++;
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { skipped++; }
        }
        job.Token.ThrowIfCancellationRequested();
        return new(files, plain, disk, skipped){Groups=breakdown.Rows};
    }
}

internal sealed partial class Launcher
{
    void MeasureFolder(Installed game)
    {
        if (Busy()) return;
        if (preview) { lastInventory=ExampleLog(); historyUnavailable=false; ShowSpaceReport(ExampleSpace); return; }
        WorkTask(job =>
        {
            long before=LogStamp(game.Lib);
            var report = SpaceReport.Read(game.Lib.Game, job);
            DiskLog? log=null;
            bool failed=false;
            try{
                if(report.Skipped==0&&report.Files>0){
                    if(!game.Lib.IsTransferring&&Installed.Read(game.Lib) is {Complete:true} after&&after.Mark==game.Mark&&before==LogStamp(game.Lib))
                        log=DiskLog.Record(game.Lib,report,game.Build,before);
                    else failed=true;
                }else log=DiskLog.Load(game.Lib);
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception or FormatException){failed=true;}
            return Task.FromResult<Action>(() => {lastInventory=log;historyUnavailable=failed;Draw();ShowSpaceReport(report);});
        });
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
               70, 761, 747, 14, Sub, 500);
        view.Action(L.S("Когда нужен вход?"), 833, 751, 252, 41, SteamSignInHelp, "info", false, true, Mint, 14);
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
            L.S("QR-код нужен для экспериментальной загрузки игры и DLC по частям и для встроенного каталога серверов. Пароль в ARK Lite вводить не нужно."));
        c.Action(L.S("Понятно"), 425, 405, 236, 49, Dismiss, "check", true);
    }
}
