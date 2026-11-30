using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using RimWorld.Planet;
using RimWorld;
using RimWorldFrontiers.Networking;
using RimWorldFrontiers.UI;
using Verse;

namespace RimWorldFrontiers.Sessions
{
    public sealed class FrontiersGameComponent : GameComponent
    {
        private readonly Game game;
        private HostServer host;
        private LanClient client;
        private HostSessionRegistry registry;
        private readonly HostActionAuthority actions = new HostActionAuthority();
        private readonly List<ActionRequest> incomingActions = new List<ActionRequest>();
        private List<LocalTradeEscrow> localTradeEscrows = new List<LocalTradeEscrow>();
        private List<TradeTransferRecord> tradeTransfers = new List<TradeTransferRecord>();
        private List<string> completedInboundTradeIds = new List<string>();
        private List<ColonyPresence> colonies = new List<ColonyPresence>();
        private List<FrontiersCaravanPresence> remoteCaravans = new List<FrontiersCaravanPresence>();
        private List<LocalCaravanRoute> localCaravanRoutes = new List<LocalCaravanRoute>();
        private List<string> sentCaravanInvitations = new List<string>();
        private readonly HashSet<string> shownCaravanInvitationIds = new HashSet<string>();
        private List<RemotePlayerRecord> remotePlayers = new List<RemotePlayerRecord>();
        private readonly HashSet<string> knownPlayers = new HashSet<string>();
        private List<SessionPlayerSaveData> savedPlayers = new List<SessionPlayerSaveData>();
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private string sessionId;
        private string playerId;
        private string reconnectToken;
        private string playerName = "Player";
        private string worldSeed;
        private string worldFingerprint;
        private int worldTileCount;
        private int port = 27855;
        private string hostAddress = "127.0.0.1";
        private bool isHost;
        private bool connected;
        private bool connecting;
        private bool worldCompatible = true;
        private long snapshotRevision;
        private int lastPresenceTick = -600;
        private bool sessionPaused, pauseDialogOpen, waitingForReconnect, endSessionPending;
        private string disconnectedPlayerName = string.Empty;
        private long pauseDeadlineUtcTicks, endSessionDeadlineUtcTicks, nextReconnectAttemptUtcTicks;
        public bool IsSessionPaused { get { return sessionPaused; } }
        public bool IsWaitingForReconnect { get { return waitingForReconnect; } }
        public string DisconnectedPlayerName { get { return disconnectedPlayerName; } }
        public int PauseRemainingSeconds
        {
            get {
                if (!sessionPaused) return 0;
                long remaining = pauseDeadlineUtcTicks - DateTime.UtcNow.Ticks;
                return remaining <= 0 ? 0 : (int)Math.Ceiling(TimeSpan.FromTicks(remaining).TotalSeconds);
            }
        }

        public FrontiersGameComponent(Game game) : base()
        {
            this.game = game;
        }

        public string LocalPlayerId { get { return playerId; } }
        public bool IsHost { get { return isHost; } }
        public bool IsConnected { get { return connected; } }
        public bool IsConnecting { get { return connecting; } }
        public bool IsWorldCompatible { get { return worldCompatible; } }
        public string Status
        {
            get
            {
                if (sessionPaused) return "Session en pause — " + disconnectedPlayerName + " déconnecté (" + PauseRemainingSeconds + " s)";
                if (connecting) return "Connexion en cours...";
                if (connected) return isHost ? "Hôte LAN actif" : "Connecté à " + hostAddress;
                return "Déconnecté";
            }
        }
        public IList<ColonyPresence> Colonies { get { return colonies.AsReadOnly(); } }
        public IList<FrontiersCaravanPresence> RemoteCaravans { get { return remoteCaravans.AsReadOnly(); } }
        public IList<Caravan> LocalCaravans { get { return Find.WorldObjects == null ? (IList<Caravan>)new List<Caravan>() : Find.WorldObjects.Caravans; } }
        public IList<ActionRequest> IncomingActions { get { return incomingActions.AsReadOnly(); } }
        public int Port { get { return port; } }
        public string PlayerName { get { return playerName; } set { playerName = NormalizeName(value); } }
        public string HostAddress { get { return hostAddress; } set { hostAddress = value ?? string.Empty; } }

        public void StartHosting(int listenPort)
        {
            if (connected || connecting) throw new InvalidOperationException("Une session est déjà active.");
            port = listenPort;
            playerName = NormalizeName(playerName);
            worldSeed = Find.World == null || Find.World.info == null ? string.Empty : Find.World.info.seedString;
            worldTileCount = Find.WorldGrid == null ? 0 : Find.WorldGrid.TilesCount;
            worldFingerprint = WorldCompatibilityFingerprint.Compute(game);
            Guid savedSession = Guid.Empty;
            Guid savedHostPlayer = Guid.Empty;
            bool hasSavedSession = Guid.TryParse(sessionId, out savedSession) && Guid.TryParse(playerId, out savedHostPlayer);
            registry = hasSavedSession ? new HostSessionRegistry(playerName, savedSession, savedHostPlayer) : new HostSessionRegistry(playerName);
            for (int i = 0; i < savedPlayers.Count; i++)
                registry.RestorePlayer(savedPlayers[i].PlayerId, savedPlayers[i].PlayerName, savedPlayers[i].ReconnectToken);
            sessionId = registry.SessionId.ToString("N");
            playerId = registry.HostPlayerId.ToString("N");
            reconnectToken = Guid.NewGuid().ToString("N");
            knownPlayers.Clear();
            knownPlayers.Add(playerId);
            for (int i = 0; i < savedPlayers.Count; i++) knownPlayers.Add(savedPlayers[i].PlayerId);
            host = new HostServer(IPAddress.Any, port);
            host.Start();
            isHost = true;
            connected = true;
            worldCompatible = true;
            RefreshLocalColony();
            if (savedPlayers.Count > 0) BeginSessionPause("Reconnexion des joueurs", false);
            Log.Message("[Frontiers] Hôte LAN démarré sur le port " + port + ".");
        }

        public async Task JoinHostAsync(string address, int serverPort)
        {
            if (connected || connecting) throw new InvalidOperationException("Une session est déjà active.");
            if (string.IsNullOrWhiteSpace(address)) throw new ArgumentException("Adresse IP ou nom d'hôte requis.");
            hostAddress = address.Trim();
            port = serverPort;
            playerName = NormalizeName(playerName);
            worldSeed = Find.World == null || Find.World.info == null ? string.Empty : Find.World.info.seedString;
            worldTileCount = Find.WorldGrid == null ? 0 : Find.WorldGrid.TilesCount;
            worldFingerprint = WorldCompatibilityFingerprint.Compute(game);
            connecting = true;
            worldCompatible = true;
            LanClient newClient = new LanClient();
            client = newClient;
            try
            {
                await newClient.ConnectAsync(hostAddress, port, lifetime.Token).ConfigureAwait(false);
                await newClient.SendAsync(ProtocolCodec.Serialize(ProtocolCodec.CreateHello(playerName, reconnectToken, sessionId)), lifetime.Token).ConfigureAwait(false);
                Log.Message("[Frontiers] Handshake LAN envoyé à " + hostAddress + ":" + port + ".");
            }
            catch
            {
                newClient.Dispose();
                client = null;
                connecting = false;
                throw;
            }
        }

        public void ForgetSavedSession()
        {
            if (connected || connecting) throw new InvalidOperationException("Déconnectez-vous avant d'effacer la session sauvegardée.");
            sessionId = null;
            playerId = null;
            reconnectToken = null;
            savedPlayers.Clear();
            colonies.Clear();
            knownPlayers.Clear();
            SyncWorldMarkers();
        }

        public void Disconnect()
        {
            if (host != null) { host.Dispose(); host = null; }
            if (client != null) { client.Dispose(); client = null; }
            connected = false;
            connecting = false;
            worldCompatible = true;
            isHost = false;
            registry = null;
            knownPlayers.Clear();
            sessionPaused = false; pauseDialogOpen = false; waitingForReconnect = false; endSessionPending = false;
            Log.Message("[Frontiers] Déconnecté de la session LAN.");
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            SyncWorldMarkers();
        }

        public override void GameComponentUpdate()
        {
            base.GameComponentUpdate();
            // Network queues are deliberately pumped from Update as well as Tick:
            // a force-paused RimWorld simulation must still accept reconnect handshakes.
            if (host != null) DrainHostMessages();
            if (client != null)
            {
                DrainClientMessages();
                if (client != null && client.HasDisconnected)
                {
                    client.Dispose();
                    client = null;
                    connected = false;
                    connecting = false;
                    if (!sessionPaused) BeginLocalPause("Hôte");
                }
            }
            if (sessionPaused && !isHost && !connected && !connecting && DateTime.UtcNow.Ticks >= nextReconnectAttemptUtcTicks)
            {
                nextReconnectAttemptUtcTicks = DateTime.UtcNow.AddSeconds(3).Ticks;
                Task retry = JoinHostAsync(hostAddress, port);
                retry.ContinueWith(delegate(Task t)
                {
                    if (t.IsFaulted) Log.Warning("[Frontiers] Reconnexion automatique en attente : " + t.Exception.GetBaseException().Message);
                });
            }
            if (sessionPaused)
            {
                if (!pauseDialogOpen && Current.Game == game)
                {
                    Find.WindowStack.Add(new Dialog_FrontiersSessionPaused(this));
                    pauseDialogOpen = true;
                }
                PumpPauseTimer();
            }
            ShowPendingCaravanInvitation();
            if (endSessionPending && DateTime.UtcNow.Ticks >= endSessionDeadlineUtcTicks)
            {
                endSessionPending = false;
                Disconnect();
            }
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();
            UpdateLocalCaravanRoutes();
            if (host != null) DrainHostMessages();
            if (client != null)
            {
                DrainClientMessages();
                if (client != null && client.HasDisconnected)
                {
                    client.Dispose();
                    client = null;
                    connected = false;
                    connecting = false;
                    BeginLocalPause("Hôte");
                    Log.Warning("[Frontiers] La connexion à l'hôte LAN a été interrompue.");
                }
            }
            if (connected && !sessionPaused && Find.TickManager != null && Find.TickManager.TicksGame - lastPresenceTick >= 600)
            {
                lastPresenceTick = Find.TickManager.TicksGame;
                RefreshLocalColony();
                if (isHost) PublishSnapshot();
                else SendClientPresence();
            }
        }


