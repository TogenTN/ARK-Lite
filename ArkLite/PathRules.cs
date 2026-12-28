namespace ArkLite;
internal static class PathRules
{
    static readonly string[] Extensions={".uasset",".umap",".sm4",".sm5",".splt",".archive",".uexp",".ubulk",".locres",".pak",".tfc",".upk"};
    static readonly string[] MapMods={"TheCenter","Ragnarok","Valguero","CrystalIsles","LostIsland","FjordurOfficial","Fjordur","Aquatica"};
    static readonly string[] Forbidden={"Config","Saved","SaveGames","Binaries","BattlEye","Plugins","Logs","Crashes","Cache","Workshop"};
    static bool InList(ReadOnlySpan<char> name,string[] values)
    {
        foreach(var v in values)if(name.Equals(v,StringComparison.OrdinalIgnoreCase))return true;
        return false;
    }
    internal static bool AllowedFolder(string name,bool inMods)
        =>!Forbidden.Contains(name,StringComparer.OrdinalIgnoreCase) && (!inMods||MapMods.Contains(name,StringComparer.OrdinalIgnoreCase));
    internal static bool Eligible(string relative,long size)
    {
        if(size<16384 || size>=4L*Storage.GiB) return false;
        ReadOnlySpan<char> p=relative.Replace('/','\\').AsSpan();
        if(!InList(Path.GetExtension(p),Extensions)||p.Contains(':'))return false;
        if(!(p.StartsWith(@"ShooterGame\Content\",StringComparison.OrdinalIgnoreCase)
            ||p.StartsWith(@"ShooterGame\SeekFreeContent\",StringComparison.OrdinalIgnoreCase)
            ||p.StartsWith(@"Engine\Content\",StringComparison.OrdinalIgnoreCase)))return false;
        bool needMap=false;
        foreach(var range in p.Split('\\')){
            var part=p[range];
            if(part.IsEmpty || part.SequenceEqual(".") || part.SequenceEqual("..") || InList(part,Forbidden))return false;
            if(needMap&&!InList(part,MapMods))return false;
            needMap=part.Equals("Mods",StringComparison.OrdinalIgnoreCase);
        }
        return !needMap;
    }
    internal static void CheckRelative(string relative)
    {
        if(string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Length>1600)
            throw new InvalidDataException(L.S("Небезопасный путь в списке файлов."));
        foreach(var part in relative.Split('\\','/'))
        {
            if(part.Length is 0 or >255 || part.EndsWith(' ') || part.EndsWith('.') || part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                throw new InvalidDataException(L.S("Недопустимый компонент пути."));
            var word=part.Split('.')[0].Trim().ToUpperInvariant();
            if(word is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
                word.Length==4 && (word.StartsWith("LPT")||word.StartsWith("COM")) && ("0123456789¹²³".Contains(word[3])))
                throw new InvalidDataException(L.S("Зарезервированное имя файла."));
        }
    }
    internal static string FileUnder(string root,string relative)
    {
        CheckRelative(relative);
        string basePath=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))+Path.DirectorySeparatorChar;
        string full=Path.GetFullPath(Path.Combine(root,relative));
        if(!full.StartsWith(basePath,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(L.S("Выход за пределы папки игры."));
        return full;
    }
    internal static void CheckNoLinks(string path)
    {
        string full=Path.GetFullPath(path);
        if(full.StartsWith(@"\\") || full.Length<3 || !char.IsAsciiLetter(full[0]) || full[1]!=':')
            throw new IOException(L.S("Выбери локальный диск NTFS с буквой."));
        string current=full[..3];
        foreach(string part in full[3..].Split('\\',StringSplitOptions.RemoveEmptyEntries))
        {
            current=Path.Combine(current,part);
            try {
                if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException(L.S("В пути есть ссылка или точка подключения. Выбери обычную папку на локальном диске."));
            } catch(FileNotFoundException) {break;} catch(DirectoryNotFoundException) {break;}
        }
    }
    internal static void RequireNtfs(string path)
    {
        CheckNoLinks(path);
        DriveInfo drive=new(Path.GetPathRoot(Path.GetFullPath(path))!);
        if(!drive.IsReady || drive.DriveType!=DriveType.Fixed || !drive.DriveFormat.Equals("NTFS",StringComparison.OrdinalIgnoreCase))
            throw new IOException(L.S("Для сжатия нужен локальный диск NTFS."));
    }
}
