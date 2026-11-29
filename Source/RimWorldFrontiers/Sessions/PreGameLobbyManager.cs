using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RimWorldFrontiers.Networking;
using UnityEngine;

namespace RimWorldFrontiers.Sessions
{
    [DataContract]
    public sealed class LobbyPacket
    {
        [DataMember(Order=1)] public string Type;
        [DataMember(Order=2)] public string SessionId;
        [DataMember(Order=3)] public string PlayerId;
        [DataMember(Order=4)] public string Token;
        [DataMember(Order=5)] public string PlayerName;
        [DataMember(Order=6)] public string Error;
        [DataMember(Order=7)] public bool Locked;
        [DataMember(Order=8)] public List<LobbyMember> Members = new List<LobbyMember>();
    }
    [DataContract]
    public sealed class LobbyMember
    {
        [DataMember(Order=1)] public string PlayerId;
        [DataMember(Order=2)] public string PlayerName;
        [DataMember(Order=3)] public bool Connected;
        [DataMember(Order=4)] public bool IsHost;
    }

    // Persistent process-level service: available before RimWorld creates a Game/World.
    public sealed class PreGameLobbyManager
    {
        private const string IdKey = "Frontiers.Lobby.PlayerId";
        private const string TokenKey = "Frontiers.Lobby.Token";
        private const string NameKey = "Frontiers.Lobby.Name";
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly Dictionary<int,string> peerPlayers = new Dictionary<int,string>();
        private readonly List<LobbyMember> members = new List<LobbyMember>();
        private HostServer host;
        private LanClient client;
        private string playerId;
        private string token;
        private string sessionId;
        private string playerName;
        private string hostAddress = "127.0.0.1";
        private int port = 27855;
        private bool isHost, connected, connecting, locked;
        private string error;

        public static PreGameLobbyManager Instance { get; } = new PreGameLobbyManager();
        private PreGameLobbyManager()
        {
            playerId = PlayerPrefs.GetString(IdKey, "");
            token = PlayerPrefs.GetString(TokenKey, "");
            playerName = PlayerPrefs.GetString(NameKey, "Player");
            if (string.IsNullOrEmpty(playerId)) playerId = Guid.NewGuid().ToString("N");
            if (string.IsNullOrEmpty(token)) token = Guid.NewGuid().ToString("N");
            PlayerPrefs.SetString(IdKey, playerId);
            PlayerPrefs.SetString(TokenKey, token);
            PlayerPrefs.Save();
        }
        public string PlayerName { get { return playerName; } set { playerName = Normalize(value); PlayerPrefs.SetString(NameKey, playerName); } }
        public string HostAddress { get { return hostAddress; } set { hostAddress = value ?? ""; } }
        public int Port { get { return port; } set { if(value<1 || value>65535) throw new ArgumentOutOfRangeException(); port=value; } }
        public string SessionId { get { return sessionId ?? ""; } }
        public bool IsHost { get { return isHost; } }
        public bool IsConnected { get { Pump(); return connected; } }
        public bool IsConnecting { get { return connecting; } }
        public bool IsLocked { get { Pump(); return locked; } }
        public IList<LobbyMember> Members { get { Pump(); return members.AsReadOnly(); } }
        public bool CanLoadWorld { get { Pump(); if(!connected || !locked || members.Count==0) return false; for(int i=0;i<members.Count;i++) if(!members[i].Connected) return false; return true; } }
        public string Status
        {
            get { Pump(); if(!string.IsNullOrEmpty(error)) return error; if(connecting) return "Connexion en cours"; if(!connected) return "Aucune session"; if(!locked) return "Lobby ouvert"; return CanLoadWorld ? "Tous les joueurs d'origine sont connectés" : "En attente des joueurs d'origine"; }
        }

        public void HostSession()
        {
            EnsureIdle();
            sessionId = Guid.NewGuid().ToString("N"); isHost=true; locked=false; connected=true; error=null;
            members.Clear(); peerPlayers.Clear();
            members.Add(new LobbyMember { PlayerId=playerId, PlayerName=Normalize(playerName), Connected=true, IsHost=true });
            host = new HostServer(IPAddress.Any,port);
            try { host.Start(); } catch { host.Dispose(); host=null; connected=false; isHost=false; throw; }
        }
        public async Task JoinSessionAsync()
        {
            EnsureIdle();
            if(string.IsNullOrWhiteSpace(hostAddress)) throw new ArgumentException("Adresse de l'hôte requise.");
            connecting=true; error=null;
            LanClient next=new LanClient(); client=next;
            try
            {
                await next.ConnectAsync(hostAddress.Trim(),port,lifetime.Token).ConfigureAwait(false);
                string json=Encode(new LobbyPacket { Type="hello", PlayerId=playerId, Token=token, PlayerName=Normalize(playerName) });
                await next.SendAsync(json,lifetime.Token).ConfigureAwait(false);
            }
            catch(Exception ex) { next.Dispose(); client=null; connecting=false; error=ex.Message; throw; }
        }
        public void LockRoster()
        {
            Pump();
            if(!isHost || !connected) throw new InvalidOperationException("Seul l'hôte peut verrouiller le lobby.");
            locked=true; BroadcastSnapshot();
        }
        public void Disconnect()
        {
            if(host!=null) { host.Dispose(); host=null; }
            if(client!=null) { client.Dispose(); client=null; }
            peerPlayers.Clear(); members.Clear(); sessionId=null;
            connected=false; connecting=false; isHost=false; locked=false; error=null;
        }
        private void EnsureIdle() { if(connected || connecting) throw new InvalidOperationException("Quittez la session actuelle avant d'en rejoindre une autre."); }
        private static string Normalize(string s) { s=(s??"").Trim(); if(s.Length<1 || s.Length>24) throw new ArgumentException("Le nom doit contenir de 1 à 24 caractères."); return s; }
        private LobbyMember Find(string id) { return members.Find(m=>m.PlayerId==id); }
        private static string StoredToken(string id) { return PlayerPrefs.GetString(TokenKey+"."+id,""); }
        private static void StoreToken(string id,string value) { PlayerPrefs.SetString(TokenKey+"."+id,value??""); PlayerPrefs.Save(); }