        private void BeginSessionPause(string player, bool broadcast)
        {
            if (!sessionPaused)
            {
                sessionPaused = true;
                disconnectedPlayerName = string.IsNullOrEmpty(player) ? "Un joueur" : player;
                pauseDeadlineUtcTicks = DateTime.UtcNow.AddMinutes(5).Ticks;
                waitingForReconnect = false;
                Log.Warning("[Frontiers] Session en pause : " + disconnectedPlayerName + " est déconnecté. Délai : 5 minutes.");
            }
            else if (!string.IsNullOrEmpty(player) && disconnectedPlayerName.IndexOf(player, StringComparison.OrdinalIgnoreCase) < 0)
            {
                disconnectedPlayerName += ", " + player;
                Log.Warning("[Frontiers] Déconnexion supplémentaire pendant la pause : " + player + ".");
            }
            if (Find.TickManager != null) Find.TickManager.Pause();
            if (broadcast) BroadcastPauseState();
        }

        private void BeginLocalPause(string player)
        {
            if (sessionPaused) return;
            BeginSessionPause(player, false);
        }

        private void ApplyRemotePause(SessionPausePayload pause)
        {
            if (pause == null) return;
            sessionPaused = true;
            disconnectedPlayerName = string.IsNullOrEmpty(pause.PlayerName) ? "Un joueur" : pause.PlayerName;
            pauseDeadlineUtcTicks = DateTime.UtcNow.AddSeconds(Math.Max(0, Math.Min(300, pause.RemainingSeconds))).Ticks;
            waitingForReconnect = false;
            if (Find.TickManager != null) Find.TickManager.Pause();
        }

        private void BroadcastPauseState()
        {
            if (!isHost || host == null || registry == null) return;
            SessionPausePayload state = new SessionPausePayload { PlayerName = disconnectedPlayerName, RemainingSeconds = PauseRemainingSeconds };
            ProtocolMessage packet = new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "session_paused", MessageId = Guid.NewGuid().ToString("N"), JsonData = SessionPayloadCodec.Serialize(state) };
            foreach (SessionPlayer player in registry.GetConnectedPlayers())
            {
                int peerId;
                if (registry.TryGetPeerId(player.PlayerId.ToString("N"), out peerId)) SendHostMessage(peerId, packet);
            }
        }

