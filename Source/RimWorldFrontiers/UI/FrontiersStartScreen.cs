using System;
using System.Collections.Generic;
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
            new Harmony("jambono.rimworld.frontiers.startscreen").PatchAll(typeof(FrontiersMod).Assembly);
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
        private string colonyName, emblem, colonyColor, motto;
        private bool profileInitialized;
        private Vector2 scroll;
        private Vector2 lobbyScroll;
        private Vector2 connectionScroll;
        public Dialog_FrontiersLobby()
        {
            forcePause=true; doCloseX=true; absorbInputAroundWindow=true; closeOnClickedOutside=false; draggable=true; layer=WindowLayer.Dialog;
            name=PreGameLobbyManager.Instance.PlayerName;
            address=PreGameLobbyManager.Instance.HostAddress;
            port=PreGameLobbyManager.Instance.Port.ToString();
            colonyName=PreGameLobbyManager.Instance.ColonyName;
            emblem=PreGameLobbyManager.Instance.Emblem;
            colonyColor=PreGameLobbyManager.Instance.ColonyColor;
            motto=PreGameLobbyManager.Instance.Motto;
            profileInitialized=true;
        }
        public override Vector2 InitialSize { get { return new Vector2(700f,760f); } }
        public override void DoWindowContents(Rect rect)
        {
            PreGameLobbyManager l=PreGameLobbyManager.Instance; l.Pump();
            float y=0f;
            Text.Font=GameFont.Medium; Widgets.Label(new Rect(0,y,rect.width,34),"FRONTIERS — PRÉPARATION D'EXPÉDITION"); y+=38;
            Text.Font=GameFont.Small;
            Widgets.Label(new Rect(0,y,rect.width,28),"Chaque joueur dirige sa propre colonie sur un monde partagé."); y+=34;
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
                Widgets.Label(new Rect(0,y,rect.width,24),"Sessions détectées sur le réseau local :"); y+=26;
                IList<DiscoveredLobby> lobbies=l.DiscoveredLobbies;
                Rect lobbyArea=new Rect(0,y,rect.width,145);
                Rect lobbyView=new Rect(0,0,lobbyArea.width-16,Math.Max(145,lobbies.Count*48));
                Widgets.BeginScrollView(lobbyArea,ref lobbyScroll,lobbyView);
                float lobbyY=0f;
                foreach(DiscoveredLobby lobby in lobbies)
                {
                    string state=lobby.Locked ? "VERROUILLÉ" : "OUVERT";
                    Widgets.Label(new Rect(6,lobbyY,lobbyView.width-150,22),
                        lobby.HostName+" — "+lobby.ColonyName+" ("+lobby.PlayerCount+" joueur(s), "+state+")");
                    Widgets.Label(new Rect(16,lobbyY+21,lobbyView.width-160,20),
                        lobby.Address+":"+lobby.Port);
                    if(Widgets.ButtonText(new Rect(lobbyView.width-132,lobbyY+4,124,32),"Rejoindre"))
                    {
                        try
                        {
                            l.PlayerName=name;
                            Task join=l.JoinDiscoveredLobbyAsync(lobby);
                            join.ContinueWith(x=>{if(x.IsFaulted) Log.Warning("[Frontiers] LAN join: "+x.Exception.GetBaseException().Message);});
                            feedback="Connexion à "+lobby.HostName+"...";
                        }
                        catch(Exception ex) { feedback=ex.Message; }
                    }
                    lobbyY+=48;
                }
                Widgets.EndScrollView();
                if(lobbies.Count==0)
                    Widgets.Label(new Rect(0,y+4,rect.width,24),
                        string.IsNullOrEmpty(l.DiscoveryError) ? "Recherche automatique en cours… vérifie que l'hôte a créé sa session." : l.DiscoveryError);
                y+=151;
            }
            else
            {
                Widgets.Label(new Rect(0,y,rect.width,26),"Session : "+l.SessionId); y+=28;
                Widgets.Label(new Rect(0,y,rect.width,26),"État : "+l.Status); y+=28;
                if(!profileInitialized) { colonyName=l.ColonyName; emblem=l.Emblem; colonyColor=l.ColonyColor; motto=l.Motto; profileInitialized=true; }
                Widgets.Label(new Rect(0,y,90,26),"Colonie"); colonyName=Widgets.TextField(new Rect(95,y,230,26),colonyName);
                Widgets.Label(new Rect(340,y,55,26),"Devise"); motto=Widgets.TextField(new Rect(400,y,rect.width-405,26),motto); y+=32;
                Widgets.Label(new Rect(0,y,90,26),"Emblème"); emblem=Widgets.TextField(new Rect(95,y,75,26),emblem);
                if(Widgets.ButtonText(new Rect(180,y,105,26),"Changer")) { string[] marks={"[+]","[*]","[~]","[!]","[=]"}; int ix=Array.IndexOf(marks,emblem); emblem=marks[(ix+1+marks.Length)%marks.Length]; }
                Widgets.Label(new Rect(300,y,55,26),"Couleur");
                if(Widgets.ButtonText(new Rect(360,y,100,26),colonyColor)) { string[] colors={"Bleu","Rouge","Vert","Or","Violet","Blanc"}; int ix=Array.IndexOf(colors,colonyColor); colonyColor=colors[(ix+1+colors.Length)%colors.Length]; }
                if(Widgets.ButtonText(new Rect(470,y,150,26),"Appliquer identité")) { try { l.SetColonyProfile(colonyName,emblem,colonyColor,motto); feedback="Identité de colonie diffusée au groupe."; } catch(Exception ex) { feedback=ex.Message; } }
                y+=34;
                if(l.IsHost)
                {
                    Widgets.Label(new Rect(0,y,rect.width,24),"SUPERVISION HÔTE — CONNEXIONS EN DIRECT"); y+=25;
                    IList<LobbyConnectionEvent> events=l.ConnectionEvents;
                    Rect eventArea=new Rect(0,y,rect.width,120);
                    Rect eventView=new Rect(0,0,eventArea.width-16,Math.Max(120,events.Count*40));
                    Widgets.BeginScrollView(eventArea,ref connectionScroll,eventView);
                    float eventY=0f;
                    foreach(LobbyConnectionEvent ev in events)
                    {
                        string identity=string.IsNullOrEmpty(ev.PlayerName) ? "Identité inconnue" : ev.PlayerName+" ["+(string.IsNullOrEmpty(ev.PlayerId)?"?":ev.PlayerId.Substring(0,Math.Min(8,ev.PlayerId.Length)))+"]";
                        Widgets.Label(new Rect(6,eventY,eventView.width-12,20),
                            ev.Timestamp.ToString("HH:mm:ss")+"  "+ev.State+"  •  "+ev.RemoteEndpoint+"  •  "+identity);
                        Widgets.Label(new Rect(18,eventY+19,eventView.width-24,20),ev.Detail);
                        eventY+=40;
                    }
                    Widgets.EndScrollView();
                    if(events.Count==0) Widgets.Label(new Rect(8,y+30,rect.width-16,24),"Aucune tentative pour le moment. Le serveur écoute sur le port TCP "+l.Port+".");
                    y+=126;
                }
                Widgets.Label(new Rect(0,y,rect.width,24),"Équipe : "+l.ConnectedPlayerCount+" connecté(s) / 2 joueurs minimum"); y+=30;
                Rect area=new Rect(0,y,rect.width,145);
                Rect view=new Rect(0,0,area.width-16,Math.Max(145,l.Members.Count*62));
                Widgets.BeginScrollView(area,ref scroll,view);
                float row=0;
                foreach(LobbyMember m in l.Members)
                {
                    Widgets.Label(new Rect(8,row,view.width-16,24),(m.IsHost?"★ HÔTE  ":"COLON  ")+m.PlayerName+" — "+(m.Connected?"EN LIGNE":"EN ATTENTE")+" — "+(m.Ready?"PRÊT":"PAS PRÊT")); row+=22;
                    Widgets.Label(new Rect(18,row,view.width-26,22),(m.Emblem??"[+]")+" "+(m.ColonyName??"Nouvelle colonie")+" • "+(m.Color??"Bleu")); row+=20;
                    Widgets.Label(new Rect(28,row,view.width-36,20),"« "+(m.Motto??"")+" »"); row+=20;
                }
                Widgets.EndScrollView(); y+=155;
                if(l.IsHost && !l.IsLocked && l.HasMinimumPlayers && Widgets.ButtonText(new Rect(0,y,250,36),"Verrouiller l'équipe"))
                {
                    try { l.LockRoster(); feedback="Roster figé. Les nouveaux joueurs ne pourront plus rejoindre ce monde."; }
                    catch(Exception ex) { feedback=ex.Message; }
                }
                if(l.IsHost && !l.IsLocked && !l.HasMinimumPlayers) Widgets.Label(new Rect(0,y,rect.width,30),"En attente d'au moins un autre joueur pour lancer l'expédition.");
                if(l.IsLocked)
                {
                    if(Widgets.ButtonText(new Rect(0,y,250,36),l.IsReady?"Annuler ma préparation":"Je suis prêt à partir")) { try { l.SetReady(!l.IsReady); feedback=l.IsReady?"Vous êtes prêt.":"Préparation annulée."; } catch(Exception ex) { feedback=ex.Message; } }
                    Widgets.Label(new Rect(265,y,rect.width-265,36),"Prêts : "+l.ReadyPlayerCount+"/"+l.Members.Count);
                }
                if(l.CanLoadWorld) Widgets.Label(new Rect(0,y+38,rect.width,28),"Toute l'équipe est prête : vous pouvez créer le monde.");
                y+=78;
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