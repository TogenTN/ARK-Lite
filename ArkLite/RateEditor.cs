using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    void RateEditor(ServerPlan plan,int firstGroup=0,Action<ServerPlan>? accept=null,Action? back=null,string? area=null)
    {
        var draft=new RateDraft(plan);
        bool running=accept==null&&(preview?previewServer:ServerRoot is {} root&&LocalServer.Find(root)!=null);
        void Render(int group)
        {
            var c=Dialog(L.S("Рейты и разведение"),968,722,back);
            var groups=WorldRates.Groups;
            string[] icons=["fast","leaf","people","game","maps","balance","balance"];
            c.T(area??plan.Info.World.Label+"   ·   "+plan.Save,32,66,875,15,Sub,500);
            var fields=new TextBox[6];
            var alert=c.T("",31,584,898,15,Danger,600,TextAlignment.Left,43,true);
            bool CommitPage()
            {
                var parsed=new decimal[6];
                for(int i=0;i<6;i++){
                    try{parsed[i]=WorldRates.Items[group*6+i].Read(fields[i].Text);}
                    catch(InvalidDataException e){
                        fields[i].Focus();fields[i].SelectAll();alert.Text=e.Message;return false;
                    }
                }
                for(int i=0;i<6;i++)draft.Set(group*6+i,parsed[i]);
                return true;
            }
            for(int i=0;i<groups.Length;i++){
                int idx=i;
                var f=c.Hit(groups[i],26,116+i*60,203,50,()=>{if(group!=idx&&CommitPage())Render(idx);},
                    group==i?Deep:"Transparent",group==i?Mint:null).Face();
                f.Icon(icons[i],14,14,22,group==i?Mint:Sub);
                f.T(groups[i],48,13,147,16,group==i?Text:Sub,600);
            }
            c.Box(246,113,1,445,Line,0);
            var presets=RateDraft.Names;
            var profileBar=c.Panel(272,113,665,54);
            void Presets(int active)
            {
                profileBar.Children.Clear();
                int[] order=[0,3,1,4,2];
                for(int i=0;i<order.Length;i++){
                    int n=order[i];
                    var button=profileBar.Hit(presets[n],i*134,0,126,43,()=>{draft.Preset(n);Render(0);},
                        n==active?Deep:Card,n==active?Mint:Line);
                    button.Face().T(presets[n],4,10,118,15,n==active?Mint:Sub,600,TextAlignment.Center);
                    button.Hint(string.Join("\n",RateDraft.Presets[n].Select((v,k)=>Rates.Titles[k]+"  ×"+v.ToString("0.##",L.Culture))));
                }
            }
            if(group==0)Presets(draft.Selected);
            else profileBar.T(groups[group],1,4,656,23,Text,650);
            for(int i=0;i<6;i++){
                int id=group*6+i;
                var item=WorldRates.Items[id];
                double y=171+i*57;
                var help=RateHelp.For(item);
                c.T(item.Title,273,y+10,229,16,Text,550).Hint(help);
                var value=draft.Get(id);
                string Format(decimal n)=>n.ToString("0.######",L.Culture);
                var box=c.Field("",Format(value),821,y,113,16);
                fields[i]=box;
                box.HorizontalContentAlignment=HorizontalAlignment.Center;
                AutomationProperties.SetName(box,item.Title);box.Hint(help);
                var slider=c.At(new Slider{
                    Style=(Style)Application.Current.FindResource("RateSlider"),
                    Minimum=0,Maximum=(double)item.Range,Value=(double)Math.Min(item.Range,value),
                    TickFrequency=(double)item.Step,IsSnapToTickEnabled=true,
                    SmallChange=(double)item.Step,LargeChange=(double)item.Step*5,
                    Foreground=B(Mint)},510,y+2,287,38);
                AutomationProperties.SetName(slider,item.Title);
                slider.Hint(help);
                bool sync=false;
                void SyncPreset(){
                    if(group==0){
                        int active=Array.FindIndex(RateDraft.Presets,set=>set.Select((n,j)=>
                            decimal.TryParse(fields[j].Text.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var parsed)&&n==parsed).All(b=>b));
                        Presets(active);
                    }
                    alert.Text="";
                }
                slider.ValueChanged+=(_,_)=>{
                    if(sync)return;
                    sync=true;
                    var n=Math.Round((decimal)slider.Value,6);
                    if(n<item.Min){n=item.Step;slider.Value=(double)n;}
                    box.Text=Format(n);
                    sync=false;SyncPreset();
                };
                box.TextChanged+=(_,_)=>{
                    if(sync)return;
                    if(decimal.TryParse(box.Text.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)&&item.Accept(n)){
                        sync=true;slider.Value=(double)Math.Min(n,item.Range);sync=false;
                    }
                    SyncPreset();
                };
            }
            string hint=group switch{
                0=>L.S("Набор меняет только эти шесть значений. Чем меньше интервал, тем чаще спаривание."),
                1=>L.S("Меньший интервал заботы означает более частые просьбы детёнышей."),
                2 or 3=>L.S("Входящий урон ниже 1 уменьшает получаемый урон."),
                4=>L.S("Скорость выше 1 сокращает фазу суток. Предел сложности 0 оставляет выбор игре."),
                _=>L.S("Прибавка за одно очко уровня. Значения для приручённых дино могут отличаться от 1.")};
            c.Para(hint,274,519,659,61,16,Sub);
            bool single=draft.SinglePlayer==true;
            var option=c.Hit(L.S("Бонусы одиночной игры"),28,538,205,41,()=>{
                if(CommitPage()){draft.SinglePlayer=!single;Render(group);}
            }).Hint(L.S("Бонусы одиночной игры дополнительно меняют часть множителей.")).Face();
            option.Toggle(4,10,single);option.T(L.S("Бонусы соло"),58,8,143,15,single?Mint:Sub,600);
            if(plan.RatesUnconfirmed)alert.Text=L.S("Вместо неизвестных значений указано 1. Проверь все рейты перед сохранением.");
            else if(single){alert.Text=L.S("Бонусы одиночной игры дополнительно меняют часть множителей.");alert.Foreground=B(Gold);}
            else if(running){alert.Text=L.S("Сервер работает. Изменения вступят в силу после перезапуска.");alert.Foreground=B(Gold);}
            c.Rule(30,629,908);
            c.Action(L.S("Отмена"),30,647,159,49,back??Dismiss);
            c.T(L.S("Применится при следующем запуске"),209,659,411,16,Sub,500);
            c.Action(L.S("Сохранить рейты"),643,647,294,49,()=>{
                if(!CommitPage())return;
                if(accept!=null)accept(draft.Build());
                else {KeepHost(draft.Build());Draw();}
            },"check",true);
        }
        Render(firstGroup);
    }
}