        private void SendPauseStateTo(int peerId)
        {
            if (!sessionPaused) return;
            SessionPausePayload state = new SessionPausePayload { PlayerName = disconnectedPlayerName, RemainingSeconds = PauseRemainingSeconds };
            SendHostMessage(peerId, new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "session_paused", MessageId = Guid.NewGuid().ToString("N"), JsonData = SessionPayloadCodec.Serialize(state) });
        }

        private void ResumeSession()
        {
            if (!sessionPaused) return;
            ClearSessionPause();
            if (isHost && host != null)
            {
                ProtocolMessage packet = new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "session_resumed", MessageId = Guid.NewGuid().ToString("N") };
                foreach (SessionPlayer player in registry.GetConnectedPlayers())
                {
                    int peerId;
                    if (registry.TryGetPeerId(player.PlayerId.ToString("N"), out peerId)) SendHostMessage(peerId, packet);
                }
                PublishSnapshot();
            }
            Log.Message("[Frontiers] Tous les joueurs sont reconnectés. La session reprend.");
        }

        private void ClearSessionPause()
        {
            sessionPaused = false; pauseDeadlineUtcTicks = 0; waitingForReconnect = false;
            disconnectedPlayerName = string.Empty; pauseDialogOpen = false;
            if (Find.TickManager != null) Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
        }

        public void SetWaitingForReconnect() { waitingForReconnect = true; }

        public void LeaveDuringPause()
        {
            ClearSessionPause();
            SaveReconnectGame();
            Disconnect();
        }

        private void PumpPauseTimer()
        {
            if (!sessionPaused || PauseRemainingSeconds > 0 || endSessionPending) return;
            ClearSessionPause();
            SaveReconnectGame();
            if (isHost && host != null)
            {
                ProtocolMessage packet = new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "session_ending", MessageId = Guid.NewGuid().ToString("N") };
                foreach (SessionPlayer player in registry.GetConnectedPlayers())
                {
                    int peerId;
                    if (registry.TryGetPeerId(player.PlayerId.ToString("N"), out peerId)) SendHostMessage(peerId, packet);
                }
                endSessionPending = true;
                endSessionDeadlineUtcTicks = DateTime.UtcNow.AddMilliseconds(500).Ticks;
            }
            else Disconnect();
        }

        private void SaveReconnectGame()
        {
            try { if (Current.Game != null) GameDataSaveLoader.SaveGame("Frontiers-Reconnect"); }
            catch (Exception ex) { Log.Warning("[Frontiers] Sauvegarde automatique impossible : " + ex.Message); }
        }

        private void DrainHostMessages()
        {
            HostMessage message;
            while (host != null && host.TryDequeue(out message))
            {
                if (message.Connected) { registry.OnPeerConnected(message.PeerId); continue; }
                if (message.Disconnected)
                {
                    SessionPlayer disconnectedPlayer = registry.GetPlayerForPeer(message.PeerId);
                    registry.OnPeerDisconnected(message.PeerId);
                    if (disconnectedPlayer != null) BeginSessionPause(disconnectedPlayer.Name, true);
                    continue;
                }
                try
                {
                    ProtocolMessage packet = ProtocolCodec.Deserialize(message.Payload);
                    if (packet.Type == "hello")
                    {
                        ProtocolMessage response;
                        bool accepted = registry.TryAcceptHello(message.PeerId, packet, out response);
                        if (accepted)
                        {
                            SessionPlayer acceptedPlayer = registry.GetPlayerForPeer(message.PeerId);
                            if (acceptedPlayer != null)
                            {
                                knownPlayers.Add(acceptedPlayer.PlayerId.ToString("N"));
                                SaveRetainedPlayers();
                            }
                        }
                        SendHostMessage(message.PeerId, response);
                        if (accepted)
                        {
                            SessionPlayer acceptedPlayer = registry.GetPlayerForPeer(message.PeerId);
                            if (acceptedPlayer != null)
                            {
                                IList<ActionRequest> pendingForPlayer = actions.GetPendingForTarget(acceptedPlayer.PlayerId.ToString("N"));
                                for (int i = 0; i < pendingForPlayer.Count; i++)
                                    SendHostMessage(message.PeerId, new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "action_incoming", MessageId = Guid.NewGuid().ToString("N"), PlayerName = "Session", JsonData = SessionPayloadCodec.Serialize(pendingForPlayer[i]) });
                                RedeliverTradeTransfersTo(acceptedPlayer.PlayerId.ToString("N"));
                            }
                            if (sessionPaused && registry.AreAllPlayersConnected()) ResumeSession();
                            else if (sessionPaused) SendPauseStateTo(message.PeerId);
                            PublishSnapshot();
                        }
                    }
                    else if (packet.Type == "colony_presence" && IsRegisteredPeer(message.PeerId))
                    {
                        ColonyPresence presence = SessionPayloadCodec.Deserialize<ColonyPresence>(packet.JsonData);
                        SessionPlayer peer = FindSessionPlayer(message.PeerId);
                        if (peer != null)
                        {
                            presence.PlayerId = peer.PlayerId.ToString("N");
                            presence.PlayerName = peer.Name;
                            if (presence.Caravans == null) presence.Caravans = new List<FrontiersCaravanPresence>();
                            for (int ci = presence.Caravans.Count - 1; ci >= 0; ci--)
                            {
                                FrontiersCaravanPresence cp = presence.Caravans[ci];
                                ColonyPresence targetPresence = cp == null ? null : colonies.Find(delegate(ColonyPresence item) { return item != null && item.PlayerId == cp.TargetPlayerId; });
                                if (cp == null || string.IsNullOrEmpty(cp.CaravanId) || targetPresence == null || targetPresence.PlayerId == peer.PlayerId.ToString("N"))
                                { presence.Caravans.RemoveAt(ci); continue; }
                                cp.OwnerPlayerId = peer.PlayerId.ToString("N");
                                cp.OwnerName = peer.Name;
                                cp.TargetTile = targetPresence.Tile;
                                cp.TargetColonyName = targetPresence.ColonyName;
                            }
                            if (presence.WorldSeed != worldSeed || presence.MapTileCount != worldTileCount || presence.WorldFingerprint != worldFingerprint || presence.Tile < 0 || presence.Tile >= worldTileCount)
                            {
                                SendHostMessage(message.PeerId, new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "world_mismatch", MessageId = Guid.NewGuid().ToString("N"), Error = "Le monde, le scénario, les DLC ou la liste/ordre des mods ne correspondent pas à l'hôte. Recréez la partie avec la configuration exacte." });
                                continue;
                            }
                            UpsertColony(presence);
                            SyncWorldMarkers();
                            SyncRemoteCaravanMarkers();
                            PublishSnapshot();
                        }
                    }
                    else if (packet.Type == "action_request" && IsRegisteredPeer(message.PeerId))
                    {
                        ActionRequest request = SessionPayloadCodec.Deserialize<ActionRequest>(packet.JsonData);
                        SessionPlayer peer = FindSessionPlayer(message.PeerId);
                        if (request.IsResponse)
                        {
                            string actorId;
                            string targetId;
                            ActionRequest originalRequest;
                            actions.TryGetPendingRequest(request.RequestId, out originalRequest);
                            actions.TryGetParticipants(request.RequestId, out actorId, out targetId);
                            ActionResult response = actions.Respond(request.RequestId, peer.PlayerId.ToString("N"), request.Accept);
                            ProtocolMessage resultPacket = new ProtocolMessage
                            {
                                Version = ProtocolCodec.CurrentVersion, Type = "action_result",
                                MessageId = Guid.NewGuid().ToString("N"),
                                JsonData = SessionPayloadCodec.Serialize(response)
                            };
                            SendHostMessage(message.PeerId, resultPacket);
                            int actorPeer;
                            if (!string.IsNullOrEmpty(actorId) && registry.TryGetPeerId(actorId, out actorPeer))
                                SendHostMessage(actorPeer, resultPacket);
                            else if (actorId == playerId)
                                incomingActions.RemoveAll(delegate(ActionRequest item) { return item.RequestId == request.RequestId; });
                            if (originalRequest != null && originalRequest.Kind == "caravan_invite" && response.Accepted)
                                OpenCaravanTradeForParticipants(originalRequest, actorId, targetId);
                            else if (originalRequest != null && (originalRequest.Kind == "trade_offer" || originalRequest.Kind == "gift_offer") && response.Accepted)
                                BeginTradeTransfer(originalRequest, actorId, targetId);
                            else if (originalRequest != null && originalRequest.Kind == "caravan_invite" && !response.Accepted)
                                NotifyCaravanInvitationRefused(originalRequest, actorId);
                            else if (originalRequest != null && (originalRequest.Kind == "trade_offer" || originalRequest.Kind == "gift_offer") && actorId == playerId)
                                RollbackLocalTrade(request.RequestId);
                        }
                        else
                        {
                            if (request.TargetPlayerId != playerId && !registry.TryGetPeerId(request.TargetPlayerId, out _))
                            {
                                ActionResult offline = new ActionResult { RequestId = request.RequestId, Accepted = false, State = "rejected", Reason = "Le joueur cible n'est pas connecté." };
                                SendHostMessage(message.PeerId, new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "action_result", MessageId = Guid.NewGuid().ToString("N"), JsonData = SessionPayloadCodec.Serialize(offline) });
                                continue;
                            }
                            string validationReason;
                            if ((request.Kind == "trade_offer" || request.Kind == "gift_offer") && !ValidateTradeOffer(request.Payload, out validationReason))
                            {
                                ActionResult invalidTrade = new ActionResult { RequestId = request.RequestId, Accepted = false, State = "rejected", Reason = validationReason };
                                SendHostMessage(message.PeerId, new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "action_result", MessageId = Guid.NewGuid().ToString("N"), JsonData = SessionPayloadCodec.Serialize(invalidTrade) });
                                continue;
                            }
                            ActionResult result = actions.Submit(peer.PlayerId.ToString("N"), request, knownPlayers);
                            SendHostMessage(message.PeerId, new ProtocolMessage
                            {
                                Version = ProtocolCodec.CurrentVersion, Type = "action_result",
                                MessageId = Guid.NewGuid().ToString("N"),
                                JsonData = SessionPayloadCodec.Serialize(result)
                            });
                            if (result.Accepted)
                            {
                                if (request.TargetPlayerId == playerId) incomingActions.Add(request);
                                else
                                {
                                    int targetPeer;
                                    if (registry.TryGetPeerId(request.TargetPlayerId, out targetPeer))
                                        SendHostMessage(targetPeer, new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "action_incoming", MessageId = Guid.NewGuid().ToString("N"), PlayerName = peer.Name, JsonData = SessionPayloadCodec.Serialize(request) });
                                }
                            }
                        }
                    }
                    else if (packet.Type == "trade_delivery_ack" && IsRegisteredPeer(message.PeerId))
                    {
                        TradeDeliveryAck ack = SessionPayloadCodec.Deserialize<TradeDeliveryAck>(packet.JsonData);
                        SessionPlayer peer = FindSessionPlayer(message.PeerId);
                        TradeTransferRecord transfer = tradeTransfers.Find(delegate(TradeTransferRecord item) { return item.RequestId == ack.RequestId; });
                        if (peer != null && transfer != null && transfer.TargetPlayerId == peer.PlayerId.ToString("N") && transfer.State == "awaiting_delivery")
                            CompleteTradeTransfer(transfer, ack.Success, ack.Reason);
                    }
                }
                catch (Exception ex) { Log.Warning("[Frontiers] Paquet client ignoré : " + ex.Message); }
            }
        }

        private void DrainClientMessages()
        {
            string payload;
            while (client != null && client.TryDequeue(out payload))
            {
                try
                {
                    ProtocolMessage packet = ProtocolCodec.Deserialize(payload);
                    if (packet.Type == "welcome")
                    {
                        sessionId = packet.SessionId;
                        playerId = packet.PlayerId;
                        reconnectToken = packet.ReconnectToken;
                        connecting = false;
                        connected = true;
                        isHost = false;
                        knownPlayers.Add(playerId);
                        SendClientPresence();
                        Log.Message("[Frontiers] Connecté à la session " + sessionId + ".");
                    }
                    else if (packet.Type == "reject")
                    {
                        connecting = false;
                        connected = false;
                        Log.Warning("[Frontiers] Connexion refusée : " + packet.Error);
                    }
                    else if (packet.Type == "session_paused")
                    {
                        ApplyRemotePause(SessionPayloadCodec.Deserialize<SessionPausePayload>(packet.JsonData));
                    }
                    else if (packet.Type == "session_resumed")
                    {
                        ClearSessionPause();
                    }
                    else if (packet.Type == "session_ending")
                    {
                        ClearSessionPause();
                        SaveReconnectGame();
                        Disconnect();
                    }
                    else if (packet.Type == "world_mismatch")
                    {
                        worldCompatible = false;
                        Log.Warning("[Frontiers] Monde incompatible : " + packet.Error);
                    }
                    else if (packet.Type == "world_snapshot")
                    {
                        WorldSnapshot snapshot = SessionPayloadCodec.Deserialize<WorldSnapshot>(packet.JsonData);
                        ApplySnapshot(snapshot);
                    }
                    else if (packet.Type == "action_incoming")
                    {
                        ActionRequest request = SessionPayloadCodec.Deserialize<ActionRequest>(packet.JsonData);
                        incomingActions.Add(request);
                        Log.Message("[Frontiers] Nouvelle demande " + request.Kind + " de " + packet.PlayerName + ".");
                    }
                    else if (packet.Type == "action_result")
                    {
                        ActionResult result = SessionPayloadCodec.Deserialize<ActionResult>(packet.JsonData);
                        if (!result.Accepted) RollbackLocalTrade(result.RequestId);
                        Log.Message("[Frontiers] Action " + result.RequestId + " : " + result.State);
                    }
                    else if (packet.Type == "caravan_trade_open")
                    {
                        OpenCaravanTradeDialog(SessionPayloadCodec.Deserialize<CaravanTradeInvitePayload>(packet.JsonData));
                    }
                    else if (packet.Type == "caravan_invite_refused")
                    {
                        Messages.Message(packet.Error ?? "Votre invitation de commerce a été refusée.", MessageTypeDefOf.RejectInput, false);
                    }
                    else if (packet.Type == "trade_deliver")
                    {
                        HandleTradeDelivery(packet.JsonData);
                    }
                    else if (packet.Type == "trade_finalize")
                    {
                        FinalizeLocalTrade(SessionPayloadCodec.Deserialize<TradeDeliveryAck>(packet.JsonData).RequestId);
                    }
                    else if (packet.Type == "trade_rollback")
                    {
                        RollbackLocalTrade(SessionPayloadCodec.Deserialize<TradeDeliveryAck>(packet.JsonData).RequestId);
                    }
                }
                catch (Exception ex) { Log.Warning("[Frontiers] Message hôte ignoré : " + ex.Message); }
            }
        }

        private void RefreshLocalColony()
        {
            if (string.IsNullOrEmpty(playerId)) return;
            ColonyPresence presence = colonies.Find(delegate(ColonyPresence item) { return item != null && item.PlayerId == playerId; });
            if (Find.CurrentMap != null)
            {
                if (presence == null) presence = new ColonyPresence();
                presence.PlayerId = playerId;
                presence.PlayerName = playerName;
                presence.ColonyName = Find.CurrentMap.Parent == null ? "Colonie" : Find.CurrentMap.Parent.Label;
                presence.Tile = Find.CurrentMap.Tile;
                presence.MapTileCount = worldTileCount;
                presence.WorldSeed = worldSeed;
                presence.WorldFingerprint = worldFingerprint;
                presence.FreeColonists = Find.CurrentMap.mapPawns.FreeColonistsCount;
            }
            if (presence == null) return;
            presence.LastSeenUtcTicks = DateTime.UtcNow.Ticks;
            presence.Caravans = BuildLocalCaravanPresence();
            UpsertColony(presence);
        }

        private void SendClientPresence()
        {
            if (client == null || !connected || string.IsNullOrEmpty(playerId)) return;
            ColonyPresence presence = colonies.Find(delegate(ColonyPresence item) { return item != null && item.PlayerId == playerId; });
            if (Find.CurrentMap != null)
            {
                if (presence == null) presence = new ColonyPresence();
                presence.PlayerId = playerId; presence.PlayerName = playerName;
                presence.ColonyName = Find.CurrentMap.Parent == null ? "Colonie" : Find.CurrentMap.Parent.Label;
                presence.Tile = Find.CurrentMap.Tile; presence.MapTileCount = worldTileCount;
                presence.WorldSeed = worldSeed; presence.WorldFingerprint = worldFingerprint;
                presence.FreeColonists = Find.CurrentMap.mapPawns.FreeColonistsCount;
            }
            if (presence == null) return;
            presence.LastSeenUtcTicks = DateTime.UtcNow.Ticks;
            presence.Caravans = BuildLocalCaravanPresence();
            UpsertColony(presence);
            SendClientMessage(new ProtocolMessage
            {
                Version = ProtocolCodec.CurrentVersion, Type = "colony_presence",
                MessageId = Guid.NewGuid().ToString("N"),
                JsonData = SessionPayloadCodec.Serialize(presence)
            });
        }

        private void PublishSnapshot()
        {
            if (!isHost || registry == null) return;
            WorldSnapshot snapshot = new WorldSnapshot
            {
                SessionId = sessionId, WorldSeed = worldSeed,
                TileCount = worldTileCount, WorldFingerprint = worldFingerprint, Revision = ++snapshotRevision
            };
            snapshot.Colonies.AddRange(colonies);
            for (int i = 0; i < colonies.Count; i++)
                if (colonies[i] != null && colonies[i].Caravans != null)
                    snapshot.Caravans.AddRange(colonies[i].Caravans);
            remoteCaravans.Clear();
            remoteCaravans.AddRange(snapshot.Caravans);
            ProcessArrivedCaravanInvitations(snapshot.Caravans);
            SyncRemoteCaravanMarkers();
            ProtocolMessage packet = new ProtocolMessage
            {
                Version = ProtocolCodec.CurrentVersion, Type = "world_snapshot",
                MessageId = Guid.NewGuid().ToString("N"),
                JsonData = SessionPayloadCodec.Serialize(snapshot)
            };
            SendHostBroadcast(packet);
        }

        private void ApplySnapshot(WorldSnapshot snapshot)
        {
            if (snapshot == null || snapshot.SessionId != sessionId) return;
            if (snapshot.WorldSeed != worldSeed || snapshot.TileCount != worldTileCount || snapshot.WorldFingerprint != worldFingerprint)
            {
                worldCompatible = false;
                Log.Warning("[Frontiers] Le monde, le scénario, les DLC ou les mods locaux ne correspondent pas à l'hôte. Les colonies distantes ne seront pas appliquées.");
                return;
            }
            worldCompatible = true;
            colonies.Clear();
            if (snapshot.Colonies != null) colonies.AddRange(snapshot.Colonies);
            remoteCaravans.Clear();
            if (snapshot.Caravans != null) remoteCaravans.AddRange(snapshot.Caravans);
            SyncWorldMarkers();
            SyncRemoteCaravanMarkers();
        }

        private void SyncWorldMarkers()
        {
            if (Find.World == null || Find.WorldObjects == null || Find.FactionManager == null || string.IsNullOrEmpty(playerId)) return;

            for (int i = 0; i < colonies.Count; i++)
            {
                ColonyPresence presence = colonies[i];
                if (presence == null || string.IsNullOrEmpty(presence.PlayerId) ||
                    presence.PlayerId == playerId || presence.Tile < 0 || presence.Tile >= Find.WorldGrid.TilesCount)
                    continue;

                RemotePlayerRecord record = remotePlayers.Find(delegate(RemotePlayerRecord item) { return item.PlayerId == presence.PlayerId; });
                if (record == null)
                {
                    record = new RemotePlayerRecord { PlayerId = presence.PlayerId };
                    remotePlayers.Add(record);
                }

                if (record.Faction == null || !Find.FactionManager.AllFactionsListForReading.Contains(record.Faction))
                    CreateRemoteFaction(record, presence);

                Settlement settlement = record.Settlement;
                if (settlement == null || !settlement.Spawned)
                {
                    Settlement occupyingSettlement = Find.WorldObjects.SettlementAt(presence.Tile);
                    if (occupyingSettlement != null && occupyingSettlement.Faction == record.Faction)
                    {
                        settlement = occupyingSettlement;
                    }
                    else if (occupyingSettlement != null)
                    {
                        Log.Warning("[Frontiers] Impossible de matérialiser " + presence.ColonyName +
                            " : la tuile " + presence.Tile + " est déjà occupée par " + occupyingSettlement.Label + ".");
                        continue;
                    }
                    else
                    {
                        WorldObjectDef settlementDef = Find.WorldGrid.Surface.Def.SettlementWorldObjectDef;
                        WorldObject worldObject = WorldObjectMaker.MakeWorldObject(settlementDef);
                        settlement = worldObject as Settlement;
                        if (settlement == null)
                        {
                            Log.Error("[Frontiers] La définition de colonie native ne crée pas un Settlement.");
                            continue;
                        }
                        settlement.SetFaction(record.Faction);
                        settlement.Tile = presence.Tile;
                        settlement.Name = string.IsNullOrEmpty(presence.ColonyName) ? "Colonie de " + presence.PlayerName : presence.ColonyName;
                        Find.WorldObjects.Add(settlement);
                    }
                    record.Settlement = settlement;
                }
                else if (settlement.Tile != presence.Tile)
                {
                    Settlement occupyingSettlement = Find.WorldObjects.SettlementAt(presence.Tile);
                    if (occupyingSettlement == null || occupyingSettlement == settlement)
                        settlement.Tile = presence.Tile;
                    else
                        Log.Warning("[Frontiers] Déplacement de la colonie distante refusé : la nouvelle tuile est occupée.");
                }

                record.PlayerName = presence.PlayerName;
                if (record.Settlement != null)
                {
                    record.Settlement.SetFaction(record.Faction);
                    record.Settlement.Name = string.IsNullOrEmpty(presence.ColonyName) ? "Colonie de " + presence.PlayerName : presence.ColonyName;
                }
            }

            // Remove legacy marker objects from saves created by the previous prototype.
            List<RemoteColonyMarker> legacyMarkers = new List<RemoteColonyMarker>();
            foreach (WorldObject worldObject in Find.WorldObjects.AllWorldObjects)
            {
                RemoteColonyMarker marker = worldObject as RemoteColonyMarker;
                if (marker != null) legacyMarkers.Add(marker);
            }
            for (int i = 0; i < legacyMarkers.Count; i++)
                if (legacyMarkers[i].Spawned) Find.WorldObjects.Remove(legacyMarkers[i]);

            // Remove only the world settlement when a peer disappears. Keep its faction identity
            // in the save so the same player can reconnect without creating a duplicate faction.
            for (int i = remotePlayers.Count - 1; i >= 0; i--)
            {
                RemotePlayerRecord record = remotePlayers[i];
                bool stillPresent = colonies.Exists(delegate(ColonyPresence item)
                {
                    return item != null && item.PlayerId == record.PlayerId && item.PlayerId != playerId;
                });
                if (!stillPresent && record.Settlement != null)
                {
                    if (record.Settlement.Spawned) Find.WorldObjects.Remove(record.Settlement);
                    record.Settlement = null;
                }
            }
        }

        private void CreateRemoteFaction(RemotePlayerRecord record, ColonyPresence presence)
        {
            FactionDef factionDef = DefDatabase<FactionDef>.GetNamed("Frontiers_PlayerFaction");
            Faction faction = FactionGenerator.NewGeneratedFaction(
                new FactionGeneratorParms(factionDef, default(IdeoGenerationParms), true));
            // Generate hidden to prevent vanilla from creating a random extra settlement.
            // It is made visible and given its leader before being registered in the world.
            faction.hidden = false;
            faction.Name = string.IsNullOrEmpty(presence.PlayerName) ? "Frontiers " + presence.PlayerId : presence.PlayerName;
            Find.FactionManager.Add(faction);
            faction.TryGenerateNewLeader();
            record.Faction = faction;
        }

        public void SendCaravanToColony(string caravanLoadId, string targetPlayerId)
        {
            if (!connected || !worldCompatible || string.IsNullOrEmpty(caravanLoadId) || string.IsNullOrEmpty(targetPlayerId))
                throw new InvalidOperationException("Session indisponible ou destination invalide.");
            ColonyPresence target = colonies.Find(delegate(ColonyPresence item) { return item != null && item.PlayerId == targetPlayerId; });
            if (target == null || target.Tile < 0 || target.Tile >= Find.WorldGrid.TilesCount)
                throw new InvalidOperationException("Destination absente de la carte du monde.");
            Caravan caravan = Find.WorldObjects.Caravans.Find(delegate(Caravan item) { return item != null && item.GetUniqueLoadID() == caravanLoadId; });
            if (caravan == null) throw new InvalidOperationException("Cette caravane n'existe plus sur votre carte du monde.");
            if (caravan.pather == null) throw new InvalidOperationException("La caravane ne possède pas de navigateur valide.");
            caravan.pather.StartPath(new PlanetTile(target.Tile), null, false, false);
            LocalCaravanRoute route = localCaravanRoutes.Find(delegate(LocalCaravanRoute item) { return item != null && item.CaravanLoadId == caravanLoadId; });
            if (route == null) { route = new LocalCaravanRoute { CaravanLoadId = caravanLoadId }; localCaravanRoutes.Add(route); }
            // A new explicit dispatch is a new visit, even when the same caravan returns to the same colony.
            route.RouteVisitId = Guid.NewGuid().ToString("N");
            route.TargetPlayerId = targetPlayerId; route.TargetTile = target.Tile; route.TargetColonyName = target.ColonyName;
            route.Arrived = caravan.Tile == new PlanetTile(target.Tile);
            Log.Message("[Frontiers] La caravane " + caravan.Label + " part vers " + target.ColonyName + ".");
            RefreshLocalColony();
            if (isHost) PublishSnapshot(); else SendClientPresence();
        }


        private List<TradeItemStack> BuildCaravanCargo(Caravan caravan)
        {
            List<TradeItemStack> cargo = new List<TradeItemStack>();
            if (caravan == null) return cargo;
            foreach (Thing thing in CaravanInventoryUtility.AllInventoryItems(caravan))
            {
                if (cargo.Count >= 64) break;
                if (thing == null || thing.def == null || thing.def.category != ThingCategory.Item || !HasOnlySerializableComps(thing)) continue;
                cargo.Add(CaptureTradeItem(thing));
            }
            return cargo;
        }

        private List<string> BuildCaravanPawnLabels(Caravan caravan)
        {
            List<string> labels = new List<string>();
            if (caravan == null || caravan.PawnsListForReading == null) return labels;
            for (int i = 0; i < caravan.PawnsListForReading.Count && i < 128; i++)
            {
                Pawn pawn = caravan.PawnsListForReading[i];
                if (pawn != null) labels.Add(pawn.LabelShort + (pawn.RaceProps.Animal ? " (animal)" : ""));
            }
            return labels;
        }

        private void ProcessArrivedCaravanInvitations(IList<FrontiersCaravanPresence> caravans)
        {
            if (!isHost || registry == null || caravans == null || sessionPaused) return;
            for (int i = 0; i < caravans.Count; i++)
            {
                FrontiersCaravanPresence caravan = caravans[i];
                if (caravan == null || !caravan.Arrived || caravan.Moving || string.IsNullOrEmpty(caravan.RouteId) || string.IsNullOrEmpty(caravan.TargetPlayerId) || sentCaravanInvitations.Contains(caravan.RouteId)) continue;
                ColonyPresence target = colonies.Find(delegate(ColonyPresence item) { return item != null && item.PlayerId == caravan.TargetPlayerId; });
                if (target == null || caravan.Tile != target.Tile || caravan.OwnerPlayerId == target.PlayerId) continue;
                int targetPeer;
                if (!registry.TryGetPeerId(target.PlayerId, out targetPeer) && target.PlayerId != playerId) continue;
                ActionRequest invite = new ActionRequest { RequestId = Guid.NewGuid().ToString("N"), Kind = "caravan_invite", TargetPlayerId = target.PlayerId, Payload = SessionPayloadCodec.Serialize(caravan) };
                ActionResult accepted = actions.Submit(caravan.OwnerPlayerId, invite, knownPlayers);
                if (!accepted.Accepted) { Log.Warning("[Frontiers] Invitation de caravane refusée par l'hôte : " + accepted.Reason); continue; }
                sentCaravanInvitations.Add(caravan.RouteId);
                if (target.PlayerId == playerId) incomingActions.Add(invite);
                else SendHostMessage(targetPeer, new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "action_incoming", MessageId = Guid.NewGuid().ToString("N"), PlayerName = caravan.OwnerName, JsonData = SessionPayloadCodec.Serialize(invite) });
                Log.Message("[Frontiers] Invitation de commerce envoyée à " + target.PlayerName + " pour la caravane " + caravan.CaravanLabel + ".");
            }
        }

        private void ShowPendingCaravanInvitation()
        {
            if (!connected || Current.Game != game) return;
            for (int i = 0; i < incomingActions.Count; i++)
            {
                ActionRequest request = incomingActions[i];
                if (request == null || request.Kind != "caravan_invite" || shownCaravanInvitationIds.Contains(request.RequestId)) continue;
                shownCaravanInvitationIds.Add(request.RequestId);
                Find.WindowStack.Add(new Dialog_FrontiersCaravanInvite(this, request));
                break;
            }
        }


        private void NotifyCaravanInvitationRefused(ActionRequest invite, string ownerId)
        {
            if (ownerId == playerId)
                Messages.Message("Votre invitation de visite de caravane a été refusée.", MessageTypeDefOf.RejectInput, false);
            int ownerPeer;
            if (registry != null && registry.TryGetPeerId(ownerId, out ownerPeer))
                SendHostMessage(ownerPeer, new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "caravan_invite_refused", MessageId = Guid.NewGuid().ToString("N"), Error = "Votre invitation de visite de caravane a été refusée." });
        }

        private void OpenCaravanTradeForParticipants(ActionRequest invite, string ownerId, string targetId)
        {
            FrontiersCaravanPresence manifest = SessionPayloadCodec.Deserialize<FrontiersCaravanPresence>(invite.Payload);
            CaravanTradeInvitePayload payload = new CaravanTradeInvitePayload { RequestId = invite.RequestId, OwnerPlayerId = ownerId, TargetPlayerId = targetId, Manifest = manifest };
            ProtocolMessage packet = new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "caravan_trade_open", MessageId = Guid.NewGuid().ToString("N"), JsonData = SessionPayloadCodec.Serialize(payload) };
            if (ownerId == playerId || targetId == playerId) OpenCaravanTradeDialog(payload);
            int ownerPeer; if (registry != null && registry.TryGetPeerId(ownerId, out ownerPeer)) SendHostMessage(ownerPeer, packet);
            int targetPeer; if (registry != null && registry.TryGetPeerId(targetId, out targetPeer)) SendHostMessage(targetPeer, packet);
        }

        private void OpenCaravanTradeDialog(CaravanTradeInvitePayload payload)
        {
            if (payload == null || payload.Manifest == null) return;
            Find.WindowStack.Add(new Dialog_FrontiersCaravanTrade(this, payload));
        }

        public void RespondToCaravanInvitation(string requestId, bool accept) { RespondToAction(requestId, accept); }
        public void OpenTradeOfferForCaravan(string targetPlayerId, string itemSpecification) { RequestTrade(targetPlayerId, itemSpecification); }

        private void UpdateLocalCaravanRoutes()
        {
            if (!connected || Find.WorldObjects == null) return;
            for (int i = localCaravanRoutes.Count - 1; i >= 0; i--)
            {
                LocalCaravanRoute route = localCaravanRoutes[i];
                Caravan caravan = Find.WorldObjects.Caravans.Find(delegate(Caravan item) { return item != null && item.GetUniqueLoadID() == route.CaravanLoadId; });
                if (caravan == null) { localCaravanRoutes.RemoveAt(i); continue; }
                ColonyPresence target = colonies.Find(delegate(ColonyPresence item) { return item != null && item.PlayerId == route.TargetPlayerId; });
                if (target != null) { route.TargetTile = target.Tile; route.TargetColonyName = target.ColonyName; }
                bool arrived = target != null && caravan.Tile == new PlanetTile(target.Tile) && (caravan.pather == null || !caravan.pather.Moving);
                if (arrived && !route.Arrived) Log.Message("[Frontiers] La caravane " + caravan.Label + " est arrivée à " + route.TargetColonyName + ".");
                route.Arrived = arrived;
            }
        }

        private List<FrontiersCaravanPresence> BuildLocalCaravanPresence()
        {
            List<FrontiersCaravanPresence> result = new List<FrontiersCaravanPresence>();
            if (Find.WorldObjects == null) return result;
            for (int i = 0; i < localCaravanRoutes.Count; i++)
            {
                LocalCaravanRoute route = localCaravanRoutes[i];
                Caravan caravan = Find.WorldObjects.Caravans.Find(delegate(Caravan item) { return item != null && item.GetUniqueLoadID() == route.CaravanLoadId; });
                if (caravan == null) continue;
                result.Add(new FrontiersCaravanPresence { CaravanId = route.CaravanLoadId, OwnerPlayerId = playerId, OwnerName = playerName, CaravanLabel = caravan.Label, Tile = caravan.Tile, TargetTile = route.TargetTile, TargetPlayerId = route.TargetPlayerId, TargetColonyName = route.TargetColonyName, RouteVisitId = route.RouteVisitId, PawnCount = caravan.PawnsListForReading == null ? 0 : caravan.PawnsListForReading.Count, Moving = caravan.pather != null && caravan.pather.Moving, Arrived = route.Arrived, Cargo = BuildCaravanCargo(caravan), PawnLabels = BuildCaravanPawnLabels(caravan) });
            }
            return result;
        }

        private void SyncRemoteCaravanMarkers()
        {
            if (Find.WorldObjects == null || string.IsNullOrEmpty(playerId)) return;
            HashSet<string> wanted = new HashSet<string>();
            for (int i = 0; i < remoteCaravans.Count; i++)
            {
                FrontiersCaravanPresence presence = remoteCaravans[i];
                if (presence == null || presence.OwnerPlayerId == playerId || string.IsNullOrEmpty(presence.RouteId) || presence.Tile < 0 || presence.Tile >= Find.WorldGrid.TilesCount) continue;
                wanted.Add(presence.RouteId);
                RemoteCaravanMarker marker = null;
                foreach (WorldObject worldObject in Find.WorldObjects.AllWorldObjects)
                { RemoteCaravanMarker candidate = worldObject as RemoteCaravanMarker; if (candidate != null && candidate.RouteId == presence.RouteId) { marker = candidate; break; } }
                if (marker == null)
                {
                    WorldObjectDef def = DefDatabase<WorldObjectDef>.GetNamedSilentFail("Frontiers_RemoteCaravan");
                    if (def == null) { Log.Error("[Frontiers] Définition Frontiers_RemoteCaravan introuvable."); return; }
                    marker = WorldObjectMaker.MakeWorldObject(def) as RemoteCaravanMarker;
                    if (marker == null) continue;
                    Find.WorldObjects.Add(marker);
                }
                marker.RouteId = presence.RouteId; marker.OwnerPlayerId = presence.OwnerPlayerId; marker.OwnerName = presence.OwnerName; marker.CaravanLabel = presence.CaravanLabel; marker.TargetColonyName = presence.TargetColonyName; marker.PawnCount = presence.PawnCount; marker.Moving = presence.Moving; marker.Arrived = presence.Arrived; marker.Tile = presence.Tile;
            }
            List<RemoteCaravanMarker> stale = new List<RemoteCaravanMarker>();
            foreach (WorldObject worldObject in Find.WorldObjects.AllWorldObjects) { RemoteCaravanMarker marker = worldObject as RemoteCaravanMarker; if (marker != null && !wanted.Contains(marker.RouteId)) stale.Add(marker); }
            for (int i = 0; i < stale.Count; i++) Find.WorldObjects.Remove(stale[i]);
        }

        private void UpsertColony(ColonyPresence presence)
        {
            if (presence == null || string.IsNullOrEmpty(presence.PlayerId)) return;
            for (int i = 0; i < colonies.Count; i++)
                if (colonies[i].PlayerId == presence.PlayerId) { colonies[i] = presence; return; }
            colonies.Add(presence);
        }

        private void RemovePeerPresence(SessionPlayer player)
        {
            if (player == null) return;
            string id = player.PlayerId.ToString("N");
            colonies.RemoveAll(delegate(ColonyPresence item) { return item.PlayerId == id; });
            SyncWorldMarkers();
            // Keep this identity so its owner can reconnect to the same session.
            PublishSnapshot();
        }

        private SessionPlayer FindSessionPlayer(int peerId)
        {
            if (registry == null) return null;
            return registry.GetPlayerForPeer(peerId);
        }

        private bool IsRegisteredPeer(int peerId) { return registry != null && registry.GetPlayerForPeer(peerId) != null; }

        private void SaveRetainedPlayers()
        {
            if (registry == null) return;
            savedPlayers.Clear();
            IList<SessionPlayer> retained = registry.GetRetainedPlayers();
            for (int i = 0; i < retained.Count; i++)
                savedPlayers.Add(new SessionPlayerSaveData
                {
                    PlayerId = retained[i].PlayerId.ToString("N"),
                    PlayerName = retained[i].Name,
                    ReconnectToken = retained[i].ReconnectToken
                });
        }

        public void RequestGift(string targetPlayerId, string itemSpecification)
        {
            RequestItemTransfer(targetPlayerId, itemSpecification, "gift_offer");
        }

        public void RequestTrade(string targetPlayerId, string itemSpecification)
        {
            RequestItemTransfer(targetPlayerId, itemSpecification, "trade_offer");
        }

        private void RequestItemTransfer(string targetPlayerId, string itemSpecification, string actionKind)
        {
            if (!connected || !worldCompatible || string.IsNullOrEmpty(targetPlayerId))
                throw new InvalidOperationException("Session indisponible ou monde incompatible.");
            if (string.IsNullOrEmpty(itemSpecification))
                throw new ArgumentException("Indiquez les ressources à transférer sous la forme Steel:100;Silver:50.");

            Map sourceMap = Find.CurrentMap ?? (Find.Maps.Count > 0 ? Find.Maps[0] : null);
            TradeOfferPayload offer = ReserveTradeItems(itemSpecification);
            string requestId = Guid.NewGuid().ToString("N");
            LocalTradeEscrow escrow = new LocalTradeEscrow
            {
                RequestId = requestId,
                TargetPlayerId = targetPlayerId,
                SourceMapId = sourceMap == null ? -1 : sourceMap.uniqueID,
                Payload = SessionPayloadCodec.Serialize(offer)
            };
            localTradeEscrows.Add(escrow);

            try
            {
                SubmitActionRequest(new ActionRequest
                {
                    RequestId = requestId,
                    TargetPlayerId = targetPlayerId,
                    Kind = actionKind,
                    Payload = escrow.Payload
                });
            }
            catch
            {
                RollbackLocalTrade(requestId);
                throw;
            }
        }

        private TradeOfferPayload ReserveTradeItems(string specification)
        {
            Map map = Find.CurrentMap ?? (Find.Maps.Count > 0 ? Find.Maps[0] : null);
            if (map == null) throw new InvalidOperationException("Aucune carte de colonie chargée pour préparer un transfert.");
            TradeOfferPayload offer = new TradeOfferPayload();
            string[] entries = specification.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (entries.Length == 0 || entries.Length > 64)
                throw new ArgumentException("Un transfert doit contenir entre 1 et 64 types d'objets.");

            try
            {
                int totalRequested = 0;
                for (int i = 0; i < entries.Length; i++)
                {
                    string[] parts = entries[i].Split(':');
                    int requestedCount;
                    if (parts.Length != 2 || !int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedCount) ||
                        requestedCount < 1 || requestedCount > 10000)
                        throw new ArgumentException("Format invalide : utilisez DefName:quantité, par exemple Steel:100.");

                    string defName = parts[0].Trim();
                    ThingDef requestedDef = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                    if (requestedDef == null || requestedDef.category != ThingCategory.Item ||
                        requestedDef.defName == "MinifiedThing" || requestedDef.defName == "Corpse")
                        throw new ArgumentException("Objet invalide ou non transférable : " + defName);
                    totalRequested += requestedCount;
                    if (totalRequested > 10000)
                        throw new ArgumentException("Un transfert est limité à 10 000 objets au total.");

                    int remaining = requestedCount;
                    List<Thing> available = new List<Thing>(map.listerThings.AllThings);
                    for (int j = 0; j < available.Count && remaining > 0; j++)
                    {
                        Thing source = available[j];
                        if (source == null || !source.Spawned || source.def != requestedDef || source.stackCount <= 0)
                            continue;
                        if (source is MinifiedThing || source is Corpse)
                            throw new InvalidOperationException("Les objets encapsulés ou les cadavres ne peuvent pas être transférés.");
                        if (!HasOnlySerializableComps(source))
                            throw new InvalidOperationException("Cet objet possède des composants spéciaux non sérialisables par le transfert Frontiers : " + source.LabelShort);
                        int amount = Math.Min(remaining, source.stackCount);
                        Thing split = source.SplitOff(amount);
                        offer.Items.Add(CaptureTradeItem(split));
                        split.Destroy(DestroyMode.Vanish);
                        remaining -= amount;
                    }
                    if (remaining > 0)
                        throw new InvalidOperationException("Stock insuffisant pour " + defName + " (manque " + remaining + ").");
                }
            }
            catch
            {
                PlaceTradeItems(offer, out _, map.uniqueID);
                throw;
            }
            return offer;
        }

        private static bool HasOnlySerializableComps(Thing thing)
        {
            ThingWithComps withComps = thing as ThingWithComps;
            if (withComps == null || withComps.AllComps == null) return true;
            for (int i = 0; i < withComps.AllComps.Count; i++)
                if (!(withComps.AllComps[i] is CompQuality)) return false;
            return true;
        }

        private static TradeItemStack CaptureTradeItem(Thing thing)
        {
            CompQuality quality = thing.TryGetComp<CompQuality>();
            return new TradeItemStack
            {
                DefName = thing.def.defName,
                StuffDefName = thing.Stuff == null ? string.Empty : thing.Stuff.defName,
                Count = thing.stackCount,
                Quality = quality == null ? -1 : (int)quality.Quality,
                HitPoints = thing.def.useHitPoints ? thing.HitPoints : 0
            };
        }

        private bool ValidateTradeOffer(string payload, out string reason)
        {
            reason = null;
            try
            {
                TradeOfferPayload offer = SessionPayloadCodec.Deserialize<TradeOfferPayload>(payload);
                if (offer.Items == null || offer.Items.Count == 0 || offer.Items.Count > 64)
                {
                    reason = "Le transfert doit contenir entre 1 et 64 piles d'objets.";
                    return false;
                }
                int totalCount = 0;
                for (int i = 0; i < offer.Items.Count; i++)
                {
                    TradeItemStack item = offer.Items[i];
                    ThingDef def = item == null ? null : DefDatabase<ThingDef>.GetNamedSilentFail(item.DefName);
                    if (def == null || def.category != ThingCategory.Item || def.defName == "MinifiedThing" || def.defName == "Corpse" || item.Count < 1 || item.Count > 10000 ||
                        item.Quality < -1 || item.Quality > 6 || item.HitPoints < 0 ||
                        (def.MadeFromStuff && string.IsNullOrEmpty(item.StuffDefName)))
                    {
                        reason = "Le transfert contient un objet ou une quantité invalide.";
                        return false;
                    }
                    totalCount += item.Count;
                    if (totalCount > 10000)
                    {
                        reason = "Un transfert est limité à 10 000 objets au total.";
                        return false;
                    }
                    if (!string.IsNullOrEmpty(item.StuffDefName) && DefDatabase<ThingDef>.GetNamedSilentFail(item.StuffDefName) == null)
                    {
                        reason = "Le matériau d'un objet n'existe pas sur cet hôte.";
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                reason = "Offre de transfert illisible : " + ex.Message;
                return false;
            }
        }

        private bool PlaceTradeItems(TradeOfferPayload offer, out string reason, int preferredMapId = -1)
        {
            reason = null;
            Map map = null;
            if (preferredMapId >= 0)
                for (int i = 0; i < Find.Maps.Count; i++)
                    if (Find.Maps[i].uniqueID == preferredMapId) { map = Find.Maps[i]; break; }
            if (map == null) map = Find.CurrentMap;
            if (map == null && Find.Maps.Count > 0) map = Find.Maps[0];
            if (map == null)
            {
                reason = "Aucune carte locale n'est disponible pour déposer les objets.";
                return false;
            }

            List<Thing> created = new List<Thing>();
            List<Thing> placedResults = new List<Thing>();
            List<int> placedCounts = new List<int>();
            try
            {
                if (offer == null || offer.Items == null || offer.Items.Count == 0)
                    throw new InvalidOperationException("Le paquet d'objets est vide.");

                for (int i = 0; i < offer.Items.Count; i++)
                {
                    TradeItemStack stack = offer.Items[i];
                    ThingDef def = stack == null ? null : DefDatabase<ThingDef>.GetNamedSilentFail(stack.DefName);
                    if (def == null || def.category != ThingCategory.Item || def.defName == "MinifiedThing" || def.defName == "Corpse" || stack.Count < 1)
                        throw new InvalidOperationException("Définition d'objet inconnue ou quantité invalide.");

                    ThingDef stuff = string.IsNullOrEmpty(stack.StuffDefName) ? null : DefDatabase<ThingDef>.GetNamedSilentFail(stack.StuffDefName);
                    if (!string.IsNullOrEmpty(stack.StuffDefName) && stuff == null)
                        throw new InvalidOperationException("Matériau inconnu : " + stack.StuffDefName);
                    if (def.MadeFromStuff && stuff == null)
                        throw new InvalidOperationException("Le matériau de " + def.defName + " est requis.");

                    int remaining = stack.Count;
                    while (remaining > 0)
                    {
                        int amount = Math.Min(remaining, Math.Max(1, def.stackLimit));
                        Thing thing = ThingMaker.MakeThing(def, stuff);
                        if (!HasOnlySerializableComps(thing))
                        {
                            thing.Destroy(DestroyMode.Vanish);
                            throw new InvalidOperationException("Cet objet contient des composants spéciaux non pris en charge : " + def.defName);
                        }
                        thing.stackCount = amount;
                        if (thing.def.useHitPoints && stack.HitPoints > 0)
                            thing.HitPoints = Math.Min(stack.HitPoints, thing.MaxHitPoints);
                        CompQuality quality = thing.TryGetComp<CompQuality>();
                        if (quality != null && stack.Quality >= 0)
                            quality.SetQuality((QualityCategory)stack.Quality, ArtGenerationContext.Outsider);
                        created.Add(thing);
                        remaining -= amount;
                    }
                }

                for (int i = 0; i < created.Count; i++)
                {
                    int count = created[i].stackCount;
                    Thing placedThing;
                    if (!GenPlace.TryPlaceThing(created[i], map.Center, map, ThingPlaceMode.Near, out placedThing))
                        throw new InvalidOperationException("Impossible de placer tous les objets sur la carte.");
                    placedResults.Add(placedThing);
                    placedCounts.Add(count);
                }
                return true;
            }
            catch (Exception ex)
            {
                reason = ex.Message;
                for (int i = 0; i < created.Count; i++)
                {
                    Thing thing = created[i];
                    if (thing.Spawned)
                    {
                        thing.DeSpawn(DestroyMode.Vanish);
                        thing.Destroy(DestroyMode.Vanish);
                    }
                    else if (i < placedResults.Count && placedResults[i] != null && placedResults[i].Spawned)
                    {
                        Thing mergedPiece = placedResults[i].SplitOff(placedCounts[i]);
                        mergedPiece.Destroy(DestroyMode.Vanish);
                    }
                    else
                    {
                        thing.Destroy(DestroyMode.Vanish);
                    }
                }
                return false;
            }
        }

        private void HandleTradeDelivery(string payload)
        {
            try
            {
                TradeDeliveryPacket envelope = SessionPayloadCodec.Deserialize<TradeDeliveryPacket>(payload);
                string requestId = envelope.RequestId;
                bool success = completedInboundTradeIds.Contains(requestId);
                string reason = null;
                if (!success)
                {
                    TradeOfferPayload offer = SessionPayloadCodec.Deserialize<TradeOfferPayload>(envelope.Payload);
                    success = PlaceTradeItems(offer, out reason);
                    if (success) completedInboundTradeIds.Add(requestId);
                }
                SendClientMessage(new ProtocolMessage
                {
                    Version = ProtocolCodec.CurrentVersion,
                    Type = "trade_delivery_ack",
                    MessageId = Guid.NewGuid().ToString("N"),
                    JsonData = SessionPayloadCodec.Serialize(new TradeDeliveryAck { RequestId = requestId, Success = success, Reason = reason })
                });
            }
            catch (Exception ex)
            {
                Log.Warning("[Frontiers] Livraison du transfert impossible : " + ex.Message);
            }
        }

        private void BeginTradeTransfer(ActionRequest request, string actorId, string targetId)
        {
            string reason;
            if (!ValidateTradeOffer(request.Payload, out reason))
            {
                if (actorId == playerId) RollbackLocalTrade(request.RequestId);
                else SendTradeActorState(actorId, request.RequestId, false, reason);
                return;
            }

            TradeTransferRecord record = new TradeTransferRecord
            {
                RequestId = request.RequestId,
                ActorPlayerId = actorId,
                TargetPlayerId = targetId,
                Payload = request.Payload,
                State = "awaiting_delivery"
            };
            tradeTransfers.RemoveAll(delegate(TradeTransferRecord item) { return item.RequestId == record.RequestId; });
            tradeTransfers.Add(record);
            DeliverTradeToTarget(record);
        }

        private void DeliverTradeToTarget(TradeTransferRecord record)
        {
            if (record.TargetPlayerId == playerId)
            {
                TradeOfferPayload offer = SessionPayloadCodec.Deserialize<TradeOfferPayload>(record.Payload);
                string reason = null;
                bool success = completedInboundTradeIds.Contains(record.RequestId) || PlaceTradeItems(offer, out reason);
                if (success && !completedInboundTradeIds.Contains(record.RequestId)) completedInboundTradeIds.Add(record.RequestId);
                CompleteTradeTransfer(record, success, reason);
                return;
            }
            int targetPeer;
            if (registry != null && registry.TryGetPeerId(record.TargetPlayerId, out targetPeer))
                SendHostMessage(targetPeer, new ProtocolMessage
                {
                    Version = ProtocolCodec.CurrentVersion,
                    Type = "trade_deliver",
                    MessageId = Guid.NewGuid().ToString("N"),
                    JsonData = SessionPayloadCodec.Serialize(new TradeDeliveryPacket { RequestId = record.RequestId, Payload = record.Payload })
                });
        }

        private void CompleteTradeTransfer(TradeTransferRecord record, bool success, string reason)
        {
            record.State = success ? "completed" : "rolled_back";
            if (record.ActorPlayerId == playerId)
            {
                if (success) FinalizeLocalTrade(record.RequestId);
                else RollbackLocalTrade(record.RequestId);
            }
            else
                SendTradeActorState(record.ActorPlayerId, record.RequestId, success, reason);
        }

        private void SendTradeActorState(string actorId, string requestId, bool success, string reason)
        {
            int actorPeer;
            if (registry != null && registry.TryGetPeerId(actorId, out actorPeer))
                SendHostMessage(actorPeer, new ProtocolMessage
                {
                    Version = ProtocolCodec.CurrentVersion,
                    Type = success ? "trade_finalize" : "trade_rollback",
                    MessageId = Guid.NewGuid().ToString("N"),
                    JsonData = SessionPayloadCodec.Serialize(new TradeDeliveryAck { RequestId = requestId, Success = success, Reason = reason })
                });
        }

        private void RedeliverTradeTransfersTo(string connectedPlayerId)
        {
            for (int i = 0; i < tradeTransfers.Count; i++)
            {
                TradeTransferRecord record = tradeTransfers[i];
                if (record.TargetPlayerId == connectedPlayerId && record.State == "awaiting_delivery")
                    DeliverTradeToTarget(record);
                else if (record.ActorPlayerId == connectedPlayerId && record.State == "completed")
                    SendTradeActorState(record.ActorPlayerId, record.RequestId, true, null);
                else if (record.ActorPlayerId == connectedPlayerId && record.State == "rolled_back")
                    SendTradeActorState(record.ActorPlayerId, record.RequestId, false, "Le transfert a été annulé et les objets doivent être restitués.");
            }
        }

        private void FinalizeLocalTrade(string requestId)
        {
            localTradeEscrows.RemoveAll(delegate(LocalTradeEscrow item) { return item.RequestId == requestId; });
        }

        private void RollbackLocalTrade(string requestId)
        {
            LocalTradeEscrow escrow = localTradeEscrows.Find(delegate(LocalTradeEscrow item) { return item.RequestId == requestId; });
            if (escrow == null) return;
            try
            {
                TradeOfferPayload offer = SessionPayloadCodec.Deserialize<TradeOfferPayload>(escrow.Payload);
                string reason;
                if (PlaceTradeItems(offer, out reason, escrow.SourceMapId))
                    localTradeEscrows.Remove(escrow);
                else
                    Log.Error("[Frontiers] Escrow " + requestId + " conservé : " + reason);
            }
            catch (Exception ex) { Log.Error("[Frontiers] Restauration de l'escrow impossible : " + ex.Message); }
        }

        public void RequestAction(string targetPlayerId, string kind, string payload)
        {
            if (kind == "trade_offer" || kind == "gift_offer")
                throw new InvalidOperationException("Utilisez le transfert de ressources Frontiers pour réserver et sécuriser les objets.");
            SubmitActionRequest(new ActionRequest
            {
                RequestId = Guid.NewGuid().ToString("N"),
                TargetPlayerId = targetPlayerId,
                Kind = kind,
                Payload = payload
            });
        }

        private void SubmitActionRequest(ActionRequest request)
        {
            if (!connected || !worldCompatible || request == null || string.IsNullOrEmpty(request.TargetPlayerId))
                throw new InvalidOperationException("Session indisponible ou monde incompatible.");
            if ((request.Kind == "trade_offer" || request.Kind == "gift_offer"))
            {
                string reason;
                if (!ValidateTradeOffer(request.Payload, out reason))
                    throw new InvalidOperationException(reason);
            }
            if (isHost)
            {
                ActionResult result = actions.Submit(playerId, request, knownPlayers);
                if (!result.Accepted) throw new InvalidOperationException(result.Reason);
                int targetPeer;
                if (!registry.TryGetPeerId(request.TargetPlayerId, out targetPeer))
                    throw new InvalidOperationException("Le joueur cible n'est pas connecté.");
                SendHostMessage(targetPeer, new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "action_incoming", MessageId = Guid.NewGuid().ToString("N"), PlayerName = playerName, JsonData = SessionPayloadCodec.Serialize(request) });
                return;
            }
            SendClientMessage(new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "action_request", MessageId = Guid.NewGuid().ToString("N"), JsonData = SessionPayloadCodec.Serialize(request) });
        }

        public void RespondToAction(string requestId, bool accept)
        {
            ActionRequest response = new ActionRequest { RequestId = requestId, IsResponse = true, Accept = accept };
            if (isHost)
            {
                string actorId;
                string targetId;
                ActionRequest originalRequest;
                actions.TryGetPendingRequest(requestId, out originalRequest);
                actions.TryGetParticipants(requestId, out actorId, out targetId);
                ActionResult result = actions.Respond(requestId, playerId, accept);
                int actorPeer;
                if (!string.IsNullOrEmpty(actorId) && registry.TryGetPeerId(actorId, out actorPeer))
                    SendHostMessage(actorPeer, new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "action_result", MessageId = Guid.NewGuid().ToString("N"), JsonData = SessionPayloadCodec.Serialize(result) });
                Log.Message("[Frontiers] Réponse locale : " + result.State);
                incomingActions.RemoveAll(delegate(ActionRequest item) { return item.RequestId == requestId; });
                if (originalRequest != null && originalRequest.Kind == "caravan_invite" && result.Accepted)
                    OpenCaravanTradeForParticipants(originalRequest, actorId, targetId);
                else if (originalRequest != null && (originalRequest.Kind == "trade_offer" || originalRequest.Kind == "gift_offer") && result.Accepted)
                    BeginTradeTransfer(originalRequest, actorId, targetId);
                else if (originalRequest != null && originalRequest.Kind == "caravan_invite" && !result.Accepted)
                    NotifyCaravanInvitationRefused(originalRequest, actorId);
                else if (originalRequest != null && (originalRequest.Kind == "trade_offer" || originalRequest.Kind == "gift_offer") && actorId == playerId)
                    RollbackLocalTrade(requestId);
                return;
            }
            SendClientMessage(new ProtocolMessage { Version = ProtocolCodec.CurrentVersion, Type = "action_request", MessageId = Guid.NewGuid().ToString("N"), JsonData = SessionPayloadCodec.Serialize(response) });
            incomingActions.RemoveAll(delegate(ActionRequest item) { return item.RequestId == requestId; });
        }

        private void SendHostMessage(int peerId, ProtocolMessage packet)
        {
            if (host == null || packet == null) return;
            Task.Run(async delegate
            {
                try { await host.SendToAsync(peerId, ProtocolCodec.Serialize(packet), lifetime.Token).ConfigureAwait(false); }
                catch (Exception ex) { Log.Warning("[Frontiers] Envoi au client impossible : " + ex.Message); }
            });
        }

        private void SendHostBroadcast(ProtocolMessage packet)
        {
            if (host == null || packet == null) return;
            Task.Run(async delegate
            {
                try { await host.BroadcastAsync(ProtocolCodec.Serialize(packet), lifetime.Token).ConfigureAwait(false); }
                catch (Exception ex) { Log.Warning("[Frontiers] Diffusion LAN impossible : " + ex.Message); }
            });
        }

        private void SendClientMessage(ProtocolMessage packet)
        {
            if (client == null || packet == null) return;
            LanClient current = client;
            Task.Run(async delegate
            {
                try { await current.SendAsync(ProtocolCodec.Serialize(packet), lifetime.Token).ConfigureAwait(false); }
                catch (Exception ex) { Log.Warning("[Frontiers] Envoi hôte impossible : " + ex.Message); }
            });
        }

        public override void ExposeData()
        {
            base.ExposeData();
            actions.ExposeData();
            Scribe_Values.Look(ref sessionId, "frontiersSessionId");
            Scribe_Values.Look(ref playerId, "frontiersPlayerId");
            Scribe_Values.Look(ref reconnectToken, "frontiersReconnectToken");
            Scribe_Values.Look(ref playerName, "frontiersPlayerName", "Player");
            Scribe_Values.Look(ref worldSeed, "frontiersWorldSeed");
            Scribe_Values.Look(ref worldTileCount, "frontiersWorldTileCount");
            Scribe_Values.Look(ref worldFingerprint, "frontiersWorldFingerprint");
            Scribe_Values.Look(ref port, "frontiersPort", 27855);
            Scribe_Values.Look(ref hostAddress, "frontiersHostAddress", "127.0.0.1");
            Scribe_Values.Look(ref isHost, "frontiersWasHost", false);
            Scribe_Values.Look(ref sessionPaused, "frontiersSessionPaused", false);
            Scribe_Values.Look(ref disconnectedPlayerName, "frontiersDisconnectedPlayerName");
            Scribe_Values.Look(ref pauseDeadlineUtcTicks, "frontiersPauseDeadlineUtcTicks", 0L);
            Scribe_Values.Look(ref worldCompatible, "frontiersWorldCompatible", true);
            Scribe_Collections.Look(ref savedPlayers, "frontiersSavedPlayers", LookMode.Deep);
            Scribe_Collections.Look(ref colonies, "frontiersColonies", LookMode.Deep);
            Scribe_Collections.Look(ref remoteCaravans, "frontiersRemoteCaravans", LookMode.Deep);
            Scribe_Collections.Look(ref localCaravanRoutes, "frontiersLocalCaravanRoutes", LookMode.Deep);
            Scribe_Collections.Look(ref sentCaravanInvitations, "frontiersSentCaravanInvitations", LookMode.Value);
            Scribe_Collections.Look(ref remotePlayers, "frontiersRemotePlayers", LookMode.Deep);
            Scribe_Collections.Look(ref localTradeEscrows, "frontiersLocalTradeEscrows", LookMode.Deep);
            Scribe_Collections.Look(ref tradeTransfers, "frontiersTradeTransfers", LookMode.Deep);
            Scribe_Collections.Look(ref completedInboundTradeIds, "frontiersCompletedInboundTrades", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (colonies == null) colonies = new List<ColonyPresence>();
                if (remoteCaravans == null) remoteCaravans = new List<FrontiersCaravanPresence>();
                if (localCaravanRoutes == null) localCaravanRoutes = new List<LocalCaravanRoute>();
                if (sentCaravanInvitations == null) sentCaravanInvitations = new List<string>();
                if (remotePlayers == null) remotePlayers = new List<RemotePlayerRecord>();
                if (localTradeEscrows == null) localTradeEscrows = new List<LocalTradeEscrow>();
                if (tradeTransfers == null) tradeTransfers = new List<TradeTransferRecord>();
                if (completedInboundTradeIds == null) completedInboundTradeIds = new List<string>();
                if (savedPlayers == null) savedPlayers = new List<SessionPlayerSaveData>();
                knownPlayers.Clear();
                incomingActions.Clear();
                if (isHost && !string.IsNullOrEmpty(playerId))
                {
                    knownPlayers.Add(playerId);
                    for (int i = 0; i < savedPlayers.Count; i++) knownPlayers.Add(savedPlayers[i].PlayerId);
                    IList<ActionRequest> pendingForHost = actions.GetPendingForTarget(playerId);
                    for (int i = 0; i < pendingForHost.Count; i++) incomingActions.Add(pendingForHost[i]);
                }
            }
            // Socket objects are intentionally never serialized. A loaded save must reconnect explicitly.
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                connected = false;
                connecting = false;
                pauseDialogOpen = false;
                waitingForReconnect = false;
                endSessionPending = false;
            }
        }

        private static string NormalizeName(string value)
        {
            string result = (value ?? string.Empty).Trim();
            if (result.Length == 0 || result.Length > ProtocolCodec.MaxPlayerNameLength)
                throw new ArgumentException("Le nom doit contenir de 1 à 24 caractères.");
            return result;
        }
    }
}