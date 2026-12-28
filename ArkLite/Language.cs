using System.Windows;
using System.Text.RegularExpressions;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed record Language(string Id,string Native,string English,string Locale);
internal static class L
{
    internal static readonly Language[] All=[
        new("ru","Русский","Russian","ru-RU"),new("uk","Українська","Ukrainian","uk-UA"),
        new("en","English","English","en-US"),new("es","Español","Spanish","es-ES"),
        new("zh","简体中文","Simplified Chinese","zh-CN")];
    static int column;
    internal static Language Current=>All[column];
    internal static string Code=>Current.Id;
    internal static CultureInfo Culture=>CultureInfo.GetCultureInfo(Current.Locale);
    static readonly Regex Holes=new(@"\{\d+(?:,[^}:]+)?(?::[^}]+)?\}",RegexOptions.CultureInvariant);
    internal static readonly Dictionary<string,string[]> Entries=Read();
    internal static bool Strict {get;set;}
    static Dictionary<string,string[]> Read()
    {
        var result=new Dictionary<string,string[]>(StringComparer.Ordinal);
        using var stream=typeof(L).Assembly.GetManifestResourceStream("ArkLite.Languages")??throw new InvalidDataException("Missing locale data");
        using var reader=new StreamReader(stream,Encoding.UTF8);
        if(!string.Equals(reader.ReadLine(),string.Join('\t',All.Select(l=>l.Id))))throw new InvalidDataException("Invalid language columns.");
        while(reader.ReadLine() is string line){
            if(string.IsNullOrWhiteSpace(line))continue;
            var row=line.Split('\t').Select(s=>s.Replace(@"\n","\n")).ToArray();
            if(row.Length!=All.Length||row.Any(string.IsNullOrWhiteSpace)||!result.TryAdd(row[0],row))throw new InvalidDataException("Invalid locale row "+row[0]);
        }
        return result;
    }
    internal static void Select(string? code)
    {
        int id=Array.FindIndex(All,x=>x.Id.Equals(code,StringComparison.OrdinalIgnoreCase));
        column=id<0?2:id;
    }
    internal static string S(string source)
    {
        if(column==0||source.Length==0)return source;
        string key=source.Trim();
        if(!Entries.TryGetValue(key,out var row)){
            if(Strict)throw new InvalidDataException("Missing string: "+source);
            return source;
        }
        if(source.Length==key.Length)return row[column];
        int start=source.IndexOf(key,StringComparison.Ordinal);
        return source[..start]+row[column]+source[(start+key.Length)..];
    }
    internal static string F(FormattableString original)
    {
        if(column==0)return original.ToString(Culture);
        var holes=Holes.Matches(original.Format);
        var key=Holes.Replace(original.Format,"~");
        var pattern=S(key);
        if(pattern.Count(x=>x=='~')!=holes.Count){
            if(Strict)throw new InvalidDataException("Mismatched placeholder: "+original.Format);
            return original.ToString(Culture);
        }
        int i=0;string text=Regex.Replace(pattern,"~",_=>holes[i++].Value);
        return string.Format(Culture,text,original.GetArguments());
    }
}
internal sealed partial class Launcher
{
    void Languages()
    {
        var c=Dialog(L.S("Язык интерфейса")+(L.Code=="en"?"":"   /   Language"),610,598);
        c.Para(L.S("Выбери язык. Интерфейс обновится сразу, язык игры останется прежним."),31,71,550,46,14,Sub);
        for(int i=0;i<L.All.Length;i++){
            var item=L.All[i];bool current=L.Code==item.Id;
            var b=c.Hit(item.Native,31,120+i*75,548,65,()=>{
                L.Select(item.Id);if(!preview)Save2();Draw();
            },current?Deep:Card,current?Mint:Line);
            var row=b.Face();
            row.Box(15,12,44,41,"#0B161E",9);
            row.T(item.Id.ToUpperInvariant(),15,21,44,15,Mint,650,TextAlignment.Center);
            row.T(item.Native,76,17,201,19,Text,650);
            row.T(item.English,280,21,202,14,Sub);
            row.Mark(504,21,current,true);
        }
        c.Rule(30,504,550);
        c.Icon("globe",32,538,22,Mint);
        c.T("Ctrl + L    ·    "+L.Current.Native,67,537,292,16,Sub,600);
        c.Action(L.S("Готово"),390,523,189,50,Dismiss,"check",true);
    }
}
