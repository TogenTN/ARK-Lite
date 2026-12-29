using System.Text.RegularExpressions;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    readonly Dictionary<uint,(long At,NewsPost[] Data)> newsCache=[];
    CancellationTokenSource? readingNews;
    void CancelNews()
    {
        var request=readingNews;readingNews=null;
        request?.Cancel();
    }
    void ShowNews()=>ReadNews(style.Ascended);
    async void ReadNews(bool asa,bool force=false)
    {
        var app=asa?AsaInstall.Id:Catalog.App;
        if(preview){
            var rows=new[]{new NewsPost(1,DateTime.UtcNow,"ARK: Survival "+(asa?"Ascended":"Evolved"),L.S("Новости игры в Steam"))};
            NewsPage(asa,rows);return;
        }
        bool cached=newsCache.TryGetValue(app,out var prev);
        if(!force&&cached&&Environment.TickCount64-prev.At<900_000){NewsPage(asa,prev.Data);return;}
        NewsPage(asa,prev.Data??[],loading:true);
        using var request=CancellationTokenSource.CreateLinkedTokenSource(updateLife.Token);
        readingNews=request;
        NewsPost[]? rowsNow=null;
        try{rowsNow=await NewsFeed.Fetch(app,request.Token);}
        catch(Exception e)when(e is IOException or HttpRequestException or OperationCanceledException or
            InvalidDataException or JsonException or InvalidOperationException or ArgumentException or RegexMatchTimeoutException){}
        if(readingNews!=request||request.IsCancellationRequested||asaClosed)return;
        readingNews=null;
        if(rowsNow is {Length:>0})newsCache[app]=(Environment.TickCount64,rowsNow);
        bool error=rowsNow is not {Length:>0};
        NewsPage(asa,error?prev.Data??[]:rowsNow!,error:error);
    }
    void NewsPage(bool asa,NewsPost[] rows,int index=0,bool error=false,bool loading=false)
    {
        var c=Dialog(L.S("Новости"),880,663);
        Switch(c,30,78,397,"Evolved","Ascended",asa,value=>ReadNews(value));
        c.Action(L.S("Обновить"),680,78,167,43,()=>ReadNews(asa,true),"refresh",false,true,Mint).IsEnabled=!loading;
        string status=loading?L.S("Загружаю новости…"):error?L.S("Не удалось обновить ленту. Проверь интернет."):L.S("Новости игры в Steam");
        if(rows.Length==0){
            c.Icon(loading?"refresh":"news",416,230,48,Mint);
            c.T(status,52,306,776,19,Text,600,TextAlignment.Center);
            if(error)c.Action(L.S("Повторить"),323,378,234,51,()=>ReadNews(asa,true),"refresh",true);
        }else{
            var post=rows[index];
            void Turn(int i)=>NewsPage(asa,rows,i,error);
            var hero=c.Panel(30,139,820,131);
            hero.Scene(asa?6:0,0,0,820,131,11);
            hero.Box(0,0,820,131,"Transparent",11).Background=new LinearGradientBrush(B("#F507111C").Color,B("#8D07131E").Color,0);
            hero.T(post.Stamp.ToLocalTime().ToString("D",L.Culture)+"    ·    Steam",19,14,780,15,Mint,600);
            hero.T(post.Title,18,45,783,23,Text,700,height:80,wrap:true).ToolTip=post.Title;
            var body=new TextBlock{Text=post.Body,Foreground=B(Sub),FontFamily=Normal,FontSize=16,
                TextWrapping=TextWrapping.Wrap,LineHeight=24,Padding=new Thickness(0,0,16,0)};
            c.At(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},32,290,811,192);
            c.T(status,31,509,512,14,error?Gold:Muted);
            Button? copy=null;
            copy=c.Action(L.S("Копировать ссылку"),589,497,259,47,()=>NotifyCopy(post.Address,copy!),"copy");
            c.Action("‹",30,581,52,48,()=>Turn(index-1)).IsEnabled=!loading&&index>0;
            c.T($"{index+1} / {rows.Length}",83,593,106,16,Text,600,TextAlignment.Center);
            c.Action("›",190,581,52,48,()=>Turn(index+1)).IsEnabled=!loading&&index+1<rows.Length;
        }
        c.Rule(30,560,819);
        c.Action(L.S("Готово"),654,580,194,51,Dismiss,"check",true);
    }
}
