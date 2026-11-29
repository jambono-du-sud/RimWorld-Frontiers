using System;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using RimWorldFrontiers.Sessions;
using UnityEngine;
using Verse;

namespace RimWorldFrontiers
{
    public sealed class FrontiersMod : Mod
    {
        public FrontiersMod(ModContentPack content) : base(content)
        {
            new Harmony("jambono.rimworld.frontiers.startscreen").PatchAll();
            FrontiersStartScreenPatch.InstallLoadGates();
        }
    }
    [HarmonyPatch(typeof(MainMenuDrawer), "DoMainMenuControls")]
    internal static class FrontiersStartScreenPatch
    {
        [HarmonyPostfix]
        private static void AddButton()
        {
            if(Widgets.ButtonText(new Rect(Screen.width-206f,14f,190f,36f),"FRONTIERS  •  MULTIPLAYER"))
                Find.WindowStack.Add(new Dialog_FrontiersLobby());
        }
        internal static void InstallLoadGates()
        {
            Harmony h=new Harmony("jambono.rimworld.frontiers.worldgate");
            Type pageType=AccessTools.TypeByName("RimWorld.Page");
            if(pageType!=null) PatchGate(h,pageType);
            else PatchGate(h,typeof(Page_CreateWorldParams));
        }
        private static void PatchGate(Harmony h,Type type)
        {
            var method=AccessTools.Method(type,"DoNext");
            if(method!=null) h.Patch(method,prefix:new HarmonyMethod(typeof(FrontiersStartScreenPatch),nameof(AllowWorldLoad)));
        }
        private static bool AllowWorldLoad()
        {
            PreGameLobbyManager l=PreGameLobbyManager.Instance;
            if((!l.IsConnected && !l.HasLockedManifest) || l.CanLoadWorld) return true;
            Messages.Message("Frontiers : chargement bloqué. Tous les joueurs inscrits à la création de ce monde doivent être reconnectés.",MessageTypeDefOf.RejectInput,false);
            Find.WindowStack.Add(new Dialog_FrontiersLobby());
            return false;
        }
    }
    public sealed class Dialog_FrontiersLobby : Window
    {
        private string name, address="127.0.0.1", port="27855", feedback;
        private Vector2 scroll;
        public Dialog_FrontiersLobby()
        {
            forcePause=true; doCloseX=true; absorbInputAroundWindow=true; closeOnClickedOutside=false; draggable=true; layer=WindowLayer.Dialog;
            name=PreGameLobbyManager.Instance.PlayerName;
            address=PreGameLobbyManager.Instance.HostAddress;
            port=PreGameLobbyManager.Instance.Port.ToString();
        }
        public override Vector2 InitialSize { get { return new Vector2(650f,570f); } }
        public override void DoWindowContents(Rect rect)
        {
            PreGameLobbyManager l=PreGameLobbyManager.Instance; l.Pump();
            float y=0f;
            Text.Font=GameFont.Medium; Widgets.Label(new Rect(0,y,rect.width,34),"RIMWORLD FRONTIERS — MULTIPLAYER"); y+=42;
            Text.Font=GameFont.Small;
            if(!l.IsConnected && !l.IsConnecting)
            {
                Widgets.Label(new Rect(0,y,90,28),"Nom joueur"); name=Widgets.TextField(new Rect(95,y,230,28),name); y+=36;
                Widgets.Label(new Rect(0,y,65,28),"Adresse"); address=Widgets.TextField(new Rect(70,y,185,28),address);
                Widgets.Label(new Rect(270,y,40,28),"Port"); port=Widgets.TextField(new Rect(310,y,80,28),port); y+=40;
                if(Widgets.ButtonText(new Rect(0,y,190,36),"Créer une session"))
                {
                    try { l.PlayerName=name; l.Port=ParsePort(); l.HostSession(); feedback="Session hébergée. Donne l'adresse IP et le port aux joueurs."; }
                    catch(Exception ex) { feedback=ex.Message; }
                }
                if(Widgets.ButtonText(new Rect(205,y,190,36),"Rejoindre une session"))
                {
                    try { l.PlayerName=name; l.HostAddress=address; l.Port=ParsePort(); Task t=l.JoinSessionAsync(); t.ContinueWith(x=>{if(x.IsFaulted) Log.Warning("[Frontiers] Lobby join: "+x.Exception.GetBaseException().Message);}); feedback="Connexion au lobby..."; }
                    catch(Exception ex) { feedback=ex.Message; }
                }
                y+=50;
                if(l.HasLockedManifest && Widgets.ButtonText(new Rect(0f,y,250f,32f),"Oublier le monde verrouillé"))
                {
                    try { l.ForgetSavedLobby(); feedback="Manifeste du monde effacé."; }
                    catch(Exception ex) { feedback=ex.Message; }
                }
                y+=38;
            }
            else
            {
                Widgets.Label(new Rect(0,y,rect.width,26),"Session : "+l.SessionId); y+=28;
                Widgets.Label(new Rect(0,y,rect.width,26),"État : "+l.Status); y+=32;
                Rect area=new Rect(0,y,rect.width,270);
                Rect view=new Rect(0,0,area.width-16,Math.Max(270,l.Members.Count*32));
                Widgets.BeginScrollView(area,ref scroll,view);
                float row=0;
                foreach(LobbyMember m in l.Members)
                {
                    Widgets.Label(new Rect(8,row,view.width-16,28),(m.IsHost?"★ ":"")+m.PlayerName+" — "+(m.Connected?"CONNECTÉ":"ABSENT"));
                    row+=32;
                }
                Widgets.EndScrollView(); y+=280;
                if(l.IsHost && !l.IsLocked && Widgets.ButtonText(new Rect(0,y,250,36),"Verrouiller les joueurs du monde"))
                {
                    try { l.LockRoster(); feedback="Roster figé. Les nouveaux joueurs ne pourront plus rejoindre ce monde."; }
                    catch(Exception ex) { feedback=ex.Message; }
                }
                if(l.CanLoadWorld) Widgets.Label(new Rect(265,y,rect.width-265,36),"Tous les joueurs d'origine sont présents.");
                y+=44;
                if(Widgets.ButtonText(new Rect(0,y,180,34),"Quitter le lobby")) { l.Disconnect(); feedback="Déconnecté."; }
                y+=40;
            }
            if(!string.IsNullOrEmpty(feedback)) Widgets.Label(new Rect(0,y,rect.width,48),feedback);
            Widgets.Label(new Rect(0,rect.height-28,rect.width,24),l.Status);
        }
        private int ParsePort()
        {
            int v; if(!int.TryParse(port,out v)||v<1||v>65535) throw new ArgumentException("Port invalide (1–65535)."); return v;
        }
    }
}