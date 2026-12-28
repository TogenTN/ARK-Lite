using System.Windows;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    string? pickedWorld;
    bool backupClient;
    string backupStatus="";
    DateTime lastBackup;
    string? lastFingerprint;
    bool Planning(string root,string folder)=>settings.Snapshots&&EqualRoot(settings.AutoRoot,root)&&string.Equals(settings.AutoFolder,folder,StringComparison.OrdinalIgnoreCase);
    void ScheduledBackup()
    {
        if(preview||!settings.Snapshots||settings.AutoFolder==null||settings.AutoRoot==null||current!=null||modal.Visibility==Visibility.Visible)return;
        string root=settings.AutoRoot,folder=settings.AutoFolder;
        if(!EqualRoot(root,GameRoot)&&!EqualRoot(root,ServerRoot))return;
        try{
            var world=Recovery.Inspect(root,folder);
            if(world.Count==0||world.Fingerprint==lastFingerprint||world.LastUtc>DateTime.UtcNow.AddSeconds(-12).Ticks)return;
            string where=BackupFolder(root);
            if(settings.Retention is {Valid:true}&&world.Fingerprint==settings.AutoFingerprint&&
                settings.AutoArchive is {Length:>0 and <180} archive&&Path.GetFileName(archive)==archive&&
                archive.StartsWith("world-",StringComparison.Ordinal)&&archive.EndsWith(".zip",StringComparison.Ordinal)&&
                File.Exists(Path.Combine(where,archive)))return;
            if(settings.Retention==null&&Recovery.Archives(where).Sum(a=>a.Size)+world.Bytes>20L*Storage.GiB){
                settings=settings with{Snapshots=false};snapshots.Stop();Save2();
                Info(L.S("Лимит автокопий"),L.S("Архивы с новой копией могут занять более 20 ГиБ. Автокопии приостановлены. Перенеси старые архивы на другой диск и снова включи их. Существующие архивы сохранены."));return;
            }
            CreateBackup(root,folder,true);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){
            backupStatus=Program.SafeError(e);
        }
    }
    void CreateBackup(string root,string folder,bool automatic=false)
    {
        string where=BackupFolder(root);
        var policy=automatic&&Planning(root,folder)&&settings.Retention is {Valid:true}?settings.Retention:null;
        WorkTask(job=>{
            var w=Recovery.Inspect(root,folder);
            var copy=Recovery.Create(root,folder,where,job,Storage.Reserve,policy?.Bytes);
            bool trimmed=policy==null||AutoCopies.Prune(where,copy,policy,job.Token);
            return Task.FromResult<Action>(()=>{
                if(automatic&&Planning(root,folder)){
                    lastFingerprint=w.Fingerprint;
                    if(policy!=null){
                        settings=settings with{AutoFingerprint=w.Fingerprint,AutoArchive=Path.GetFileName(copy.Path),Snapshots=trimmed};
                        if(!trimmed)snapshots.Stop();
                        Save2();
                    }
                }
                lastBackup=DateTime.Now;backupStatus=L.S("Проверено ")+lastBackup.ToString("dd.MM · HH:mm");
                if(!automatic)Info(L.S("Копия проверена"),folder+"   ·   "+copy.Count+L.S(" файлов    ·    ")+SizeText(copy.Size)+"\n"+copy.Path,()=>Backups(),L.S("К резервным копиям"));
                else if(!trimmed)Info(L.S("Лимит автокопий"),L.S("Новая копия сохранена. Не удалось проверить или убрать старый архив. Автокопии приостановлены."),()=>Backups());
                else Draw();
            });
        });
    }
    void AutoSettings(string root,string selected,bool on,Action back)
    {
        var old=settings.Retention is {Valid:true} r?r:new AutoPolicy();
        var c=Dialog(on?L.S("Лимит автокопий"):L.S("Включить автокопии?"),711,539,back);
        c.T(selected,30,72,652,18,Mint,650).ToolTip=selected;
        c.Para(L.S("Каждые 30 минут, пока открыт лаунчер. Создаём копию, если выбранный мир изменился. Прежний выбор мира заменится."),30,116,650,90,16,Sub);
        var count=c.SelectOne(L.S("Хранить копий"),AutoPolicy.Counts.Select(i=>i.ToString()).ToArray(),Array.IndexOf(AutoPolicy.Counts,old.Keep),31,215,309);
        var size=c.SelectOne(L.S("Общий размер"),AutoPolicy.Sizes.Select(i=>Catalog.SimpleSize(i*1_000_000_000L)).ToArray(),Array.IndexOf(AutoPolicy.Sizes,old.LimitGB),367,215,313);
        c.Para(L.S("Если превышен любой лимит, после проверки новой копии удалим самые старые автокопии этого мира. Ручные копии и архивы из 2.4 останутся."),31,319,646,123,16,Gold);
        c.Action(L.S("Назад"),30,458,174,51,back,"back");
        c.Action(on?L.S("Сохранить"):L.S("Включить"),388,458,293,51,()=>{
            if(count.SelectedIndex<0||size.SelectedIndex<0)return;
            var rule=new AutoPolicy(AutoPolicy.Counts[count.SelectedIndex],AutoPolicy.Sizes[size.SelectedIndex]);
            settings=settings with{Snapshots=true,AutoRoot=root,AutoFolder=selected,Retention=rule,AutoFingerprint=null,AutoArchive=null};
            lastFingerprint=null;Save2();
            if(!preview){snapshots.Stop();snapshots.Start();}
            back();
        },"check",true);
    }
    void Backups(int step=0)
    {
        string? root=backupClient?GameRoot:ServerRoot;
        root??=GameRoot??ServerRoot;
        if(root==null){NeedGame();return;}
        if(preview){BackupRows(root,[new("SavedArks",9,479000000,DateTime.UtcNow.Ticks,""),new("TheIsland_NEW_01",11,235100000,DateTime.UtcNow.Ticks,"")],
            [new("world-a.zip","TheIsland_NEW_01",DateTime.Now.ToUniversalTime().Ticks,169300000,11)],step);return;}
        string where=BackupFolder(root);
        WorkTask(j=>{
            var available=Recovery.Find(root);var existing=Recovery.Archives(where);
            return Task.FromResult<Action>(()=>BackupRows(root,available,existing,step));
        },false);
    }
    void BackupRows(string root,WorldFolderInfo[] available,ArchiveInfo[] existing,int step)
    {
        string where=BackupFolder(root);
        var names=available.Select(x=>x.Name).Concat(existing.Select(x=>x.Folder)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(step==0&&pickedWorld!=null&&hostPlan!=null&&worlds.Any(x=>EqualRoot(x.Save,pickedWorld))&&!backupClient
            &&!names.Contains(pickedWorld,StringComparer.OrdinalIgnoreCase))names=names.Prepend(pickedWorld).ToArray();
        if(pickedWorld!=null)pickedWorld=names.FirstOrDefault(x=>EqualRoot(x,pickedWorld));
        if(pickedWorld==null||!names.Contains(pickedWorld)){
            pickedWorld=(hostPlan!=null&&names.Contains(hostPlan.Save)?hostPlan.Save:names.FirstOrDefault());
        }
        var c=Dialog(L.S("Сохранения и копии"),880,699);
        if(GameRoot!=null&&ServerRoot!=null&&!EqualRoot(GameRoot,ServerRoot)){
            Switch(c,30,72,448,L.S("Сервер"),L.S("Клиент"),backupClient,v=>{backupClient=v;pickedWorld=null;Backups();});
            c.T(root,488,85,360,13,Sub).ToolTip=root;
        }else c.T(GameSettings.Saved(root),30,74,814,14,Sub).ToolTip=GameSettings.Saved(root);
        if(names.Length==0||pickedWorld==null){
            c.Icon("save",407,226,61,Mint);c.T(L.S("Пока нет сохранений"),31,323,818,25,Text,650,TextAlignment.Center);
            c.T(L.S("Создай мир или выбери папку выделенного сервера."),30,379,820,16,Sub,400,TextAlignment.Center);
            c.Action(L.S("Готово"),333,571,214,50,Dismiss,accent:true);return;
        }
        var selected=pickedWorld;
        var selector=c.SelectOne(L.S("Папка мира или профиля"),names,Array.IndexOf(names,selected),30,136,410);
        selector.SelectionChanged+=(_,_)=>{if(selector.SelectedItem is string name&&name!=selected){pickedWorld=name;BackupRows(root,available,existing,0);}};
        var active=available.FirstOrDefault(f=>f.Name==selected);
        c.T(active==null?L.S("Есть только архив"):L.F($"{active.Count} файлов   ·   {SizeText(active.Bytes)}"),460,169,201,15,Sub,600);
        if(active!=null)c.Action(L.S("Создать копию"),660,153,190,52,()=>CreateBackup(root,selected),"save",true);
        var on=Planning(root,selected);
        void Return()=>BackupRows(root,available,existing,step);
        void Setup()=>AutoSettings(root,selected,on,Return);
        var toggle=c.Hit(L.S("Копии каждые 30 минут"),30,224,on?622:822,61,()=>{
            if(!on){Setup();return;}
            settings=settings with{Snapshots=false};lastFingerprint=null;
            snapshots.Stop();Save2();Return();
        },Card,Line).Face();
        toggle.Toggle(16,20,on);toggle.T(L.S("Автокопии при изменениях"),72,7,531,16,Text,600);
        if(on){
            var rule=settings.Retention;
            string label=rule==null?L.S("Без удаления старых копий"):L.S("Хранить копий")+"   ·   "+rule.Keep+"   ·   "+Catalog.SimpleSize(rule.Bytes);
            toggle.T(L.S("Каждые 30 минут")+"   ·   "+label,72,33,536,13,Sub);
            c.Action(L.S("Лимиты"),664,229,188,51,Setup,"balance");
        }else toggle.T(L.S("Раз в 30 минут, пока открыт лаунчер. Только для выбранной папки."),72,33,714,13,Sub);
        c.T(L.S("Архивы  ·  ")+selected,31,307,603,18,Text,650);
        var archives=existing.Where(x=>EqualRoot(x.Folder,selected)).ToArray();
        c.Pager(step,archives.Length,4,681,297,s=>BackupRows(root,available,existing,s));
        int i=0;
        foreach(var archive in archives.Skip(step*4).Take(4)){
            int y=349+51*i++;
            c.T(new DateTime(archive.Time,DateTimeKind.Utc).ToLocalTime().ToString("dd.MM.yyyy   HH:mm:ss"),31,y+7,205,15,Text,600);
            c.T(archive.Count+L.S(" файлов"),264,y+8,150,14,Sub);
            c.T(SizeText(archive.Size),420,y+8,122,14,Mint,600);
            if(archive.Managed)c.T(L.S("Авто"),550,y+8,95,14,Sub,600);
            c.Action(L.S("Восстановить"),660,y,191,39,()=>{
                Question(L.S("Восстановить сохранение?"),selected+L.S("\nДля восстановления закрой ARK и выделенный сервер. Копия будет проверена. Текущий каталог целиком сохранится в соседней папке с префиксом _arklite-before-."),L.S("Восстановить"),()=>{
                    WorkTask(j=>{
                        string old=Recovery.Restore(root,where,archive,j,Storage.Reserve);
                        return Task.FromResult<Action>(()=>Info(L.S("Сохранение восстановлено"),old.Length>0?L.S("Предыдущий мир сохранён в папке\n")+old:L.S("Мир восстановлен в папку ")+selected+"."));
                    });
                },()=>BackupRows(root,available,existing,step));
            },"restore",false,true,Mint,14);
        }
        if(archives.Length==0)c.T(L.S("Для этой папки ещё нет архивов."),31,396,794,17,Muted);
        c.Rule(31,560,818);
        c.T(backupStatus.Length==0?L.S("Для полной копии останови сервер и игру. Профили LocalProfiles копируются отдельно."):backupStatus,31,577,810,14,Sub);
        if(existing.Length>0)c.Action(L.S("Папка копий"),30,618,223,50,()=>Reveal(where),"folder");
        c.Action(L.S("Готово"),661,618,189,50,Dismiss,"check",true);
    }
}
