using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    void WorkshopRequest(Func<CancellationToken,Task<Action>> work,Action fallback)
    {
        if(preview)return;
        WorkTask(async j=>{
            j.Report(new(L.S("Сверяю моды с Мастерской"),L.S("Поиск в Steam без входа в аккаунт. Список подписок останется прежним.")),true);
            try{return await work(j.Token);}
            catch(OperationCanceledException)when(j.Token.IsCancellationRequested){return fallback;}
            catch(Exception ex)when(ex is not OutOfMemoryException){
                return ()=>Info(L.S("Мастерская не ответила"),L.S("Проверь подключение или открой Мастерскую через Steam. Список модов сохранён."),fallback);
            }
        },false);
    }
    void RememberMods(IEnumerable<PublicMod> items)
    {
        foreach(var info in items){
            descriptions[info.Id]=info;
        }
        if(descriptions.Count<1500)return;
        var keep=Wanted.Concat(modList.Select(x=>x.Id)).ToHashSet();
        foreach(var id in descriptions.Keys.Where(id=>!keep.Contains(id)).Take(descriptions.Count-1200).ToArray())
            descriptions.Remove(id);
    }
    void LookupMods(ulong[] ids,Action back)
    {
        if(ids.Length==0)return;
        WorkshopRequest(async token=>{
            var items=new List<PublicMod>();
            foreach(var block in ids.Distinct().Take(1000).Chunk(200)){
                token.ThrowIfCancellationRequested();
                var result=await SteamSession.DescribeModsAsync(block,token);
                items.AddRange(block.Select(id=>result.GetValueOrDefault(id)??new PublicMod(id,"",0,0,0,[],false,false)));
            }
            return ()=>{RememberMods(items);back();};
        },back);
    }
    void ShowWorkshop(ulong id)
    {
        if(!preview&&ModInput.Valid(id))SteamFiles.Open(Workshop.Uri(id));
    }
    void ShopHome(string words="",PublicMod[]? items=null,int pageNumber=1,int section=0)
    {
        void Return()=>ShopHome(words,items,pageNumber,section);
        var c=Dialog(L.S("Мастерская Steam"),922,702,BackToMods);
        var search=c.Field(L.S("Название мода"),words,30,70,483,100);
        void Find(string text,int page){
            string term=Verified.Visible(text,100).Trim();
            if(preview){ShopHome(term,descriptions.Values.ToArray());return;}
            WorkshopRequest(async token=>{
                var data=await SteamSession.SearchWorkshop(term,page,token);
                return ()=>{RememberMods(data);ShopHome(term,data,page);};
            },()=>ShopHome(term));
        }
        search.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Find(search.Text,1);}};
        c.Action(L.S("Поиск"),525,95,149,42,()=>Find(search.Text,1),"search",true);
        c.Action(L.S("Популярные"),685,95,207,42,()=>Find("",1),"people");
        c.T(L.S("Подписка открывается в Steam. После загрузки запусти ARK и дождись установки модов."),31,153,856,14,Sub);
        if(items==null||items.Length==0){
            c.Box(30,202,862,354,Card,12,Line);
            c.Icon("search",435,268,50,Mint);
            c.T(items==null?L.S("Что добавить в игру?"):L.S("Ничего не найдено"),51,353,820,23,Text,650,TextAlignment.Center);
            c.T(items==null?L.S("Введи название или посмотри популярные моды."):L.S("Попробуй другое название или открой Мастерскую."),51,397,820,15,Sub,400,TextAlignment.Center);
            if(items==null&&!preview)c.Loaded+=(_,_)=>search.Focus();
        }else{
            int n=0;
            foreach(var mod in items.Skip(section*6).Take(6)){
                int y=192+n++*62;
                bool inSet=Wanted.Contains(mod.Id);
                c.Box(30,y,862,56,inSet?"#192C34":Card,10);
                var row=c.Hit(L.S("Мод ")+mod.Id,32,y,515,56,()=>ModDetails(mod.Id,Return)).Face();
                row.Icon(inSet?"check":"package",14,17,21,inSet?Mint:Muted);
                row.T(ModTitle(mod.Id),49,5,453,16,Text,600).ToolTip=ModTitle(mod.Id);
                string supporters=mod.Followers>0?"   ·   "+L.F($"Подписчиков {mod.Followers.ToString("N0",L.Culture)}"):"";
                row.T(SizeText(mod.Size)+supporters,49,30,451,13,Sub);
                if(Draft.Side!=ModSide.Friend)c.Action(inSet?L.S("Убрать"):L.S("В набор"),551,y+7,146,42,
                    ()=>ModifyMod(mod.Id,Return),inSet?"minus":"add",false,true,inSet?Sub:Mint);
                c.Action(L.S("Открыть в Steam"),705,y+7,177,42,()=>ShowWorkshop(mod.Id),"external",fs:14);
            }
        }
        var canBack=section>0||pageNumber>1;
        var canNext=items!=null&&(items.Length>(section+1)*6||items.Length==12&&pageNumber<100);
        if(canBack||canNext){
            if(canBack)c.Tool(L.S("Назад по списку"),"back",704,569,50,39,()=>{if(section>0)ShopHome(words,items,pageNumber,section-1);else Find(words,pageNumber-1);});
            c.T(((pageNumber-1)*2+section+1).ToString(),754,578,88,14,Sub,600,TextAlignment.Center);
            if(canNext)c.Tool(L.S("Далее по списку"),"arrow",842,569,50,39,()=>{if(section==0)ShopHome(words,items,pageNumber,1);else Find(words,pageNumber+1);});
        }
        c.T(L.S("В наборе")+"  "+Wanted.Length,33,579,408,15,Mint,600);
        c.Rule(30,612,862);
        c.Action(L.S("К моим модам"),30,631,208,46,BackToMods,"back");
        if(Draft.Side!=ModSide.Friend)c.Action(L.S("Добавить по ссылке"),250,631,251,46,()=>ImportMods(),"add",false,true,Mint);
        c.Action(L.S("Открыть Мастерскую"),611,631,281,46,()=>{if(!preview)SteamFiles.Open("steam://openurl/https://steamcommunity.com/app/346110/workshop/");},"external");
    }
    void ImportMods(string initial="")
    {
        var c=Dialog(L.S("Добавить моды"),746,474,BackToMods);
        c.Para(L.S("Вставь ссылку на мод или коллекцию Steam. Подойдёт и список ID через запятую, пробел или с новой строки."),31,79,680,60);
        var input=c.Field(L.S("Список модов"),initial,31,149,684,48000,true);
        c.Para(L.S("Сначала покажем состав. Ссылки проверяются по ID, подписки и файлы не меняются."),31,282,682,85,15,Sub);
        c.Action(L.S("Назад"),31,392,154,50,BackToMods,"back");
        c.Action(L.S("Без сети"),209,392,195,50,c.Validate(272,99,()=>{
            var ids=ModInput.Parse(input.Text);
            if(input.Text.Contains('/'))throw new InvalidDataException(L.S("Для коллекций нужна проверка Steam. Без сети можно вставить только ID модов."));
            ImportPreview(ModInput.Expand(ids,descriptions),()=>ImportMods(input.Text));
        }),"package",false,true,Sub);
        c.Action(L.S("Проверить в Steam"),423,392,292,50,c.Validate(272,99,()=>{
            string raw=input.Text;
            var ids=ModInput.Parse(raw);
            void Back()=>ImportMods(raw);
            if(preview){ImportPreview(ModInput.Expand(ids,descriptions),Back);return;}
            WorkshopRequest(async token=>{
                var details=await SteamSession.DescribeModsAsync(ids,token);
                ulong[] expanded;
                try{expanded=ModInput.Expand(ids,details);}
                catch(InvalidDataException ex){return ()=>ModError(ex,Back);}
                var extra=expanded.Except(ids).ToArray();
                if(extra.Length>0)foreach(var pair in await SteamSession.DescribeModsAsync(extra,token))details[pair.Key]=pair.Value;
                return ()=>{
                    RememberMods(details.Values);
                    if(!expanded.All(id=>details.TryGetValue(id,out var found)&&found.Acceptable)){
                        Info(L.S("Проверь моды"),L.S("Часть ссылок недоступна или относится к другой игре. Проверь список."),Back);return;
                    }
                    TryMod(()=>ImportPreview(ModInput.Expand(ids,details),Back),Back);
                };
            },Back);
        }),"search",true);
    }
    void ImportPreview(ulong[] ids,Action back,int page=0)
    {
        var c=Dialog(L.S("Состав набора"),768,604,back);
        var added=ids.Except(Wanted).Count();
        c.T(L.F($"Всего {ids.Length}   ·   Новых {added}   ·   Совпадает {ids.Length-added}"),31,74,694,16,Mint,600);
        int n=0;
        foreach(ulong id in ids.Skip(page*6).Take(6)){
            var row=c.Sheet(31,117+53*n,706,48);
            row.T((1+page*6+n++).ToString("00"),8,13,40,15,Muted,600,TextAlignment.Center);
            row.T(ModTitle(id),57,11,410,16,Text,600).ToolTip=ModTitle(id);
            row.T(Wanted.Contains(id)?L.S("В наборе"):id.ToString(),482,13,160,14,Sub,500,TextAlignment.Right);
            row.Tool(L.S("Открыть мод")+" · "+id,"external",650,2,48,44,()=>ShowWorkshop(id));
        }
        c.T(L.S("Изменения попадут в черновик."),32,455,510,14,Sub);
        c.Pager(page,ids.Length,6,566,448,i=>ImportPreview(ids,back,i));
        void Apply(bool replace)=>TryMod(()=>{
            Draft.Replace(replace?ids:Wanted.Concat(ids));ResetModFilter();modFilter=ModView.Active;ModRows(0);
        },()=>ImportPreview(ids,back,page));
        c.Action(L.S("Назад"),31,519,155,51,back,"back");
        if(Wanted.Length>0)c.Action(L.S("Заменить набор"),214,519,224,51,()=>Apply(true),"refresh");
        if(added>0)c.Action(L.S("Добавить в конец"),451,519,286,51,()=>Apply(false),"add",true);
        else if(ids.SequenceEqual(Wanted))c.Action(L.S("Готово"),451,519,286,51,BackToMods,"check",true);
    }
    void ModDetails(ulong id,Action? previous=null)
    {
        var m=modList.FirstOrDefault(x=>x.Id==id);bool included=Wanted.Contains(id);
        descriptions.TryGetValue(id,out var item);
        Action back=previous??BackToMods;
        void Again()=>ModDetails(id,back);
        var c=Dialog(ModTitle(id),782,624,back);
        c.T("Steam ID "+id+"   ·   "+ModStatus(id,included),31,71,716,15,Mint,600);
        void Amount(int x,string title,string value){
            var f=c.Sheet(x,113,230,92);
            f.T(title,17,14,196,14,Sub);f.T(value,17,43,196,21,Text,650);
        }
        Amount(31,L.S("В игре"),m==null?"—":SizeText(m.GameBytes));
        Amount(275,L.S("Кэш Steam"),m==null?"—":SizeText(m.CacheBytes));
        Amount(520,L.S("Обновлён в Steam"),item?.Updated>0?DateTimeOffset.FromUnixTimeSeconds(item.Updated).LocalDateTime.ToString("d",L.Culture):"—");
        var related=item?.Children??[];
        var missing=related.Except(Wanted).ToArray();
        c.T(L.S("Опубликованные связи"),31,231,701,18,Text,600);
        string desc=item?.Found!=true?L.S("Нажми «Сверить со Steam», чтобы получить описание."):related.Length==0?
            L.S("У Steam нет сведений о дополнительных связях. Проверь требования на странице мода."):
            string.Join("  ·  ",related.Take(6).Select(ModTitle))+(related.Length>6?"   …":"");
        c.Para(desc,31,267,714,80,15,Sub);
        if(missing.Length>0&&item?.Acceptable==true&&Draft.Side!=ModSide.Friend)
            c.Action(L.S("Посмотреть зависимости")+"   "+missing.Length,31,351,352,42,()=>ImportPreview(missing,Again),"branch",false,false,Mint);
        c.Action(L.S("Сверить со Steam"),500,348,251,45,()=>LookupMods([id],Again),"refresh",false,true,Mint);
        c.Rule(31,413,719);
        string warning=Draft.Side==ModSide.Friend?L.S("Набор друга доступен только для просмотра."):
            included?L.S("Убрать из набора можно без удаления файлов и отмены подписки."):
            L.S("Добавление в набор не оформляет подписку. Для загрузки открой мод в Steam.");
        c.Para(warning,31,439,714,67,15,Sub);
        c.Action(L.S("Назад"),31,540,130,50,back,"back");
        if(Draft.Side!=ModSide.Friend&&(included||item?.Found!=true||item.Acceptable))
            c.Action(included?L.S("Убрать из набора"):L.S("Добавить в набор"),174,540,276,50,()=>ModifyMod(id,back),included?"minus":"add");
        c.Action(L.S("Открыть мод"),464,540,287,50,()=>ShowWorkshop(id),"external",true);
    }
}
