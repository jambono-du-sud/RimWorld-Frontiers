using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using RimWorldFrontiers.Networking;
using Verse;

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
        [DataMember(Order=9)] public string ColonyName;
        [DataMember(Order=10)] public string Emblem;
        [DataMember(Order=11)] public string Color;
        [DataMember(Order=12)] public string Motto;
        [DataMember(Order=13)] public bool Ready;
    }
    [DataContract]
    public sealed class LobbyMember
    {
        [DataMember(Order=1)] public string PlayerId;
        [DataMember(Order=2)] public string PlayerName;
        [DataMember(Order=3)] public bool Connected;
        [DataMember(Order=4)] public bool IsHost;
        [DataMember(Order=5)] public string ColonyName;
        [DataMember(Order=6)] public string Emblem;
        [DataMember(Order=7)] public string Color;
        [DataMember(Order=8)] public string Motto;
        [DataMember(Order=9)] public bool Ready;
    }

    public sealed class LobbyConnectionEvent
    {
        public int PeerId { get; internal set; }
        public string RemoteEndpoint { get; internal set; }
        public string PlayerName { get; internal set; }
        public string PlayerId { get; internal set; }
        public string State { get; internal set; }
        public string Detail { get; internal set; }
        public DateTime Timestamp { get; internal set; }
        public bool Authenticated { get; internal set; }
    }

    // Persistent process-level service: available before RimWorld creates a Game/World.
    public sealed class PreGameLobbyManager
    {
        // A named mutex allocates one stable slot per concurrently running game process.
        // Each slot has its own user-local settings file, preserving reconnect identity
        // without relying on Unity PlayerPrefs (not exposed by RimWorld 1.7 RimRef).
        private static readonly string InstanceSuffix = "." + LocalInstanceSlot.Slot;
        private static readonly string IdKey = "Frontiers.Lobby.PlayerId" + InstanceSuffix;
        private static readonly string TokenKey = "Frontiers.Lobby.Token" + InstanceSuffix;
        private static readonly string NameKey = "Frontiers.Lobby.Name" + InstanceSuffix;
        private static readonly string SessionKey = "Frontiers.Lobby.Session" + InstanceSuffix;
        private static readonly string RosterKey = "Frontiers.Lobby.Roster" + InstanceSuffix;
        private static readonly string LockedKey = "Frontiers.Lobby.Locked" + InstanceSuffix;
        private static readonly string AddressKey = "Frontiers.Lobby.Address" + InstanceSuffix;
        private static readonly string PortKey = "Frontiers.Lobby.Port" + InstanceSuffix;
        private static readonly string ColonyKey = "Frontiers.Lobby.Colony" + InstanceSuffix;
        private static readonly string EmblemKey = "Frontiers.Lobby.Emblem" + InstanceSuffix;
        private static readonly string ColorKey = "Frontiers.Lobby.Color" + InstanceSuffix;
        private static readonly string MottoKey = "Frontiers.Lobby.Motto" + InstanceSuffix;
        private static readonly string ReadyKey = "Frontiers.Lobby.Ready" + InstanceSuffix;

        private static class LocalInstanceSlot
        {
            public static readonly Mutex HeldMutex;
            public static readonly int Slot;

            static LocalInstanceSlot()
            {
                for (int i = 0; i < 16; i++)
                {
                    Mutex candidate = new Mutex(false, @"Local\RimWorldFrontiers.InstanceSlot." + i);
                    bool acquired = false;
                    try { acquired = candidate.WaitOne(0); }
                    catch (AbandonedMutexException) { acquired = true; }
                    if (acquired)
                    {
                        HeldMutex = candidate;
                        Slot = i;
                        return;
                    }
                    candidate.Dispose();
                }
                throw new InvalidOperationException("Trop d'instances RimWorld Frontiers sont déjà ouvertes (maximum : 16).");
            }
        }
        // RimWorld 1.7 no longer exposes UnityEngine.PlayerPrefs through RimRef.
        // Store per-process-slot settings in a small user-local file instead.
        private static class LocalSettings
        {
            private static readonly object Sync = new object();
            private static readonly string FilePath = BuildFilePath();
            private static readonly Dictionary<string, string> Values = Load();

            private static string BuildFilePath()
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrWhiteSpace(root))
                    root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (string.IsNullOrWhiteSpace(root))
                    root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
                string directory = Path.Combine(root, "RimWorldFrontiers", "Instance-" + LocalInstanceSlot.Slot.ToString(CultureInfo.InvariantCulture));
                Directory.CreateDirectory(directory);
                return Path.Combine(directory, "lobby-settings.txt");
            }

            private static Dictionary<string, string> Load()
            {
                Dictionary<string, string> loaded = new Dictionary<string, string>(StringComparer.Ordinal);
                if (!File.Exists(FilePath)) return loaded;
                try
                {
                    foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        int separator = line.IndexOf(':');
                        if (separator <= 0 || separator == line.Length - 1) continue;
                        string key = Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(0, separator)));
                        string value = Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(separator + 1)));
                        loaded[key] = value;
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning("[Frontiers] Could not read local lobby settings: " + ex.Message);
                }
                return loaded;
            }

            public static bool HasKey(string key)
            {
                lock (Sync) return Values.ContainsKey(key);
            }

            public static string GetString(string key, string fallback)
            {
                lock (Sync)
                {
                    string value;
                    return Values.TryGetValue(key, out value) ? value : fallback;
                }
            }

            public static int GetInt(string key, int fallback)
            {
                int value;
                return int.TryParse(GetString(key, null), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
            }

            public static void SetString(string key, string value)
            {
                lock (Sync)
                {
                    Values[key] = value ?? "";
                    SaveLocked();
                }
            }

            public static void SetInt(string key, int value)
            {
                SetString(key, value.ToString(CultureInfo.InvariantCulture));
            }

            public static void DeleteKey(string key)
            {
                lock (Sync)
                {
                    Values.Remove(key);
                    SaveLocked();
                }
            }

            public static void Save()
            {
                lock (Sync) SaveLocked();
            }

            private static void SaveLocked()
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    string temporaryPath = FilePath + ".tmp";
                    List<string> lines = new List<string>(Values.Count);
                    foreach (KeyValuePair<string, string> entry in Values)
                    {
                        string key = Convert.ToBase64String(Encoding.UTF8.GetBytes(entry.Key));
                        string value = Convert.ToBase64String(Encoding.UTF8.GetBytes(entry.Value ?? ""));
                        lines.Add(key + ":" + value);
                    }
                    File.WriteAllLines(temporaryPath, lines, Encoding.UTF8);
                    File.Move(temporaryPath, FilePath, true);
                }
                catch (Exception ex)
                {
                    Log.Warning("[Frontiers] Could not save local lobby settings: " + ex.Message);
                }
            }
        }

        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly Dictionary<int,string> peerPlayers = new Dictionary<int,string>();
        private readonly Dictionary<int,LobbyConnectionEvent> peerEvents = new Dictionary<int,LobbyConnectionEvent>();
        private readonly List<LobbyConnectionEvent> connectionEvents = new List<LobbyConnectionEvent>();
        private readonly ConcurrentQueue<string> asyncErrors = new ConcurrentQueue<string>();
        private readonly List<LobbyMember> members = new List<LobbyMember>();
        private HostServer host;
        private LanClient client;
        private LanLobbyDiscovery discovery;
        private string discoveryError;
        private string playerId;
        private string token;
        private string sessionId;
        private string playerName;
        private string colonyName, emblem, colonyColor, motto;
        private bool ready;
        private string hostAddress = "127.0.0.1";
        private int port = 27855;
        private bool isHost, connected, connecting, locked;
        private string error;

        public static PreGameLobbyManager Instance { get; } = new PreGameLobbyManager();
        private PreGameLobbyManager()
        {
            try { discovery = new LanLobbyDiscovery(); }
            catch (Exception ex) { discoveryError = "Découverte LAN indisponible : " + ex.Message; Log.Warning("[Frontiers] LAN discovery startup failed: " + ex); }
            playerId = ReadStringSetting(IdKey, "Frontiers.Lobby.PlayerId", "");
            token = ReadStringSetting(TokenKey, "Frontiers.Lobby.Token", "");
            playerName = ReadStringSetting(NameKey, "Frontiers.Lobby.Name", "Player");
            colonyName = ReadStringSetting(ColonyKey, "Frontiers.Lobby.Colony", "Nouvelle colonie");
            emblem = ReadStringSetting(EmblemKey, "Frontiers.Lobby.Emblem", "[+]");
            colonyColor = ReadStringSetting(ColorKey, "Frontiers.Lobby.Color", "Bleu");
            motto = ReadStringSetting(MottoKey, "Frontiers.Lobby.Motto", "Vers un nouvel horizon");
            ready = ReadIntSetting(ReadyKey, "Frontiers.Lobby.Ready", 0) == 1;
            hostAddress = ReadStringSetting(AddressKey, "Frontiers.Lobby.Address", "127.0.0.1");
            port = ReadIntSetting(PortKey, "Frontiers.Lobby.Port", 27855);
            sessionId = ReadStringSetting(SessionKey, "Frontiers.Lobby.Session", "");
            locked = ReadIntSetting(LockedKey, "Frontiers.Lobby.Locked", 0) == 1;
            string savedRoster = ReadStringSetting(RosterKey, "Frontiers.Lobby.Roster", "");
            if (!string.IsNullOrEmpty(savedRoster))
            {
                try { LobbyPacket saved = Decode(savedRoster); if (saved.Members != null) members.AddRange(saved.Members); }
                catch { members.Clear(); locked = false; }
            }
            if (string.IsNullOrEmpty(playerId)) playerId = Guid.NewGuid().ToString("N");
            if (string.IsNullOrEmpty(token)) token = Guid.NewGuid().ToString("N");
            LocalSettings.SetString(IdKey, playerId);
            LocalSettings.SetString(TokenKey, token);
            LocalSettings.Save();
        }
        public string PlayerName { get { return playerName; } set { playerName = Normalize(value); LocalSettings.SetString(NameKey, playerName); } }
        public string HostAddress { get { return hostAddress; } set { hostAddress = value ?? ""; } }
        public string ColonyName { get { return colonyName; } }
        public string Emblem { get { return emblem; } }
        public string ColonyColor { get { return colonyColor; } }
        public string Motto { get { return motto; } }
        public bool IsReady { get { return ready; } }
        public int ReadyPlayerCount { get { Pump(); int count=0; for(int i=0;i<members.Count;i++) if(members[i].Ready) count++; return count; } }
        public int Port { get { return port; } set { if(value<1 || value>65535) throw new ArgumentOutOfRangeException(); port=value; } }
        public string SessionId { get { return sessionId ?? ""; } }
        public IList<DiscoveredLobby> DiscoveredLobbies
        {
            get { return discovery == null ? (IList<DiscoveredLobby>)new List<DiscoveredLobby>().AsReadOnly() : discovery.GetLobbies(); }
        }
        public string DiscoveryError { get { return discoveryError; } }
        public bool IsHost { get { return isHost; } }
        public bool IsConnected { get { Pump(); return connected; } }
        public bool IsConnecting { get { return connecting; } }
        public bool IsLocked { get { Pump(); return locked; } }
        public bool HasLockedManifest { get { return LocalSettings.GetInt(LockedKey, 0) == 1 && !string.IsNullOrEmpty(LocalSettings.GetString(SessionKey, "")); } }
        public IList<LobbyMember> Members { get { Pump(); return members.AsReadOnly(); } }
        public IList<LobbyConnectionEvent> ConnectionEvents { get { Pump(); return connectionEvents.AsReadOnly(); } }
        public bool CanLoadWorld { get { Pump(); if(!connected || !locked || members.Count<2) return false; for(int i=0;i<members.Count;i++) if(!members[i].Connected || !members[i].Ready) return false; return true; } }
        public int ConnectedPlayerCount { get { Pump(); int count=0; for(int i=0;i<members.Count;i++) if(members[i].Connected) count++; return count; } }
        public bool HasMinimumPlayers { get { Pump(); return members.Count>=2; } }
        public string Status
        {
            get { Pump(); if(!string.IsNullOrEmpty(error)) return error; if(connecting) return "Connexion en cours"; if(!connected) return "Aucune session"; if(!locked) return "Lobby ouvert — "+members.Count+" joueur(s), 2 minimum"; return CanLoadWorld ? "Équipe complète — prête à partir" : "Prêts : "+ReadyPlayerCount+"/"+members.Count+" — en attente"; }
        }

        public void HostSession()
        {
            EnsureIdle();
            bool resume = HasLockedManifest && !string.IsNullOrEmpty(sessionId);
            if (!resume) { sessionId = Guid.NewGuid().ToString("N"); members.Clear(); locked=false; }
            isHost=true; connected=true; error=null; peerPlayers.Clear(); peerEvents.Clear(); connectionEvents.Clear();
            LobbyMember local = Find(playerId);
            if (local == null)
            {
                if (locked) throw new InvalidOperationException("Ce monde verrouillé appartient à un autre hôte.");
                local = new LobbyMember { PlayerId=playerId, PlayerName=Normalize(playerName), IsHost=true };
                members.Insert(0, local);
            }
            local.PlayerName=Normalize(playerName); local.IsHost=true; local.Connected=true;
            ApplyLocalProfile(local);
            for (int i=0;i<members.Count;i++) { members[i].Ready=false; if(members[i].PlayerId!=playerId) members[i].Connected=false; }
            ready=false; LocalSettings.SetInt(ReadyKey,0);
            PersistManifest();
            host = new HostServer(IPAddress.Any,port);
            try
            {
                host.Start();
                UpdateDiscoveryBeacon();
            }
            catch { host.Dispose(); host=null; connected=false; isHost=false; throw; }
        }
        public async Task JoinDiscoveredLobbyAsync(DiscoveredLobby lobby)
        {
            if (lobby == null) throw new ArgumentNullException(nameof(lobby));
            if (string.IsNullOrWhiteSpace(lobby.Address) || lobby.Port < 1 || lobby.Port > 65535)
                throw new ArgumentException("Les informations de cette session LAN sont invalides.");
            hostAddress = lobby.Address;
            port = lobby.Port;
            sessionId = lobby.SessionId;
            await JoinSessionAsync(lobby.SessionId);
        }
        public async Task JoinSessionAsync(string expectedSessionId = null)
        {
            EnsureIdle();
            if(string.IsNullOrWhiteSpace(hostAddress)) throw new ArgumentException("Adresse de l'hôte requise.");
            connecting=true; error=null;
            if (!string.IsNullOrWhiteSpace(expectedSessionId)) sessionId = expectedSessionId;
            LocalSettings.SetString(AddressKey, hostAddress.Trim()); LocalSettings.SetInt(PortKey, port); LocalSettings.Save();
            LanClient next=new LanClient(); client=next;
            try
            {
                using(CancellationTokenSource connectTimeout=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token))
                {
                    connectTimeout.CancelAfter(TimeSpan.FromSeconds(8));
                    await next.ConnectAsync(hostAddress.Trim(),port,connectTimeout.Token);
                }
                string json=Encode(new LobbyPacket { Type="hello", SessionId=sessionId, PlayerId=playerId, Token=token, PlayerName=Normalize(playerName) });
                await next.SendAsync(json,lifetime.Token);
                Log.Message("[Frontiers] Connexion TCP établie vers " + hostAddress + ":" + port + "; identification envoyée.");
            }
            catch(Exception ex)
            {
                next.Dispose(); client=null; connecting=false;
                error=ex is OperationCanceledException ? "Délai de connexion dépassé (8 secondes)." : ex.Message;
                Log.Warning("[Frontiers] Join failed for " + hostAddress + ":" + port + ": " + ex);
                throw;
            }
        }
        public void SetColonyProfile(string newName, string newEmblem, string newColor, string newMotto)
        {
            colonyName=NormalizeProfile(newName,24,"Nom de colonie"); emblem=NormalizeProfile(newEmblem,8,"Emblème"); colonyColor=NormalizeProfile(newColor,16,"Couleur"); motto=NormalizeProfile(newMotto,48,"Devise");
            LocalSettings.SetString(ColonyKey,colonyName); LocalSettings.SetString(EmblemKey,emblem); LocalSettings.SetString(ColorKey,colonyColor); LocalSettings.SetString(MottoKey,motto); LocalSettings.Save();
            LobbyMember local=Find(playerId); if(local!=null) { ApplyLocalProfile(local); local.Ready=false; ready=false; PersistManifest(); if(isHost) BroadcastSnapshot(); else SendClient(new LobbyPacket{Type="profile",PlayerId=playerId,ColonyName=colonyName,Emblem=emblem,Color=colonyColor,Motto=motto}); }
        }
        public void SetReady(bool value)
        {
            if(!locked) throw new InvalidOperationException("L'hôte doit d'abord verrouiller l'équipe.");
            ready=value; LocalSettings.SetInt(ReadyKey,ready?1:0); LocalSettings.Save();
            LobbyMember local=Find(playerId); if(local!=null) local.Ready=ready;
            if(isHost) { PersistManifest(); BroadcastSnapshot(); } else SendClient(new LobbyPacket{Type="ready",PlayerId=playerId,Ready=ready});
        }
        private void ApplyLocalProfile(LobbyMember m) { m.ColonyName=colonyName; m.Emblem=emblem; m.Color=colonyColor; m.Motto=motto; m.Ready=ready; }
        private static string NormalizeProfile(string value,int max,string label) { string s=(value??"").Trim(); if(s.Length<1 || s.Length>max) throw new ArgumentException(label+" : 1 à "+max+" caractères."); return s; }
        public void LockRoster()
        {
            Pump();
            if(!isHost || !connected) throw new InvalidOperationException("Seul l'hôte peut verrouiller le lobby.");
            if(members.Count<2) throw new InvalidOperationException("Il faut au moins deux joueurs connectés pour verrouiller ce monde.");
            for(int i=0;i<members.Count;i++) if(!members[i].Connected) throw new InvalidOperationException("Tous les joueurs doivent être connectés avant de verrouiller le lobby.");
            locked=true; PersistManifest(); BroadcastSnapshot();
        }
        public void ForgetSavedLobby()
        {
            if (connected || connecting) throw new InvalidOperationException("Déconnectez-vous avant d'effacer le monde enregistré.");
            LocalSettings.DeleteKey(SessionKey); LocalSettings.DeleteKey(RosterKey); LocalSettings.DeleteKey(LockedKey);
            LocalSettings.Save(); sessionId=null; locked=false; members.Clear(); error=null;
        }
        private void PersistManifest()
        {
            if (!isHost && !locked) return;
            LobbyPacket manifest = new LobbyPacket { Type="manifest", SessionId=sessionId, Locked=locked };
            for(int i=0;i<members.Count;i++)
                manifest.Members.Add(new LobbyMember { PlayerId=members[i].PlayerId, PlayerName=members[i].PlayerName, Connected=false, IsHost=members[i].IsHost, ColonyName=members[i].ColonyName, Emblem=members[i].Emblem, Color=members[i].Color, Motto=members[i].Motto, Ready=members[i].Ready });
            LocalSettings.SetString(SessionKey, sessionId ?? "");
            LocalSettings.SetString(RosterKey, Encode(manifest));
            LocalSettings.SetInt(LockedKey, locked ? 1 : 0);
            LocalSettings.SetString(AddressKey, hostAddress ?? "127.0.0.1");
            LocalSettings.SetInt(PortKey, port);
            LocalSettings.Save();
        }
        public void Disconnect()
        {
            if(host!=null) { host.Dispose(); host=null; }
            if(discovery!=null) discovery.StopHosting();
            if(client!=null) { client.Dispose(); client=null; }
            peerPlayers.Clear(); peerEvents.Clear(); connectionEvents.Clear(); members.Clear(); sessionId=null;
            connected=false; connecting=false; isHost=false; locked=false; error=null;
        }
        private void EnsureIdle() { if(connected || connecting) throw new InvalidOperationException("Quittez la session actuelle avant d'en rejoindre une autre."); }
        private static string Normalize(string s) { s=(s??"").Trim(); if(s.Length<1 || s.Length>24) throw new ArgumentException("Le nom doit contenir de 1 à 24 caractères."); return s; }
        private LobbyMember Find(string id) { return members.Find(m=>m.PlayerId==id); }
        private static string ReadStringSetting(string key, string legacyKey, string fallback)
        {
            if (LocalSettings.HasKey(key)) return LocalSettings.GetString(key, fallback);
            if (LocalInstanceSlot.Slot == 0 && LocalSettings.HasKey(legacyKey))
            {
                string legacy = LocalSettings.GetString(legacyKey, fallback);
                LocalSettings.SetString(key, legacy);
                return legacy;
            }
            return fallback;
        }
        private static int ReadIntSetting(string key, string legacyKey, int fallback)
        {
            if (LocalSettings.HasKey(key)) return LocalSettings.GetInt(key, fallback);
            if (LocalInstanceSlot.Slot == 0 && LocalSettings.HasKey(legacyKey))
            {
                int legacy = LocalSettings.GetInt(legacyKey, fallback);
                LocalSettings.SetInt(key, legacy);
                return legacy;
            }
            return fallback;
        }
        private static string StoredToken(string id)
        {
            string key = TokenKey + "." + id;
            if (LocalSettings.HasKey(key)) return LocalSettings.GetString(key, "");
            if (LocalInstanceSlot.Slot == 0)
            {
                string legacyKey = "Frontiers.Lobby.Token." + id;
                if (LocalSettings.HasKey(legacyKey))
                {
                    string legacy = LocalSettings.GetString(legacyKey, "");
                    LocalSettings.SetString(key, legacy);
                    return legacy;
                }
            }
            return "";
        }
        private static void StoreToken(string id,string value) { LocalSettings.SetString(TokenKey+"."+id,value??""); LocalSettings.Save(); }

        public void Pump()
        {
            HostMessage hm;
            while(host!=null && host.TryDequeue(out hm))
            {
                if(hm.Connected)
                {
                    LobbyConnectionEvent attempt = new LobbyConnectionEvent
                    {
                        PeerId = hm.PeerId,
                        RemoteEndpoint = hm.RemoteAddress ?? "Adresse inconnue",
                        State = "Identification en attente",
                        Detail = "Connexion TCP établie ; attente du profil joueur.",
                        Timestamp = DateTime.Now,
                        Authenticated = false
                    };
                    peerEvents[hm.PeerId] = attempt;
                    AddConnectionEvent(attempt);
                    Log.Message("[Frontiers][Host] TCP peer #" + hm.PeerId + " from " + attempt.RemoteEndpoint + "; waiting for identity.");
                    continue;
                }
                if(hm.Disconnected)
                {
                    LobbyConnectionEvent attempt;
                    if(peerEvents.TryGetValue(hm.PeerId, out attempt) && !attempt.Authenticated && attempt.State!="Refusé" && attempt.State!="Identification expirée")
                    {
                        attempt.State = "Déconnecté avant identification";
                        attempt.Detail = "Le client a fermé la connexion avant d'envoyer son identité.";
                        attempt.Timestamp = DateTime.Now;
                    }
                    string id;
                    if(peerPlayers.TryGetValue(hm.PeerId,out id))
                    {
                        peerPlayers.Remove(hm.PeerId);
                        LobbyMember m=Find(id);
                        if(m!=null) m.Connected=false;
                        if(peerEvents.TryGetValue(hm.PeerId,out attempt))
                        {
                            attempt.State = "Déconnecté";
                            attempt.Detail = "Le joueur a quitté la session.";
                            attempt.Timestamp = DateTime.Now;
                        }
                        BroadcastSnapshot();
                    }
                    peerEvents.Remove(hm.PeerId);
                    continue;
                }

                LobbyConnectionEvent connection;
                peerEvents.TryGetValue(hm.PeerId, out connection);
                try
                {
                    LobbyPacket p=Decode(hm.Payload);
                    if(p==null) { RejectPeer(hm.PeerId,connection,"Paquet vide ou illisible."); continue; }
                    if(p.Type=="profile" || p.Type=="ready")
                    {
                        string knownId;
                        if(!peerPlayers.TryGetValue(hm.PeerId,out knownId) || knownId!=p.PlayerId)
                        {
                            RejectPeer(hm.PeerId,connection,"Message reçu avant identification ou identifiant incohérent.");
                            continue;
                        }
                        LobbyMember updated=Find(knownId);
                        if(updated==null) { RejectPeer(hm.PeerId,connection,"Joueur introuvable dans le roster."); continue; }
                        if(p.Type=="profile")
                        {
                            updated.ColonyName=NormalizeProfile(p.ColonyName,24,"Nom de colonie");
                            updated.Emblem=NormalizeProfile(p.Emblem,8,"Emblème");
                            updated.Color=NormalizeProfile(p.Color,16,"Couleur");
                            updated.Motto=NormalizeProfile(p.Motto,48,"Devise");
                            updated.Ready=false;
                        }
                        else if(locked) updated.Ready=p.Ready;
                        PersistManifest(); BroadcastSnapshot(); continue;
                    }
                    if(p.Type!="hello")
                    {
                        RejectPeer(hm.PeerId,connection,"Premier message attendu : hello.");
                        continue;
                    }
                    if(string.IsNullOrWhiteSpace(p.PlayerId) || p.PlayerId.Length>64 ||
                       string.IsNullOrWhiteSpace(p.PlayerName) || string.IsNullOrWhiteSpace(p.Token))
                    {
                        RejectPeer(hm.PeerId,connection,"Identité incomplète : nom, identifiant et jeton sont obligatoires.");
                        continue;
                    }
                    if(!string.IsNullOrEmpty(p.SessionId) && !string.Equals(p.SessionId,sessionId,StringComparison.Ordinal))
                    {
                        RejectPeer(hm.PeerId,connection,"Cette adresse héberge une autre session Frontiers.");
                        continue;
                    }
                    string alreadyConnectedPeer;
                    if(peerPlayers.TryGetValue(hm.PeerId,out alreadyConnectedPeer))
                    {
                        RejectPeer(hm.PeerId,connection,"Cette connexion est déjà identifiée.");
                        continue;
                    }
                    bool duplicatePlayer=false;
                    foreach(KeyValuePair<int,string> active in peerPlayers)
                        if(active.Value==p.PlayerId) { duplicatePlayer=true; break; }
                    if(duplicatePlayer)
                    {
                        RejectPeer(hm.PeerId,connection,"Ce joueur est déjà connecté depuis une autre instance.");
                        continue;
                    }

                    LobbyMember m=Find(p.PlayerId);
                    if(m!=null)
                    {
                        if(!string.Equals(StoredToken(m.PlayerId),p.Token,StringComparison.Ordinal))
                        {
                            RejectPeer(hm.PeerId,connection,"Jeton de reconnexion invalide.");
                            continue;
                        }
                    }
                    else
                    {
                        if(locked)
                        {
                            RejectPeer(hm.PeerId,connection,"Lobby verrouillé : seuls les joueurs d'origine peuvent revenir.");
                            continue;
                        }
                        m=new LobbyMember{PlayerId=p.PlayerId,PlayerName=Normalize(p.PlayerName),ColonyName="Nouvelle colonie",Emblem="[+]",Color="Bleu",Motto="Vers un nouvel horizon"};
                        members.Add(m);
                        StoreToken(m.PlayerId,p.Token);
                    }
                    m.PlayerName=Normalize(p.PlayerName);
                    m.Connected=true;
                    peerPlayers[hm.PeerId]=m.PlayerId;
                    if(connection!=null)
                    {
                        connection.PlayerName=m.PlayerName;
                        connection.PlayerId=m.PlayerId;
                        connection.State="Identifié";
                        connection.Detail="Joueur authentifié : "+m.PlayerName+" ("+ShortId(m.PlayerId)+").";
                        connection.Timestamp=DateTime.Now;
                        connection.Authenticated=true;
                    }
                    Log.Message("[Frontiers][Host] Authenticated player " + m.PlayerName + " (" + ShortId(m.PlayerId) + ") from " + (connection==null?"unknown":connection.RemoteEndpoint) + ".");
                    SendHost(hm.PeerId,new LobbyPacket{Type="welcome",SessionId=sessionId,PlayerId=m.PlayerId,Token=StoredToken(m.PlayerId)});
                    BroadcastSnapshot();
                }
                catch(Exception ex)
                {
                    RejectPeer(hm.PeerId,connection,"Erreur de protocole : "+ex.Message);
                }
            }

            string payload;
            while(client!=null && client.TryDequeue(out payload))
            {
                try
                {
                    LobbyPacket p=Decode(payload);
                    if(p.Type=="reject") { client.Dispose(); client=null; connecting=false; connected=false; error=string.IsNullOrEmpty(p.Error)?"Connexion refusée par l’hôte.":p.Error; Log.Warning("[Frontiers] Host rejected lobby join: " + error); }
                    else if(p.Type=="welcome")
                    {
                        sessionId=p.SessionId; playerId=p.PlayerId; token=p.Token;
                        LocalSettings.SetString(IdKey,playerId); LocalSettings.SetString(TokenKey,token); LocalSettings.Save();
                        connecting=false; connected=true;
                        Log.Message("[Frontiers] Lobby handshake accepted. Session " + sessionId + ", player " + playerId + ".");
                        SendClient(new LobbyPacket{Type="profile",PlayerId=playerId,ColonyName=colonyName,Emblem=emblem,Color=colonyColor,Motto=motto});
                    }
                    else if(p.Type=="snapshot")
                    {
                        sessionId=p.SessionId; locked=p.Locked; members.Clear();
                        if(p.Members!=null) members.AddRange(p.Members);
                        LobbyMember local=Find(playerId); if(local!=null) { ready=local.Ready; LocalSettings.SetInt(ReadyKey,ready?1:0); }
                        PersistManifest();
                    }
                }
                catch(Exception ex) { error=ex.Message; }
            }
            string asyncError;
            while(asyncErrors.TryDequeue(out asyncError)) error=asyncError;
            if(client!=null && client.HasDisconnected)
            {
                client.Dispose(); client=null; connecting=false; connected=false;
                error="Connexion à l'hôte perdue.";
            }

            if(host!=null)
            {
                DateTime timeout=DateTime.Now.AddSeconds(-10);
                foreach(KeyValuePair<int,LobbyConnectionEvent> entry in peerEvents)
                {
                    LobbyConnectionEvent attempt=entry.Value;
                    if(!attempt.Authenticated && attempt.State=="Identification en attente" && attempt.Timestamp<timeout)
                    {
                        attempt.State="Identification expirée";
                        attempt.Detail="Aucun message d'identification reçu en 10 secondes ; connexion fermée.";
                        attempt.Timestamp=DateTime.Now;
                        host.DisconnectPeer(entry.Key);
                    }
                }
            }
            if(isHost) UpdateDiscoveryBeacon();
        }

        private void AddConnectionEvent(LobbyConnectionEvent item)
        {
            connectionEvents.Insert(0,item);
            while(connectionEvents.Count>12) connectionEvents.RemoveAt(connectionEvents.Count-1);
        }

        private static string ShortId(string id)
        {
            if(string.IsNullOrEmpty(id)) return "inconnu";
            return id.Length<=8 ? id : id.Substring(0,8);
        }

        private void RejectPeer(int peerId, LobbyConnectionEvent attempt, string reason)
        {
            if(attempt!=null)
            {
                attempt.State="Refusé";
                attempt.Detail=reason;
                attempt.Timestamp=DateTime.Now;
            }
            Log.Warning("[Frontiers][Host] Rejected peer #" + peerId + ": " + reason);
            HostServer current=host;
            if(current==null) return;
            Task.Run(async delegate
            {
                try
                {
                    string rejection=Encode(new LobbyPacket{Type="reject",Error=reason});
                    await current.SendToAsync(peerId,rejection,CancellationToken.None).ConfigureAwait(false);
                    await Task.Delay(250).ConfigureAwait(false);
                }
                catch { }
                current.DisconnectPeer(peerId);
            });
        }
        private void UpdateDiscoveryBeacon()
        {
            if (discovery == null || !isHost || !connected) return;
            int connectedCount=0;
            for(int i=0;i<members.Count;i++) if(members[i].Connected) connectedCount++;
            discovery.UpdateHost(sessionId, Normalize(playerName), colonyName, port, connectedCount, locked);
        }
        private void BroadcastSnapshot()
        {
            LobbyPacket p=new LobbyPacket{Type="snapshot",SessionId=sessionId,Locked=locked};
            for(int i=0;i<members.Count;i++) p.Members.Add(new LobbyMember{PlayerId=members[i].PlayerId,PlayerName=members[i].PlayerName,Connected=members[i].Connected,IsHost=members[i].IsHost,ColonyName=members[i].ColonyName,Emblem=members[i].Emblem,Color=members[i].Color,Motto=members[i].Motto,Ready=members[i].Ready});
            string json=Encode(p);
            if(locked) PersistManifest();
            if(host==null) return;
            foreach(int peer in new List<int>(peerPlayers.Keys)) SendRaw(peer,json);
        }
        private void SendHost(int peer,LobbyPacket p) { SendRaw(peer,Encode(p)); }
        private void SendClient(LobbyPacket p) { LanClient current=client; if(current==null) return; Task.Run(async delegate { try { await current.SendAsync(Encode(p),lifetime.Token).ConfigureAwait(false); } catch(Exception ex) { asyncErrors.Enqueue(ex.Message); } }); }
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