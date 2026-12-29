namespace ArkLite;

internal sealed partial class Launcher
{
    void StudioSample(int screen)
    {
        if(!preview)throw new InvalidOperationException();
        bool asa=screen is 195 or 196 or 198 or 199 or 200 or 201 or 210 or 211 or 212 or 213 or 214 or 216 or 217 or 218 or 219 or 220 or 221 or 222 or 223 or 224 or 225;
        style=new(Ascended:asa,Compact:screen is 196 or 197 or 213 or 214);
        deskList=DemoAsa();deskGame=deskList.Game;
        if(screen is 201 or 214){deskGame=null;deskList=null;}
        if(screen is 210 or 213)deskRecover=true;
        if(screen==211){deskGame=deskGame! with{State=6,Target=deskGame.Build+1};deskList=null;}
        if(screen==216){deskTransfer=true;deskList=null;}
        if(screen==212){deskGame=null;deskList=null;deskError=true;}
        if(screen==202)Ui.Accent=1;
        if(screen==203)Ui.Accent=2;
        if(!asa)lastInventory=ExampleLog();
        if(screen==200)asaMeasured=new(331,372124472279,358800000000,0);
        Draw();
        switch(screen){
            case 215:
                operation=Operation.Compress;quiet=true;
                latest=new(L.S("Сжимаю файлы · ")+L.S("Экспресс"),"TheIsland.umap",6_400_000_000,25_000_000_000,3_100_000_000,64,Speed:25_000_000,SecondsLeft:744);
                ProgressView();ShowRateWait(23);break;
            case 217:HelpTwo();break;
            case 225:
                AsaHostView(DemoAsa(),new(DemoAsa().Game.Lib,4,27640054,0,false,true),AsaProfile.Initial,justSaved:true);break;
            case 222:case 224:
                exampleAutoSave=true;exampleReset=screen==224;
                AsaConfirmHost(DemoAsa(),new(DemoAsa().Game.Lib,4,27640054,0,false,true),AsaProfile.Initial);break;
            case 223:
                exampleAutoSave=exampleRcon=true;AsaStop(DemoAsa(),new(DemoAsa().Game.Lib,4,27640054,0,false,true),new(42,0,""));break;
            case 218:
                exampleRcon=true;AsaStop(DemoAsa(),new(DemoAsa().Game.Lib,4,27640054,0,false,true),new(42,0,""));break;
            case 219:demoNoVpn=true;AsaConnect(DemoAsa(),AsaProfile.Initial,Dismiss);break;
            case 220:case 221:
                phaseExample=screen==220?HostPhase.Starting:HostPhase.StoppedEarly;
                AsaHostView(DemoAsa(),new(DemoAsa().Game.Lib,4,27640054,0,false,true),AsaProfile.Initial,screen==220);
                break;
            case 198:LaunchHealth();break;
            case 199:
                AddEvent(true,GameEvent.Installed,27400494,2_180_000_000,364_800_000_000);
                AddEvent(true,GameEvent.Updated,27640054);
                AddEvent(true,GameEvent.AutoCompressed,27640054,978640077);
                AddEvent(true,GameEvent.Measured,27640054,3876000000,366100000000);
                ActivityView();break;
            case 204:ShowNews();break;
            case 205:case 206:case 207:case 208:PreferencesPage(screen-205);break;
            case 209:style=style with{Ascended=true};Draw();PreferencesPage(1);break;
        }
    }
}
