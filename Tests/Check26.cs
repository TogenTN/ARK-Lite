using System.IO;
using System.Text;
using ArkLite;

internal static partial class Program
{
    static void Check26(string root)
    {
        string temp=Fixture(root);
        try{
            const string one="https://steamcommunity.com/sharedfiles/filedetails/?id=12&searchtext=a";
            const string two="https://steamcommunity.com/workshop/filedetails/?id=99";
            Assert(ModInput.Parse(one+" 13\n12;13, "+two).SequenceEqual<ulong>([12UL,13,99]),"Workshop URLs, order and duplicates");
            foreach(string value in new[]{" ","-1","0",";","ftp://steamcommunity.com/sharedfiles/filedetails/?id=42",
                "https://example.org/?id=1",one+"&id=15",one.Replace(".com/",".com.attacker.invalid/"),one.Replace("id=12","id=+12"),
                "123x",one.Replace("id=12","id=2%091"),"steam://run/346110","10000000000000000000","not.id","2\0",
                one.Replace("steamcommunity.com","bad@steamcommunity.com"),string.Join(",",Enumerable.Range(1,201))})
                Rejected(()=>ModInput.Parse(value),"reject invalid pasted text");
            var list=new ModDraft(ModSide.Solo,[8,10,20]);
            list.Move(20,0);Assert(list.OrderChanged&&list.Items.SequenceEqual<ulong>([20UL,8,10]),"move up");
            list.Move(8,2);Assert(list.Items.SequenceEqual<ulong>([20UL,10,8]),"move down");
            list.Toggle(8);list.Toggle(7);
            Assert(list.Removed.SequenceEqual<ulong>([8UL])&&list.Added.SequenceEqual<ulong>([7UL]),"diff excludes moved mods");
            for(int i=0;i<4;i++)list.Undo();
            Assert(!list.CanUndo&&!list.Dirty&&!list.OrderChanged&&list.Source.SequenceEqual<ulong>([8UL,10,20]),"multi-level undo");
            var locked=new ModDraft(ModSide.Friend,[25]);
            Rejected(()=>locked.Toggle(22),"friend list is read only");
            list.Replace(Enumerable.Range(1,200).Select(i=>(ulong)i));
            Rejected(()=>list.Toggle(201),"too many together");Assert(list.Items.Length==200,"failed append doesn't change draft");
            list.Undo();
            var catalog=new Dictionary<ulong,PublicMod>{
                [8]=new(8,"S Plus",346110,9,100,[20],false,true),
                [10]=new(10,"Super Glass",346110,15,100,[],false,true),
                [20]=new(20,"Super Plus",346110,99,100,[],false,true),
                [40]=new(40,"A collection",346110,8,10,[10,8],true,true),
                [50]=new(50,"Something else",11,8,1,[],false,true)};
            ModState[] locals=[new(8,"Sky",true,500,100,9,true),new(10,"Glass",true,500,100,9,true),new(70,"Dino",false,0,10,0,false)];
            Assert(ModInput.Expand([40,10,20],catalog).SequenceEqual<ulong>([10UL,8,20]),"collection child order and dedupe");
            Rejected(()=>ModInput.Expand([50],catalog),"other game excluded");
            catalog[40]=catalog[40] with{Children=[8,50]};
            Rejected(()=>ModInput.Expand([40],catalog),"don't silently partially apply collection");
            catalog[40]=catalog[40] with{Truncated=true,Children=[8]};
            Rejected(()=>ModInput.Expand([40],catalog),"truncated collections rejected");
            Assert(list.Visible(locals,catalog,"super",ModView.All).SequenceEqual<ulong>([10UL,20]),"search by title");
            Assert(list.Visible(locals,catalog,"70",ModView.All).Single()==70,"search by ID");
            Assert(list.Visible(locals,catalog,"",ModView.Attention).SequenceEqual<ulong>([10UL,20]),"missing and stale");
            Assert(list.Visible(locals,catalog,"",ModView.Active).SequenceEqual<ulong>([8UL,10,20]),"selected order");
            Assert(list.Visible(locals,catalog,"",ModView.All).Last()==70,"cache only visible");
            string file=Path.Combine(temp,"modsets.json");
            var shelf=ModShelf.Read(file).Change("A",[8,10]).Change("B",[20]).Change("a",[10,8]);
            LocalStore.Save(file,shelf);
            var sets=ModShelf.Read(file);
            Assert(sets.Sets.Length==2&&sets.Sets[0].Ids.SequenceEqual<ulong>([10UL,8]),"case-insensitive replace and disk roundtrip");
            Assert(sets.Change("b",null).Sets.Length==1,"preset removal");
            Rejected(()=>sets.Change("../bad",[]),"no paths in labels");
            Rejected(()=>sets.Change("test",[0]),"zero invalid");
            LocalStore.Save(file,new ModShelf(1,[new("A",[8,8])]));
            Rejected(()=>ModShelf.Read(file),"reject corrupt or duplicate entries");
            var lib=new Library(Path.Combine(temp,"Steam"));
            Directory.CreateDirectory(GameSettings.Config(lib.Game,false));
            var gameExe=Path.Combine(lib.Game,Catalog.Exe);
            Directory.CreateDirectory(Path.GetDirectoryName(gameExe)!);
            File.WriteAllText(gameExe,"test stub");
            File.WriteAllText(lib.Acf,"\"AppState\" { \"appid\" \"346110\" \"installdir\" \"ARK\" \"StateFlags\" \"4\" \"buildid\" \"12345\" \"SizeOnDisk\" \"50331648\" \"InstalledDepots\" { \"346111\" { \"manifest\" \"1\" } } }");
            string unpacked=Workshop.InstalledFolder(lib.Game);
            string cache=Path.Combine(lib.Apps,@"workshop\content\346110\70\WindowsNoEditor");
            Directory.CreateDirectory(cache);
            foreach(int id in new[]{8,10}){
                Directory.CreateDirectory(Path.Combine(unpacked,id.ToString()));
                File.WriteAllText(Path.Combine(unpacked,id+".mod"),"ok");
                File.WriteAllText(Path.Combine(unpacked,id.ToString(),"asset.uasset"),"data");
            }
            File.WriteAllText(Path.Combine(unpacked,"20.mod"),"orphan");
            File.WriteAllText(Path.Combine(unpacked,"0.mod"),"map");
            using(var b=new BinaryWriter(File.Create(Path.Combine(cache,"mod.info")))){b.Write(6);b.Write(Encoding.UTF8.GetBytes("Hello\0"));}
            using var j=new Job(_=>{});
            var found=Workshop.Scan([lib,lib],lib.Game,j);
            Assert(found.Length==4&&found.First(x=>x.Id==70) is {Title:"Hello",Ready:false,CacheBytes:10},"Steam metadata and no cache double count");
            Assert(found.First(x=>x.Id==20) is {Ready:false,GameBytes:6},"incomplete installed item");
            using(var job=new Job(_=>{})){
                job.Cancel();bool stopped=false;
                try{Workshop.Scan([lib],lib.Game,job);}catch(OperationCanceledException){stopped=true;}
                Assert(stopped,"stop scan");
            }
            string ini=GameSettings.UserFile(lib.Game,false);
            string initial="[ServerSettings]\n; comment\nActiveMods=10,8\nOther=🦖\n[Other]\nActiveMods=99\n";
            File.WriteAllText(ini,initial,Encoding.Unicode);
            var original=File.ReadAllBytes(ini);
            var game=Installed.Read(lib)!;
            var d=new ModDraft(ModSide.Solo,SoloMods.Read(lib.Game));
            d.Move(8,0);d.Toggle(70);
            Rejected(()=>SoloMods.Apply(game,d),"don't enable a Steam cache without ARK files");
            d.Undo();
            string download=Path.Combine(lib.Apps,@"workshop\downloads\346110");
            Directory.CreateDirectory(download);
            string partial=Path.Combine(download,"unfinished");
            File.WriteAllText(partial,"partial");
            Rejected(()=>SoloMods.Apply(game,d),"no changes while Workshop downloads");
            File.Delete(partial);
            string acf=Path.Combine(lib.Apps,@"workshop\appworkshop_346110.acf");
            File.WriteAllText(acf,"\"AppWorkshop\" { \"WorkshopItemsInstalled\" { \"8\" { \"manifest\" \"1\" } } \"WorkshopItemDetails\" { \"8\" { \"manifest\" \"2\" } } }");
            Rejected(()=>SoloMods.Apply(game,d),"Steam update pending");
            File.Delete(acf);
            Assert(File.ReadAllBytes(ini).SequenceEqual(original),"failed applies leave INI alone");
            File.WriteAllText(ini,initial.Replace("10,8","8"),Encoding.Unicode);
            Rejected(()=>SoloMods.Apply(game,d),"external load order change");
            File.WriteAllBytes(ini,original);
            if(!SteamFiles.GameActive()){
                SoloMods.Apply(game,d);
                Assert(File.ReadAllText(ini)==initial.Replace("10,8","8,10"),"only intended ActiveMods changed");
                Assert(File.ReadAllBytes(Directory.GetFiles(Path.GetDirectoryName(ini)!,"*.arklite-mods-*.bak").Single()).SequenceEqual(original),"byte-identical prior INI");
                Assert(!File.Exists(GameSettings.UserFile(lib.Game,true)),"no server edits");
                var clear=new ModDraft(ModSide.Solo,SoloMods.Read(lib.Game));clear.Replace([]);
                SoloMods.Apply(game,clear);
                Assert(SoloMods.Read(lib.Game).Length==0,"deliberate empty loadout");
            }
        }finally{EndFixture(root,temp);}
        Console.WriteLine("PASS "+checks+" mod manager assertions.");
    }
}
