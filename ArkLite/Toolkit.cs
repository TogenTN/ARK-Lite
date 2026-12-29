using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Polyline=System.Windows.Shapes.Polyline;
using static ArkLite.Ui;
namespace ArkLite;
internal sealed partial class Launcher
{
    LiveMeter? live;
    Machine? machine;
    Utilization? load;
    Action<Utilization>? livePaint;
    bool reading;
    readonly Queue<Utilization> history=new();
    static string Percent(double? v)=>v==null?"—":$"{v:0}%";
    async Task ReadMeters()
    {
        if(reading||preview||WindowState==WindowState.Minimized||current!=null&&!folded||livePaint==null)return;
        reading=true;
        try{
            load=await Task.Run(()=>{
                machine??=Machine.Read();live??=new LiveMeter();return live.Read();
            });
            if(!IsLoaded||current!=null&&!folded)return;
            history.Enqueue(load);while(history.Count>42)history.Dequeue();livePaint?.Invoke(load);
        }catch(Exception e)when(e is Win32Exception or ObjectDisposedException or InvalidOperationException or IOException){}
        finally{reading=false;}
    }
    void ToolsView()
    {
        WorkspaceHero(L.S("СИСТЕМА"),L.S("Инструменты"),L.S("Настройки компьютера, ресурсы игры и сохранения."));
        var c=view;
        c.T(L.S("Нагрузка на компьютер"),36,213,377,21,Text,650);
        c.Action(L.S("Диагностика"),426,206,222,46,Diagnostics,"shield",false,true,Mint);
        c.Action(L.S("Тест в игре"),664,206,241,46,BenchmarkHome,"fast",false,true,Mint);
        c.Action(L.S("Подробнее"),915,206,166,46,MetricsWindow,"pulse",false,true,Mint);
        var cols=new[]{L.S("Процессор"),L.S("Видеокарта · 3D"),L.S("Оперативная память")};
        var colors=new[]{Mint,"#82C6FF","#FFC184"};
        var values=new TextBlock[3];var notes=new TextBlock[3];var plots=new Polyline[3];
        for(int i=0;i<3;i++){
            var m=c.Hit(L.S("Нагрузка · ")+cols[i],36+i*354,258,340,118,MetricsWindow,Card,Line).Face();
            m.Dot(18,23,8,colors[i]);m.T(cols[i],36,15,280,15,Sub,600);
            values[i]=m.T("—",18,37,130,29,Text,700);
            notes[i]=m.T(L.S("Получаю данные…"),19,83,306,13,Sub,500);
            plots[i]=m.At(new Polyline{Stroke=B(colors[i]),StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round},132,40,186,37);
        }
        livePaint=m=>{
            values[0].Text=Percent(m.Cpu);values[1].Text=Percent(m.Gpu);values[2].Text=Percent(m.Ram);
            notes[0].Text=machine?.Cpu??L.S("Система");notes[1].Text=m.Gpu.HasValue?machine?.Gpu.Name:L.S("Счётчик 3D недоступен");
            notes[2].Text=Catalog.GiB(m.RamUsed)+L.S("  из  ")+Catalog.GiB(m.RamWhole);
            for(int i=0;i<3;i++){
                int j=42-history.Count;PointCollection pts=new();
                foreach(var q in history){
                    double? v=i==0?q.Cpu:i==1?q.Gpu:q.Ram;
                    if(v.HasValue)pts.Add(new(j*4.5,35-33*v.Value/100));j++;
                }
                plots[i].Points=pts;
            }
        };
        if(load!=null)livePaint(load);
        c.ShortTile(L.S("Графика и FPS"),L.S("Профиль по возможностям ПК и возврат настроек"),"monitor",36,402,516,108,Graphics);
        c.ShortTile(L.S("Моды Steam"),L.S("Поиск, наборы и порядок загрузки модов"),"package",568,402,516,108,()=>ModsPage(),colors[1]);
        c.ShortTile(L.S("Сохранения"),L.S("Копии миров, персонажей и племён"),"save",36,526,516,108,()=>Backups(),colors[1]);
        c.ShortTile(L.S("Очистка диска"),L.S("Старые журналы, лишние карты и моды"),"broom",568,526,516,108,AnalyzeDust,Gold);
        c.ShortTile(L.S("Анализ диска"),L.S("Игра, карты, моды и сохранения"),"disk",36,650,516,108,DiskTool,Gold);
        c.ShortTile("Steam Lite",L.S("Проверить и сжать ресурсы других игр"),"grid",568,650,516,108,()=>GameList(),Mint);
    }
    void MetricsWindow()
    {
        var previous=livePaint;
        void CloseMonitor(){livePaint=previous;Dismiss();}
        var c=Dialog(L.S("Мониторинг"),752,560,CloseMonitor);
        c.T(L.S("Обновление каждые 1,7 с, пока окно открыто"),30,69,670,15,Sub);
        var titles=new[]{L.S("Процессор"),L.S("Графика · 3D"),L.S("Оперативная память"),L.S("ARK · память"),L.S("Сервер · память"),L.S("Сервер · CPU")};
        var nums=new TextBlock[titles.Length];
        for(int i=0;i<6;i++){
            var f=c.Sheet(30+i%3*233,111+i/3*109,224,98);
            f.T(titles[i],15,12,196,14,Sub,600);nums[i]=f.T("—",14,39,197,24,i<3?Text:Mint,650);
        }
        var cpu=c.T("",31,350,686,15,Sub);var gpu=c.T("",31,382,686,15,Sub);
        c.T(L.S("Показатель GPU отражает наиболее загруженный 3D-движок."),31,421,688,14,Muted);
        livePaint=m=>{
            previous?.Invoke(m);nums[0].Text=Percent(m.Cpu);nums[1].Text=Percent(m.Gpu);nums[2].Text=Catalog.GiB(m.RamUsed);
            nums[3].Text=m.ArkRam==0?"—":SizeText(m.ArkRam);nums[4].Text=m.ServerRam==0?"—":SizeText(m.ServerRam);nums[5].Text=Percent(m.ServerCpu);
            cpu.Text=(machine?.Cpu??"")+"  ·  "+machine?.Threads+L.S(" потоков  ·  ")+Catalog.GiB(m.RamWhole)+L.S(" ОЗУ");
            gpu.Text=(machine?.Gpu.Name??"")+(machine?.Gpu.Bytes>0?"  ·  "+SizeText(machine.Gpu.Bytes)+L.S(" видеопамяти"):"");
        };
        if(load!=null)livePaint(load);
        c.Action(L.S("Готово"),522,479,200,50,CloseMonitor,accent:true);
    }
    void Graphics()
    {
        if(machine==null){Feature(job=>machine=Machine.Read(),Graphics);return;}
        ShowVideo(VideoPreset.Recommend(machine));
    }
    void ShowVideo(int selected)
    {
        var pc=machine!;int fitting=VideoPreset.Recommend(pc);
        var c=Dialog(L.S("Графика и FPS"),830,602);
        c.T(pc.Gpu.Name+"    ·    "+Catalog.GiB(pc.Gpu.Bytes)+L.S(" видео    ·    ")+Catalog.GiB(pc.Ram)+L.S(" ОЗУ"),31,70,775,16,Mint,600);
        c.T(L.S("Подбор по объёму памяти и потокам CPU. Итоговый FPS зависит от сцены и разрешения."),31,107,774,14,Sub);
        for(int i=0;i<3;i++){
            int id=i;var profile=VideoPreset.All[i];bool current=selected==i;
            var btn=c.Hit(profile.Title,30+260*i,158,249,169,()=>ShowVideo(id),current?Deep:Card,current?Mint:Line).Face();
            btn.T(profile.Title,16,15,181,18,Text,700);btn.Mark(210,18,current,true);
            btn.Para(profile.Detail,16,57,218,71,15,Sub);
            btn.T(i==fitting?L.S("Рекомендован"):L.S("Масштаб ")+profile.Scale+"%",16,126,210,14,i==fitting?Mint:Muted,600);
        }
        var set=VideoPreset.All[selected];
        int active=preview?1:GameRoot==null?-1:VideoPreset.Active(GameRoot);
        c.T(active>=0?L.S("Сейчас · ")+VideoPreset.All[active].Title:L.S("Сейчас · свои настройки"),31,336,750,14,Sub);
        c.T(L.F($"Тени  {set.Shadow}/3      Текстуры  {set.Texture}/3      Эффекты  {set.Effects}/3      Дальность  {set.Distance}/3"),31,364,770,16,Text,600);
        c.Para(L.S("Изменятся 10 параметров качества в GameUserSettings.ini клиента. Лаунчер сохранит копию рядом. Для применения закрой ARK. Настройки сервера останутся прежними."),31,401,760,87,15,Sub);
        void SetVideo(VideoPreset? v){
            if(preview)return;
            string? target=GameRoot;
            if(target==null){NeedGame();return;}
            VideoPreset.Set(target,v);
            Info(L.S("Параметры сохранены"),v==null?L.S("Возвращены прежние параметры графики. Другие настройки сохранены."):L.S("Применён профиль «")+v.Title+L.S("». Проверь результат при следующем запуске ARK."));
        }
        c.Action(L.S("Вернуть графику"),30,520,238,51,()=>SetVideo(null),"restore");
        c.Action(L.S("Тест в игре"),274,520,209,51,BenchmarkHome,"fast",false,true,Mint);
        c.Action(L.S("Применить профиль"),494,520,306,51,()=>SetVideo(set),"check",true);
    }
    void NeedGame()=>Info(L.S("Сначала установи ARK"),L.S("Для этого раздела нужна установленная ARK: Survival Evolved в библиотеке Steam."),()=>Go(Deck.Game,false),L.S("Перейти к установке"));
    void AnalyzeDust()
    {
        var root=GameRoot;
        if(root==null){NeedGame();return;}
        if(preview){DustPage([new("ShooterGame-2025.log",18874402,0),new("UE4-crash.dmp",180229539,0)],0);return;}
        Feature(job=>{dust=Cleanup.Find(root);modList=Workshop.Scan(libraries,root,job);modsRead=false;},()=>DustPage(dust,0));
    }
    Dust[] dust=[];
    void DustPage(Dust[] list,int step)
    {
        var c=Dialog(L.S("Очистка диска"),846,666);
        c.Para(L.S("В списке только журналы и дампы старше 14 дней из Logs и Crashes. Можно отправить их в корзину Windows. Размер освободится после очистки корзины."),30,73,783,62,15);
        c.T(L.F($"{list.Length} файлов   ·   {SizeText(list.Sum(f=>f.Length))}"),31,145,519,21,Text,650);
        c.Pager(step,list.Length,6,645,141,s=>DustPage(list,s));
        int i=0;
        foreach(var item in list.Skip(step*6).Take(6)){
            double y=192+i++*40;
            c.T(System.IO.Path.GetFileName(item.Path),32,y,622,14,Sub).ToolTip=item.Path;
            c.T(SizeText(item.Length),641,y,172,14,Text,600,TextAlignment.Right);
        }
        if(list.Length==0)c.T(L.S("Подходящих старых журналов нет."),34,256,770,17,Mint);
        c.Rule(30,440,786);
        var unused=modList.Where(m=>!(hostPlan?.Info.Mods??[]).Contains(m.Id)).ToArray();
        c.T(L.S("Дополнения и карты"),31,458,400,18,Text,650);
        c.T(L.F($"{unused.Length} модов вне профиля сервера  ·  {SizeText(unused.Sum(m=>m.Total))}"),31,495,487,14,Sub);
        c.T(L.S("Они могут быть нужны для других миров."),31,523,471,14,Muted);
        c.Action(L.S("Моды"),513,490,138,45,()=>ModsPage(),"package");
        c.Action(L.S("Карты"),665,490,149,45,MapUsage,"maps");
        c.Action(L.S("Назад"),30,584,181,50,Dismiss);
        if(list.Length>0)c.Action(L.S("В корзину · ")+SizeText(list.Sum(f=>f.Length)),455,584,361,50,
            ()=>Question(L.S("Отправить в корзину?"),L.S("Windows обработает все ")+list.Length+L.S(" файлов из списка журналов и дампов. Если система предложит постоянное удаление, выбери отмену."),L.S("Открыть подтверждение Windows"),()=>{
                if(preview||GameRoot==null)return;
                int n=Cleanup.Recycle(GameRoot,list);Info(L.S("Очистка завершена"),L.S("В корзину перемещено файлов — ")+n+".");
            },()=>DustPage(list,step)),"broom",true);
    }
    void MapUsage()
    {
        if(installed==null){NeedGame();return;}
        var cfg=InstalledSelection(installed);
        var adds=cfg.Items.Where(p=>p.Depot!=Catalog.Base&&p.Depot!=hostPlan?.Info.World.Depot&&p.Depot!=friend?.World.Depot).ToArray();
        var c=Dialog(L.S("Установленные карты"),788,480);
        c.Para(L.S("The Island остаётся в базе. Ниже перечислены дополнительные пакеты вне выбранного профиля сервера и друга."),30,78,723,72);
        c.T(L.S("Оценка до сжатия  ·  ")+Catalog.GiB(adds.Sum(p=>p.Size(cfg.Branch))),30,161,720,20,Mint,650);
        c.Para(adds.Length==0?L.S("Других пакетов нет."):string.Join(", ",adds.Select(p=>p.Title)),31,209,724,89,16,Text);
        c.Para(L.S("Перед снятием DLC проверь свои миры и состав сервера. Дополнения отключаются вручную в свойствах ARK в Steam."),31,309,728,61,15,Gold);
        c.Action(L.S("Назад"),31,401,175,48,Dismiss);
        c.Action(L.S("Открыть ARK в Steam"),423,401,335,48,()=>{if(!preview)SteamFiles.Open("steam://nav/games/details/346110");},"external",true);
    }
}
