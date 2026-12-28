namespace ArkLite;

internal sealed record RateItem(string Key,string Caption,bool Game=false,decimal Normal=1m,
    decimal Range=5m,decimal Step=.05m,decimal Min=.000001m,decimal Max=10000m)
{
    internal string Section=>Game?GameSettings.ModeSection:GameSettings.ServerSection;
    internal decimal Read(string source)
    {
        if(!decimal.TryParse(source.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)
           ||!Accept(n))throw new InvalidDataException(L.S(Caption)+"   ·   "+L.F($"Допустимо от {Min:0.######} до {Max:0.######}."));
        return n;
    }
    internal bool Accept(decimal n)=>n>=Min&&n<=Max&&decimal.Round(n,6)==n;
    internal string Title=>L.S(Caption);
}
internal static class WorldRates
{
    internal static string[] Groups=>[L.S("Основные"),L.S("Разведение"),L.S("Персонаж"),L.S("Динозавры"),L.S("Мир"),L.S("Уровни игрока"),L.S("Уровни дино")];
    static RateItem Stat(bool pet,int id,string title,decimal normal=1)=>new(
        (pet?"PerLevelStatsMultiplier_DinoTamed":"PerLevelStatsMultiplier_Player")+"["+id+"]",
        title,true,normal,5,.01m);
    // The first six positions retain the 2.0 ServerPlan contract. Optional keys
    // are written only if present in a profile or edited by the user.
    internal static readonly RateItem[] Items=[
        new("XPMultiplier","Опыт",Range:10,Step:.1m),
        new("TamingSpeedMultiplier","Приручение",Range:20,Step:.1m),
        new("HarvestAmountMultiplier","Сбор ресурсов",Range:10,Step:.1m),
        new("EggHatchSpeedMultiplier","Инкубация",true,Range:50,Step:.1m),
        new("BabyMatureSpeedMultiplier","Взросление",true,Range:50,Step:.1m),
        new("MatingIntervalMultiplier","Интервал спаривания",true,Range:2,Step:.01m),
        new("BabyCuddleIntervalMultiplier","Интервал заботы",true,Range:2,Step:.01m),
        new("BabyFoodConsumptionSpeedMultiplier","Голод детёнышей",true,Range:10),
        new("BabyImprintAmountMultiplier","Прирост привязанности",true,Range:10),
        new("BabyImprintingStatScaleMultiplier","Бонус привязанности",true),
        new("BabyCuddleGracePeriodMultiplier","Запас времени на заботу",true),
        new("BabyCuddleLoseImprintQualitySpeedMultiplier","Потеря привязанности",true),
        new("PlayerDamageMultiplier","Наносимый урон"),
        new("PlayerResistanceMultiplier","Входящий урон"),
        new("PlayerCharacterFoodDrainMultiplier","Голод",Min:0),
        new("PlayerCharacterWaterDrainMultiplier","Жажда",Min:0),
        new("PlayerCharacterStaminaDrainMultiplier","Расход выносливости",Min:0),
        new("PlayerCharacterHealthRecoveryMultiplier","Восстановление здоровья"),
        new("DinoDamageMultiplier","Наносимый урон"),
        new("DinoResistanceMultiplier","Входящий урон"),
        new("DinoCharacterFoodDrainMultiplier","Голод",Min:0),
        new("DinoCharacterStaminaDrainMultiplier","Расход выносливости",Min:0),
        new("DinoCharacterHealthRecoveryMultiplier","Восстановление здоровья"),
        new("DinoCountMultiplier","Численность дино",Range:3),
        new("DayCycleSpeedScale","Скорость суток"),
        new("DayTimeSpeedScale","Скорость дня"),
        new("NightTimeSpeedScale","Скорость ночи",Range:10),
        new("ResourcesRespawnPeriodMultiplier","Возврат ресурсов",Range:3,Step:.01m),
        new("DifficultyOffset","Сложность",Range:1,Step:.01m,Min:0,Max:1),
        new("OverrideOfficialDifficulty","Предел сложности",Normal:0,Range:10,Step:.1m,Min:0),
        Stat(false,0,"Здоровье"),Stat(false,1,"Выносливость"),Stat(false,7,"Вес"),
        Stat(false,8,"Урон в ближнем бою"),Stat(false,9,"Скорость движения"),Stat(false,10,"Стойкость"),
        Stat(true,0,"Здоровье",.2m),Stat(true,1,"Выносливость"),Stat(true,7,"Вес"),
        Stat(true,8,"Урон в ближнем бою",.17m),Stat(true,9,"Скорость движения"),Stat(true,4,"Пища")];
    internal static readonly Dictionary<string,RateItem> Optional=Items.Skip(6).ToDictionary(x=>x.Key,StringComparer.Ordinal);
    internal static void Check(Dictionary<string,decimal>? values)
    {
        if(values==null)return;
        foreach(var (key,value) in values){
            if(!Optional.TryGetValue(key,out var item)||!item.Accept(value))throw new InvalidDataException(L.S("Некорректные настройки сервера."));
        }
    }
    internal static Dictionary<string,decimal> Load(IniDoc user,IniDoc game){
        var found=new Dictionary<string,decimal>();
        foreach(var item in Optional.Values){
            string? raw=(item.Game?game:user).Get(item.Section,item.Key);
            if(raw==null)continue;
            try{found[item.Key]=item.Read(raw);}
            catch(InvalidDataException){} // Keep unfamiliar settings untouched on disk.
        }
        return found;
    }
    internal static void Write(IniDoc user,IniDoc game,ServerPlan plan)
    {
        foreach(var (key,value) in plan.Tweaks??[]){
            var item=Optional[key];
            var target=item.Game?game:user;
            var old=target.Get(item.Section,key);
            if(old!=null&&decimal.TryParse(old,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var before)&&before==value)continue;
            target.Change(new(item.Section,key,key=="OverrideOfficialDifficulty"&&value==0?null:value.ToString("0.######",CultureInfo.InvariantCulture)));
        }
        if(plan.SinglePlayer is bool on)
            game.Change(new(GameSettings.ModeSection,"bUseSingleplayerSettings",on?"True":"False"));
    }
    internal static Dictionary<string,decimal> Combined(ServerPlan plan)
    {
        var values=new Dictionary<string,decimal>(plan.Tweaks??[]);
        foreach(var pair in plan.Flags){
            var parts=pair.Split('=');
            var item=Optional.Values.FirstOrDefault(i=>i.Key.Equals(parts[0],StringComparison.OrdinalIgnoreCase));
            if(item!=null&&parts.Length==2){
                try{values[item.Key]=item.Read(parts[1]);}catch(InvalidDataException){}
            }
        }
        return values;
    }
}
internal sealed class RateDraft
{
    // Index 1 keeps the former Comfort rates. A preset never changes server access,
    // map, save, mods, single-player bonuses or custom advanced multipliers.
    internal static readonly decimal[][] Presets=[
        [1,1,1,1,1,1], [2,3,2,5,5,.5m], [5,10,5,20,15,.1m],
        [2,5,3,8,8,.35m], [.75m,.8m,.75m,1,1,1]];
    internal static string[] Names=>[L.S("По 1×"),L.S("С друзьями"),L.S("Быстрый рост"),L.S("Соло"),L.S("Хардкор")];
    readonly ServerPlan plan;
    readonly Dictionary<string,decimal> values;
    readonly Dictionary<string,decimal> modified=[];
    readonly decimal[] basic;
    internal bool? SinglePlayer;
    internal RateDraft(ServerPlan input)
    {
        plan=input;values=WorldRates.Combined(input);basic=input.Rates.Values();SinglePlayer=input.SinglePlayer;
    }
    internal decimal Get(int index)
    {
        var item=WorldRates.Items[index];
        return index<6?basic[index]:modified.GetValueOrDefault(item.Key,values.GetValueOrDefault(item.Key,item.Normal));
    }
    internal void Set(int index,decimal value)
    {
        var item=WorldRates.Items[index];
        if(!item.Accept(value))throw new InvalidDataException(L.S("Некорректные настройки сервера."));
        if(index<6)basic[index]=value;
        else if(values.GetValueOrDefault(item.Key,item.Normal)==value)modified.Remove(item.Key);
        else modified[item.Key]=value;
    }
    internal void Preset(int set)=>Presets[set].CopyTo(basic,0);
    internal int Selected=>Array.FindIndex(Presets,p=>p.SequenceEqual(basic));
    internal ServerPlan Build()
    {
        var extra=new Dictionary<string,decimal>(plan.Tweaks??[]);
        foreach(var pair in modified)extra[pair.Key]=pair.Value;
        var flags=plan.Flags.Where(f=>!modified.Keys.Contains(f.Split('=')[0],StringComparer.OrdinalIgnoreCase)).ToArray();
        var rates=new Rates(basic[0],basic[1],basic[2],basic[3],basic[4],basic[5]);
        return (plan with{Rates=rates,Tweaks=extra,Flags=flags,SinglePlayer=SinglePlayer,RatesUnconfirmed=false}).Checked();
    }
}