        public void Pump()
        {
            HostMessage hm;
            while(host!=null && host.TryDequeue(out hm))
            {
                if(hm.Connected) continue;
                if(hm.Disconnected)
                {
                    string id;
                    if(peerPlayers.TryGetValue(hm.PeerId,out id)) { peerPlayers.Remove(hm.PeerId); LobbyMember m=Find(id); if(m!=null) m.Connected=false; BroadcastSnapshot(); }
                    continue;
                }
                try
                {
                    LobbyPacket p=Decode(hm.Payload);
                    if(p.Type!="hello") continue;
                    LobbyMember m=Find(p.PlayerId);
                    if(m!=null)
                    {
                        if(!string.Equals(StoredToken(m.PlayerId),p.Token,StringComparison.Ordinal)) { SendHost(hm.PeerId,new LobbyPacket{Type="reject",Error="Jeton de reconnexion invalide."}); continue; }
                    }
                    else
                    {
                        if(locked) { SendHost(hm.PeerId,new LobbyPacket{Type="reject",Error="Lobby verrouillé : seuls les joueurs d'origine peuvent revenir."}); continue; }
                        if(string.IsNullOrWhiteSpace(p.PlayerId) || string.IsNullOrWhiteSpace(p.PlayerName)) continue;
                        m=new LobbyMember{PlayerId=p.PlayerId,PlayerName=Normalize(p.PlayerName)};
                        members.Add(m); StoreToken(m.PlayerId,p.Token);
                    }
                    m.Connected=true; peerPlayers[hm.PeerId]=m.PlayerId;
                    SendHost(hm.PeerId,new LobbyPacket{Type="welcome",SessionId=sessionId,PlayerId=m.PlayerId,Token=StoredToken(m.PlayerId)});
                    BroadcastSnapshot();
                }
                catch(Exception ex) { error=ex.Message; }
            }
            string payload;
            while(client!=null && client.TryDequeue(out payload))
            {
                try
                {
                    LobbyPacket p=Decode(payload);
                    if(p.Type=="reject") { connecting=false; connected=false; error=p.Error; }
                    else if(p.Type=="welcome")
                    {
                        sessionId=p.SessionId; playerId=p.PlayerId; token=p.Token;
                        PlayerPrefs.SetString(IdKey,playerId); PlayerPrefs.SetString(TokenKey,token); PlayerPrefs.Save();
                        connecting=false; connected=true;
                    }
                    else if(p.Type=="snapshot")
                    {
                        sessionId=p.SessionId; locked=p.Locked; members.Clear();
                        if(p.Members!=null) members.AddRange(p.Members);
                    }
                }
                catch(Exception ex) { error=ex.Message; }
            }
            if(client!=null && client.HasDisconnected) { client.Dispose(); client=null; connecting=false; connected=false; error="Connexion à l'hôte perdue."; }
        }
        private void BroadcastSnapshot()
        {
            LobbyPacket p=new LobbyPacket{Type="snapshot",SessionId=sessionId,Locked=locked};
            for(int i=0;i<members.Count;i++) p.Members.Add(new LobbyMember{PlayerId=members[i].PlayerId,PlayerName=members[i].PlayerName,Connected=members[i].Connected,IsHost=members[i].IsHost});
            string json=Encode(p);
            if(host==null) return;
            foreach(int peer in new List<int>(peerPlayers.Keys)) SendRaw(peer,json);
        }
        private void SendHost(int peer,LobbyPacket p) { SendRaw(peer,Encode(p)); }
        private void SendRaw(int peer,string json)
        {
            HostServer current=host; if(current==null) return;
            Task.Run(async delegate { try { await current.SendToAsync(peer,json,lifetime.Token).ConfigureAwait(false); } catch { } });
        }
        private static string Encode(LobbyPacket p)
        {
            using(MemoryStream s=new MemoryStream()) { new DataContractJsonSerializer(typeof(LobbyPacket)).WriteObject(s,p); return Encoding.UTF8.GetString(s.ToArray()); }
        }
        private static LobbyPacket Decode(string s)
        {
            using(MemoryStream m=new MemoryStream(Encoding.UTF8.GetBytes(s))) return (LobbyPacket)new DataContractJsonSerializer(typeof(LobbyPacket)).ReadObject(m);
        }
    }
}