using System.Windows;
using static ArkLite.Ui;

namespace ArkLite;

internal sealed partial class Launcher
{
    void UpdateForEvolved(Installed game)
    {
        if(Busy())return;
        bool ready=preview?game.Flags==4:game.Complete&&!game.Lib.IsTransferring;
        UpdateRoom(game.Lib,"Evolved",game.Expected,game.ToStage,ready,Dismiss,goal=>{
            if(preview){
                if(scan!=null)ShowPackOptions(scan,newGoal:goal);
                return;
            }
            Refresh();
            if(installed is not {Complete:true} current||current.Lib!=game.Lib||current.Mark!=game.Mark||current.Lib.IsTransferring){
                Info(L.S("Steam ещё не закончил"),L.S("Дождись завершения обновления в Steam."),Reload);
                return;
            }
            Analyze(nextPack:true,newGoal:goal);
        });
    }
    void UpdateForAsa(AsaList list)
    {
        var game=list.Game;
        UpdateRoom(game.Lib,"Ascended",game.Download,game.Stage,game.Ready,()=>AsaHome(list),
            goal=>AsaMapPlan(list,list.Report.Suggest(goal),goal),list);
    }
    // Steam's required free space is a separate quantity, not exposed by its progress counters.
    // The user supplies it from the Steam dialog. Neither route modifies a Steam manifest.
    void UpdateRoom(Library lib,string game,long download,long processing,bool ready,Action back,Action<long> plan,AsaList? asa=null)
    {
        bool maps=asa!=null;
        var c=Dialog(L.S("Место для обновлений")+"  ·  "+game,820,585,back);
        c.T(ready?L.S("Последняя операция Steam"):L.S("Загрузки Steam"),31,74,497,16,Sub,600);
        c.Action(L.S("Открыть загрузки"),536,59,253,45,()=>{if(!preview)SteamFiles.Open("steam://open/downloads");},"external",false,true,Mint);
        var stats=c.Sheet(30,115,760,96);
        string Size(long bytes)=>bytes>0?Catalog.SimpleSize(bytes):"—";
        AsaMetric(stats,19,221,L.S("Загрузка из Steam"),Size(download),Text);
        AsaMetric(stats,270,219,L.S("Обработка файлов"),Size(processing),Text);
        stats.T(L.S("Свободно на ")+lib.Short,516,17,218,14,Sub,550);
        var disk=stats.T("",515,45,218,26,Mint,700);
        c.Para(L.S("Steam может собирать новые файлы рядом со старыми. Объём обработки не показывает, сколько места нужно освободить."),31,225,751,57,15);
        var input=c.Field(L.S("Число из Steam, ГБ"),preview?exampleAmount:"",30,292,238,10);
        c.T(L.S("Что указано в Steam?"),292,292,490,14,Sub,600);
        var buttons=c.Panel(290,316,500,44);
        var result=c.Sheet(30,379,760,101);
        var label=result.T("",17,11,722,18,Text,650);
        var note=result.T("",18,43,722,14,Sub,400,TextAlignment.Left,50,true);
        var bar=result.Panel(0,0,760,101);
        bar.IsHitTestVisible=false;
        c.Action(L.S("Назад"),30,506,130,50,back,"back");
        c.Action(L.S("Открыть хранилище"),175,506,244,50,()=>{if(!preview)SteamFiles.Open("steam://settings/storage");},"external");
        long free=0,gap=0,baseline=0;
        bool missing=false;
        var go=c.Action(maps?L.S("Подобрать карты"):L.S("Подобрать сжатие"),434,506,290,50,()=>{
            if(gap>0)plan(gap);
        },maps?"maps":"max",true);
        var refresh=c.Tool(L.S("Обновить"),"refresh",738,506,52,50,()=>ReadDisk(false));
        refresh.ToolTip=L.S("Обновить");
        void Paint(){
            bar.Children.Clear();
            disk.Text=Catalog.SimpleSize(free);
            bool valid=DiskRoom.TryAmount(input.Text,out var amount);
            gap=valid?DiskRoom.Shortfall(amount,free,missing,baseline):0;
            bool canPlan=maps?asa!.Report.Maps.Length>0:ready;
            go.IsEnabled=gap>0&&canPlan;go.Opacity=go.IsEnabled?1:.42;
            label.Foreground=B(!valid?Text:gap>0?Gold:Mint);
            label.Text=!valid?string.IsNullOrWhiteSpace(input.Text)?L.S("Введи объём из сообщения Steam."):L.S("Введи объём от 0,001 ГБ."):
                gap>0?L.F($"Нужно освободить ещё {DiskRoom.Missing(gap)}"):L.S("Для указанного объёма места хватает.");
            note.Text=!valid?L.S("Выбери общую потребность или уже посчитанную нехватку. Файлы останутся без изменений."):
                gap==0?L.S("Проверь загрузки в Steam. Требования могут измениться."):
                !canPlan?L.S("В хранилище Steam перенеси другую игру с этого диска. Затем обнови расчёт."):
                maps?gap>asa!.Report.Maps.Sum(m=>m.Space)?L.S("Всех карт не хватит. Перенеси другую игру через хранилище Steam."):
                    L.S("Подберём дополнительные карты по размеру. Отключить их можно только в Steam."):
                    L.S("Проверим, сколько можно освободить. Сжатие начнётся только после подтверждения.");
            if(valid){
                long target=missing?checked(amount+baseline):amount;
                double filled=723*Math.Min(1d,free/(double)target);
                bar.Box(18,89,723,4,Line,2);
                if(filled>0)bar.Box(18,89,filled,4,gap==0?Mint:Gold,2);
            }
        }
        void ReadDisk(bool reset){
            free=preview?exampleFree??(maps?978_000_000_000:FreeSelected):lib.Free;
            if(reset)baseline=free;
            Paint();
        }
        void DrawOptions(){
            buttons.Children.Clear();
            Switch(buttons,0,0,500,L.S("Нужно всего"),L.S("Не хватает"),missing,b=>{
                missing=b;DrawOptions();ReadDisk(true);
            });
        }
        input.TextChanged+=(_,_)=>ReadDisk(true);
        DrawOptions();ReadDisk(true);
        if(!preview){input.Focus();input.SelectAll();}
    }
}
