namespace ArkLite;
internal sealed partial class Launcher
{
    internal const int ExampleCount=226;
    bool exampleAutoSave,exampleReset;
    HostPhase? phaseExample;
    bool exampleRcon;
    string exampleAmount="";
    long? exampleFree;
    bool exampleResume;
    static AsaList DemoAsa()
    {
        long[] changes=[204769201955,8778992173,6781798664,5323180022,8431339982,12025454661,21243239800,19098752049,7378572999,25445263418];
        var parts=AsaCatalog.Packs.Where(p=>p.Depot!=2849450).Select((p,i)=>
            new AsaPart(new(p.Depot,1,p.Size(Branch.Public),p.Dlc),changes[i],3)).ToArray();
        var game=new AsaInstall(new(@"F:\SteamLibrary",AsaInstall.Id),27640054,4,372124472279,1440620784,319275795723,319275795723,
            parts.Select(p=>p.Depot).ToArray(),27640054,true);
        var items=new[]{1498353894L,202843583712L,596588048L}.Select((bytes,i)=>
            new AsaItem("demo",new("demo",bytes,[]),new(1,1,1,bytes,100),i==2?530000000:bytes,
                i==2?PackMode.Fast:null,i==1,i==2,i!=2,i==0)).ToArray();
        return new(new(game,parts,items.Select(x=>x.Package).ToArray()),items);
    }
    static BenchPair DemoComparison {
        get{
            var item=new BenchSample("TheIsland","preaquatica",19239750,"358.25",new string('A',64),new string('B',64),
                DateTime.UtcNow.AddHours(-2),75.6,9050000000,154200000000,61.4,true);
            return new(item,item with{When=DateTime.UtcNow,LoadSeconds=74.2,PeakRam=9170000000,Disk=89200000000,Fps=60.8});
        }
    }
    // The preview reproduces the anonymized example in TESTS.md. Production always scans the selected folder.
    static SpaceReport ExampleSpace => new(130040, 468374859776, 241997144064, 0){
        Groups=[new(Area.Maps,"Lost Island",35746521088,7598),
            new(Area.Maps,"Genesis 2",32696291328,14437),
            new(Area.Base,"",30075244544,46787),
            new(Area.Maps,"Crystal Isles",23637151744,3928),
            new(Area.Maps,"Genesis 1",21404917760,23068),
            new(Area.Maps,"Fjordur",18364497920,5316),
            new(Area.Maps,"Extinction",16828305408,9149),
            new(Area.Maps,"Aberration",13316993024,7952),
            new(Area.Maps,"Ragnarok",12347932672,2414),
            new(Area.Maps,"Valguero",10926813184,2148),
            new(Area.Maps,"The Island",9024241664,310),
            new(Area.Maps,"Scorched Earth",8819720192,5115),
            new(Area.Maps,"The Center",5668052992,1438),
            new(Area.Saves,"",2718998528,374),
            new(Area.Maps,"",421462016,6)]
    };
    ulong[] previewMods=[];
    bool previewServer;
    void ResetExample2()
    {
        phaseExample=null;exampleRcon=exampleAutoSave=exampleReset=false;follow=null;invalidFollow=false;auto=false;asaMeasured=null;style=new();timeline=new([]);timelineFault=false;deskGame=null;deskList=null;deskError=deskRecover=deskScanFailed=deskTransfer=false;
        asaChoice=null;asaReport=AsaReportState.Off;asaInvalid=asaUnread=false;asaChecked=null;asaPassive=null;
        auxiliary=false;allowPause=true;refreshAfterDialog=false;
        exampleLoginStart=false;exampleFree=null;exampleResume=false;exampleAmount="";
        lastMap=null;lastFailure=null;lastInventory=null;historyUnavailable=false;
        lobbyShare=null;declaredReady=false;newest=null;feedError=feedChecked=checkingFeed=false;
        contacts.Dispose();contacts=new(ContactBook.Empty,_=>{});demoPeople=null;seeFavorites=false;
        paintFriends=paintFriendDialog=friendCountdown=null;
        friendNetworkError=friendStorageError=contactSavedError=false;paintedRevision=-1;
        interruptedFloor=0;savedGoal=null;readingSpeed=null;demoNoVpn=false;scriptHint=null;addressDraft="";folded=false;summaryNotice=null;operation=Operation.Other;packTarget=null;page=Deck.Game;settings=new();Ui.Accent=0;customRoot=null;
        hostPlan=null;configuredRoot=null;worlds.Clear();friends.Clear();directory.Clear();pinged.Clear();friend=null;
        pickedWorld=null;previewServer=false;modList=[];descriptions.Clear();currentMods=null;modShelf=ModShelf.Empty;ResetModFilter();modsRead=false;modScanRoot=null;
        machine=null;load=null;history.Clear();other.Clear();
    }
    void Example2(int screen)
    {
        var dummy=new Library(@"D:\SteamLibrary");library=dummy;client=@"C:\Steam";libraries.Clear();libraries.Add(dummy);
        installed=new Installed(dummy,"preaquatica",19239750,4,Catalog.Packs[0].LegacySize,new(){{346111,1}},"358.25");
        home=true;selection.Clear();selection.Add(Catalog.Base);branch=Branch.PreAquatica;staged=false;
        mode=PackMode.Smart;quiet=false;scan=null;measured=null;latest=null;waitingSteam=false;
        classic=screen is 15 or 24 or 28;
        previewServer=screen==28;
        machine=new(L.S("Процессор · 8 потоков"),8,32L<<30,new(L.S("Видеокарта · 8 ГиБ"),8L<<30));
        var rng=new Random(47);
        for(int n=0;n<42;n++){
            load=new(36+rng.Next(-12,13),69+rng.Next(-11,12),13390000000+rng.Next(0,994000000),32L<<30,4242000000L,screen==15?0:4910000000L,screen==15?null:17,screen==15?0:1);
            history.Enqueue(load);
        }
        var p=Together.Create("ark.example.org") with{Name=L.S("Остров друзей"),GamePort=7779,QueryPort=27016,Build=19239750,Mods=[731604991,1404697612]};
        hostPlan=new(p,"TheIsland_NEW_01",8,27020,true,new(3,3,2,22,14,.5m),[]);
        worlds.Add(hostPlan);configuredRoot=dummy.Game;
        friend=p;friends.Add(p);friends.Add(p with {Name=L.S("На севере"),Address="north.example.org",Map="Fjordur",Mods=[]});
        pinged[p.AddressKey]=new(p.Name,"TheIsland",3,8,27,"358.25",[L.S("Игорь"),L.S("Саша"),L.S("Аня")],false);
        previewMods=p.Mods;
        modList=[new(731604991,"Structures Plus (S+)",true,128000000,60998180,1,true),new(1404697612,L.S("Серверный мод"),true,310000000,130000000,1,true)];
        foreach(var m in modList)descriptions[m.Id]=new(m.Id,m.Title,Catalog.App,1,m.CacheBytes,[],false,true);
        other=[new(dummy,999,L.S("Пример игры"),"Example",1,87000000000)];
        if(screen==19){friend=null;friends.Clear();}
        if(screen==29){Ui.Accent=1;settings=settings with{Accent=1,Audio=true};}
        if(screen==30){Ui.Accent=2;settings=settings with{Accent=2};}
        page=screen switch{14 or 18 or 19 or 20 or 31=>Deck.Friends,15 or 17 or 24 or 27 or 28 or 32=>Deck.Host,16 or 29 or 30=>Deck.Game,_=>Deck.Tools};
        if(screen>=34){
            page=screen switch{35 or 38 or 40 or 41 or 43=>Deck.Host,36 or 39=>Deck.Friends,_=>Deck.Game};
            if(screen>=44)page=screen>=70?Deck.Game:Deck.Host;
            if(screen==50){page=Deck.Friends;demoNoVpn=true;friends.Clear();friend=null;}
            if(screen==51){page=Deck.Game;packTarget=Target(installed!);}
            if(screen==37){home=false;installed=null;mode=PackMode.Max;}
            if(screen is 117 or 118 or 119 or 120){
                home=false;installed=null;mode=PackMode.Balanced;
                exampleFree=screen==119?16_000_000_000:96_000_000_000;
                staged=screen is 118 or 119;exampleResume=screen==119;
            }
            if(screen==121)exampleFree=187_000_000_000;
            if(screen is >=124 and <=130){
                exampleFree=screen==125?92_800_000_000:36_000_000_000;
                exampleAmount=screen switch{124=>"38.5",125=>"129",126=>"20",_=>""};
                if(screen is 128 or 129)installed=installed! with{Flags=6,Expected=1_500_000_000,ToStage=40_000_000_000};
            }
            if(screen==40)previewServer=true;
            if(screen is 34 or 70 or 71 or 91 or 92 or 93 or 98 or 99){
                installed=installed! with {
                    Raw=465405461158,
                    Depots=Catalog.Packs.Where(p=>p.Supports(Branch.PreAquatica)).ToDictionary(p=>p.Depot,p=>1UL)
                };
                measured=new(dummy.Root,installed.Mark,installed.Raw-ExampleSpace.Saved,0);
            }
            if(screen==39){demoNoVpn=true;friends.Clear();friend=null;}
            if(screen==41)scriptHint="ARK_TheIsland.bat";
        }
        if(screen>=195){StudioSample(screen);return;}
        if(screen is >=145 and <=151){style=new(Ascended:true);deskList=DemoAsa();deskGame=deskList.Game;}
        if(screen is >=52 and <=64 or 72 or 73 or 74){
            page=Deck.Friends;
            if(screen!=56){
                contacts.Configure("Nova",true,false);
                var line=new PreviewLine();
                if(screen==59)demoNoVpn=true;else contacts.Attach(line);
                if(screen is not (59 or 60 or 62))
                    demoPeople=[new("192.0.2.18","Raptor",Mood.Playing,0,null),
                        new("192.0.2.19","Sky",Mood.Hosting,0,new("TheIsland",7779,27016)),
                        new("192.0.2.20","Mira",Mood.Here,0,null),
                        new("192.0.2.21","Alex",Mood.Away,1798137000,null)];
                if(screen==63){contacts.Dispose();contacts=new(new("Nova",false,false,[new("192.0.2.18","Raptor",new byte[32],1798137000)]),_=>{});}
                if(screen==57){
                    contacts.Issue();
                    var temporary=FriendCode.Parse(contacts.Code!);
                    line.Offer=FriendPackets.Seal(System.Net.IPAddress.Parse("192.0.2.43"),line.Link.Address,
                        FriendAction.Offer,new(Guid.NewGuid(),"Tara",RandomNumberGenerator.GetBytes(32)),temporary.Token);
                    contacts.Tick();
                }
                if(screen==60)contacts.Request(FriendCode.Create(System.Net.IPAddress.Parse("192.0.2.43")).Encode());
            }
        }
        if(screen is >=65 and <=69 or 124){
            page=Deck.Game;mode=PackMode.Fast;
            var example=new List<Candidate>();
            void Group(int count,long bytes,PackMode? prior=null){
                for(int i=0;i<count;i++)example.Add(new($@"ShooterGame\Content\Assets\Preview{example.Count}.uasset",bytes,prior.HasValue?bytes/2:bytes,prior,null));
            }
            Group(1000,128L<<10);Group(720,1L<<20);Group(440,5L<<20);
            if(screen!=69){Group(152,16L<<20);Group(72,64L<<20);}
            if(screen==68){Group(15,96L<<20,PackMode.Fast);interruptedFloor=8;packTarget=Target(installed!);}
            scan=new(installed!,example,0);
        }
        if(screen is >=72 and <=74&&demoPeople!=null){
            demoPeople[1]=demoPeople[1] with{Lobby=LobbyStatus.Share(p with{Mods=[731604991,1404697612,1609138312]},installed!,true)};
            demoPeople[0]=demoPeople[0] with{Lobby=LobbyStatus.Share(p,installed!,false)};
        }
        if(screen is >=75 and <=76){page=Deck.Host;previewServer=screen==75;}
        if(screen is >=77 and <=82)page=Deck.Tools;
        if(screen==83){
            var build=ReleaseNumber.Current;
            var v=build.Beta==0?build with{Patch=build.Patch+1}:build with{Beta=build.Beta+1};
            newest=new(v,new(LiteRelease.Address(v),86000000,new string('0',64)));
        }
        if(screen is >=87 and <=90 or >=100 and <=116)page=Deck.Tools;
        if(screen is >=100 and <=116){
            modList=[new(731604991,"Structures Plus (S+)",true,136052736,60998180,1,true),
                new(1404697612,"Awesome SpyGlass!",true,8970240,3418407,1,true),
                new(761535755,"Ultra Stacks",true,3198923,1704546,1,true),
                new(1609138312,"Dino Storage v2",true,32768000,14316557,1,true),
                new(895711211,"Classic Flyers",false,0,37451184,1,true)];
            foreach(var m in modList)descriptions[m.Id]=new(m.Id,m.Title,Catalog.App,1,m.CacheBytes,[],false,true){Followers=124812};
            currentMods=new(ModSide.Solo,p.Mods);
            if(screen!=107)currentMods.Toggle(761535755);
            modShelf=ModShelf.Empty.Change("The Island",p.Mods).Change("Ragnarok",currentMods.Items);
        }
        if(screen is 98 or 99){
            lastMap=new(Worlds.All[0],"SavedArksLocal",DateTime.UtcNow.AddMinutes(-30));
            lastInventory=new([DiskPoint.From(ExampleSpace,DateTime.UtcNow) with{Build=19239750}]);
        }
        if(screen is >=91 and <=94){
            page=Deck.Game;
            settings=settings with{Recent=screen==92?PlayTarget.Remote(p.Address,p.GamePort,p.QueryPort,p.Name)
                :PlayTarget.Local(dummy.Game,p.Map,hostPlan!.Save)};
            if(screen==93)lastFailure=new(CrashKind.Memory,DateTime.UtcNow.AddHours(-1));
        }
        Draw();
        switch(screen){
            case 194:
                operation=Operation.Staged;
                latest=new Meter(L.S("Сверяю с данными Steam"),"pakchunk2-Windows.ucas",95_472_000_000,200_000_000_000,3_500_000_000,27,
                    Network:12_000_000_000,FreeDisk:123_000_000_000,Elapsed:2198){FileVerification=.735};
                ProgressView();break;
            case 193:
                operation=Operation.Analyze;auxiliary=false;allowPause=true;
                latest=new(L.S("Проверяю файлы"),L.F($"Проверено ресурсов  ·  {32348:N0}"),
                    187352000000,465405461158,Files:32348,Unit:ProgressUnit.Scan,Speed:1645,Elapsed:23.2);
                ProgressView();break;
            case >=169 and <=192:AsaSample(screen);break;
            case 132:AsaMaps(DemoAsa());break;
            case 153:AsaLastPatch(DemoAsa(),Dismiss);break;
            case 154:AsaCheckFiles(DemoAsa(),Dismiss);break;
            case 155:AsaCheckResult(new(331,372124472279,[]),Dismiss);break;
            case 167:AsaCheckResult(new(331,372124472279,[],5314170880),Dismiss);break;
            case 168:AsaCheckResult(new(331,372124472279,[],0),Dismiss);break;
            case 156:AsaCheckResult(new(331,372124472279,["pakchunk0-Windows.ucas","ArkAscended.exe"]),Dismiss);break;
            case 157:AsaUpdates(DemoAsa(),DemoAsa().Game.Build,true);break;
            case 158:AsaRecovery(DemoAsa().Game.Lib,Delta.RecoveryStep.CheckUpdate);break;
            case 159:AsaRecovery(DemoAsa().Game.Lib,Delta.RecoveryStep.FinishUndo);break;
            case 160:AsaRecovery(DemoAsa().Game.Lib,Delta.RecoveryStep.OnlyUndo);break;
            case 161:AsaResumeWorld(DemoAsa(),new(new(DemoAsa().Game.Lib,true,"SavedArks"),Guid.NewGuid(),Guid.NewGuid()));break;
            case 162:AsaFinishInstall(DemoAsa().Game.Lib);break;
            case 163:AsaModImport(new([100002,100003]),DemoAsaMods(),Dismiss,Dismiss);break;
            case 164:AsaMods(DemoAsa(),AsaProfile.Initial with{Mods=[100002,100003,100050]},selected:true);break;
            case 165:case 166:{
                var list=DemoAsa();
                var pending=list.Game with{State=6,Staged=0,Target=list.Game.Build+1,HasSteamWork=screen==166};
                var next=list with{Report=list.Report with{Game=pending}};
                if(screen==165)AsaHome(next);else AsaUpdates(next);
                break;
            }
            case 133:AsaUpdates(DemoAsa());break;
            case 134:AsaUpdates(DemoAsa(),27640054);break;
            case 135:AsaUpdates(DemoAsa(),27640055,true);break;
            case 136:AsaPatchIntro(DemoAsa(),27640055,Dismiss);break;
            case 137:case 138:AsaPatchQuote(new(27640054,27640055,4618750768,313501578213,9190775215),screen==137?23_000_000_000:750_000_000,_=>{});break;
            case 139:AsaRecovery(DemoAsa().Game.Lib);break;
            case 140:AsaSaves(DemoAsa());break;
            case 141:AsaSaves(DemoAsa(),false,true);break;
            case 142:AsaSaves(DemoAsa(),true);break;
            case 143:AsaMods(DemoAsa());break;
            case 144:AsaMods(DemoAsa(),selected:true);break;
            case 145:AsaHost(DemoAsa());break;
            case 146:AsaHostView(DemoAsa(),null,AsaProfile.Initial);break;
            case 147:AsaHostView(DemoAsa(),new(DemoAsa().Game.Lib,518,27513674,27616813,true,true),AsaProfile.Initial);break;
            case 148:AsaConfirmHost(DemoAsa(),new(DemoAsa().Game.Lib,4,27640054,0,false,true),AsaProfile.Initial);break;
            case 149:AsaConnect(DemoAsa(),AsaProfile.Initial,Dismiss);break;
            case 150:AsaHostView(DemoAsa(),new(DemoAsa().Game.Lib,4,27640054,0,false,true),AsaProfile.Initial,true);break;
            case 151:AsaStop(DemoAsa(),new(DemoAsa().Game.Lib,4,27640054,0,false,true),new(42,0,""));break;
            case 152:
                operation=Operation.AsaPatch;auxiliary=true;
                latest=new(L.S("Обновляю файлы игры"),"pakchunk0-Windows.ucas",213000000000,319275795723,
                    Files:12,Unit:ProgressUnit.Patch,FreeDisk:7500000000,FileTotal:45,Elapsed:1251,SecondsLeft:623);
                ProgressView();break;
            case 120:OfferStreaming(dummy,Choice);break;
            case 124:case 129:case 130:UpdateForEvolved(installed!);break;
            case 125:case 126:UpdateForAsa(DemoAsa());break;
            case 127:AsaMapPlan(DemoAsa(),[3583650],45_000_000_000);break;
            case 121:AsaSetup();break;
            case 122:
                operation=Operation.Staged;
                latest=new(L.S("Получаю файлы")+" · Evolved",DiskRoom.Low("D:",1_630_000_000)+" "+L.F($"В расчёт включён резерв {Catalog.SimpleSize(Storage.Reserve)}."),
                    80_000_000_000,137_612_167_052,35_780_000_000,61348,Network:28_000_000_000,FreeDisk:3_230_000_000,MissingDisk:1_630_000_000);
                ProgressView();break;
            case 123:
                operation=Operation.Staged;
                latest=new(L.S("Получаю файлы")+" · Evolved","PrimalEarth.uasset",80_000_000_000,137_612_167_052,35_780_000_000,
                    61348,Network:28_000_000_000,FreeDisk:42_500_000_000,Speed:24_900_000,SecondsLeft:771);
                ProgressView();break;
            case 72:Lobby();break;
            case 73:LobbyCompare(demoPeople![1],p);break;
            case 74:SyncMods([731604991,1404697612,1609138312,895711211],()=>Lobby());break;
            case 75:AdminPanel();break;
            case 76:ServerProfiles();break;
            case 77:BenchmarkHome();break;
            case 78:BenchmarkSetup(installed!,false,Worlds.All[0],true);break;
            case 79:ArmBenchmark(installed!,Worlds.All[0],false,true,null,0);break;
            case 80:ExportBenchmark(installed!,DemoComparison);break;
            case 81:DiskMapRows(ExampleSpace,0);break;
            case 82:ShowVideo(1);break;
            case 83:Updates();break;
            case 131:exampleLoginStart=true;Options();break;
            case 84:Options();break;
            case 97:feedChecked=true;Updates();break;
            case 99:LocalMapDetails(lastMap!);break;
            case 95:AutoSettings(dummy.Game,"TheIsland_NEW_01",false,Dismiss);break;
            case 96:
                settings=settings with{Snapshots=true,AutoRoot=dummy.Game,AutoFolder=hostPlan!.Save,Retention=new()};
                Backups();break;
            case 87:Diagnostics();break;
            case 88:HealthView(new(1L<<30,4L<<30,[731604991,1404697612,1609138312,895711211]),null,false,Dismiss);break;
            case 89:HealthView(new(4L<<30,144L<<30,[]),null);break;
            case 90:HealthView(new(9L<<30,70L<<30,[731604991]),new(CrashKind.Mod,DateTime.UtcNow));break;
            case 94:LastPlay(p.World.Label+"   ·   "+hostPlan!.Save);break;
            case 85:HistoryView(ExampleLog(),Dismiss);break;
            case 86:HistoryView(new(ExampleLog().Samples.Take(1).ToArray()),Dismiss);break;
            case 70:MeasureFolder(installed!);break;
            case 71:SteamSignInHelp();break;
            case 65:case 68:ConfirmMaintenance(false);break;
            case 66:ShowPackOptions(scan!,2);break;
            case 67:case 69:ShowPackOptions(scan!,32);break;
            case 53:case 57:case 59:case 60:case 62:case 63:OpenContacts();break;
            case 64:HelpTwo();break;
            case 54:MyFriendCode();break;
            case 55:AddContact();break;
            case 56:case 61:SocialSettings();break;
            case 58:ContactDetails("192.0.2.19");break;
            case 16:Maps();break;
            case 17:ServerProfiles();break;
            case 18:ManualInvite(p,true);break;
            case 20:Browse(0,false);break;
            case 21:Graphics();break;
            case 22:ModRows(0);break;
            case 100:ModRows(0);break;
            case 101:ShopHome("",descriptions.Values.ToArray());break;
            case 102:ImportMods();break;
            case 103:ImportPreview([761535755,1609138312,895711211],BackToMods);break;
            case 104:ModDetails(731604991);break;
            case 105:ModSets(0);break;
            case 106:ReviewMods();break;
            case 107:modList=[];currentMods=new(ModSide.Solo,[]);ModRows(0);break;
            case 108:AsaHome(DemoAsa());break;
            case 109:AsaMapPlan(DemoAsa(),[3583650,4558490]);break;
            case 110:AsaPacking(DemoAsa());break;
            case 111:AsaSetup();break;
            case 112:ConfirmAsaDownload(dummy.For(AsaInstall.Id),AsaCatalog.Pick([AsaInstall.Base]),false,Dismiss);break;
            case 113:ConfirmAsa(DemoAsa(),AsaAction.Space);break;
            case 114:AsaSetup(DemoAsa());break;
            case 115:AsaMapPlan(DemoAsa(),[]);break;
            case 116:AsaMapGoal(DemoAsa(),Dismiss);break;
            case 23:Backups();break;
            case 24:HostEdit(hostPlan);break;
            case 25:GameRows(0);break;
            case 26:MetricsWindow();break;
            case 27:RateEditor(hostPlan);break;
            case 29:Options();break;
            case 31:AskJoin(p.Address,p.GamePort,p.QueryPort,p.Name);break;
            case 32:SecurityDialog();break;
            case 33:Languages();break;
            case 38:QuickInvite(hostPlan);break;
            case >=44 and <=49:RateEditor(hostPlan with{SinglePlayer=screen==44},screen-43);break;
            case 39:VpnHelp();break;
            case 41:QuickStart();break;
            case 42:
            case 43:
                operation=Operation.Compress;
                ProgressView();
                ShowMeter(new(L.S("Сжимаю файлы · ")+"LZX","12 084 / 27 849  ·  Island_Coast.uasset",54000000000,105000000000,26000000000,12084,
                    Speed:45380000,SecondsLeft:1124,Prior:41000000000));
                if(screen==43)FoldJob();break;
        }
    }
}
