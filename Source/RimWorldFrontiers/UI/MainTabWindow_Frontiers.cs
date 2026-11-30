using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using RimWorldFrontiers.Networking;
using RimWorld.Planet;
using RimWorld;
using RimWorldFrontiers.Sessions;
using UnityEngine;
using Verse;

namespace RimWorldFrontiers.UI
{
    public sealed class MainTabWindow_Frontiers : MainTabWindow
    {
        private string playerName = "Player";
        private string hostAddress = "127.0.0.1";
        private string portText = "27855";
        private string status = "Déconnecté";
        private string actionDetails = string.Empty;
        private bool initialized;

        public override Vector2 RequestedTabSize { get { return new Vector2(560f, 520f); } }

        public override void DoWindowContents(Rect inRect)
        {
            FrontiersGameComponent session = Current.Game == null ? null : Current.Game.GetComponent<FrontiersGameComponent>();
            if (session == null)
            {
                Widgets.Label(new Rect(0f, 0f, inRect.width, 40f), "RimWorld Frontiers : aucune partie chargée.");
                return;
            }
            if (!initialized)
            {
                playerName = session.PlayerName;
                hostAddress = session.HostAddress;
                portText = session.Port.ToString();
                initialized = true;
            }

            float y = 0f;
            Widgets.Label(new Rect(0f, y, inRect.width, 34f), "RIMWORLD FRONTIERS - MULTIJOUEUR LAN");
            y += 42f;
            Widgets.Label(new Rect(0f, y, 100f, 28f), "Nom joueur");
            playerName = Widgets.TextField(new Rect(110f, y, 250f, 28f), playerName);
            y += 36f;
            Widgets.Label(new Rect(0f, y, inRect.width, 28f), "Port :");
            portText = Widgets.TextField(new Rect(110f, y, 100f, 28f), portText);
            y += 42f;
            Widgets.Label(new Rect(0f, y, 110f, 28f), "Ressources (Steel:100;Silver:50)");
            actionDetails = Widgets.TextField(new Rect(110f, y, 390f, 28f), actionDetails);
            y += 34f;
            if (Widgets.ButtonText(new Rect(0f, y, 220f, 36f), "Héberger cette partie"))
            {
                try
                {
                    int port = ParsePort();
                    session.PlayerName = playerName;
                    session.StartHosting(port);
                    status = session.Status;
                }
                catch (Exception ex) { status = ex.Message; }
            }
            y += 46f;
            Widgets.Label(new Rect(0f, y, 100f, 28f), "Adresse hôte");
            hostAddress = Widgets.TextField(new Rect(110f, y, 250f, 28f), hostAddress);
            y += 36f;
            if (Widgets.ButtonText(new Rect(0f, y, 220f, 36f), "Rejoindre la partie"))
            {
                try
                {
                    session.PlayerName = playerName;
                    int port = ParsePort();
                    Task task = session.JoinHostAsync(hostAddress, port);
                    task.ContinueWith(delegate(Task t)
                    {
                        if (t.IsFaulted) Log.Warning("[Frontiers] Connexion LAN échouée : " + t.Exception.GetBaseException().Message);
                    });
                    status = "Connexion en cours...";
                }
                catch (Exception ex) { status = ex.Message; }
            }
            y += 46f;
            if (Widgets.ButtonText(new Rect(0f, y, 220f, 36f), "Se déconnecter"))
            {
                session.Disconnect();
                status = session.Status;
            }
            if (Widgets.ButtonText(new Rect(230f, y, 250f, 36f), "Oublier l'ancienne session"))
            {
                try { session.ForgetSavedSession(); status = "Identité de session réinitialisée."; }
                catch (Exception ex) { status = ex.Message; }
            }
            y += 46f;
            status = session.Status;
            Widgets.Label(new Rect(0f, y, inRect.width, 28f), "État : " + status + (session.IsWorldCompatible ? "" : " — MONDE INCOMPATIBLE"));
            y += 36f;
            Widgets.Label(new Rect(0f, y, inRect.width, 28f), "Colonies connues sur la session :");
            y += 30f;
            foreach (var colony in session.Colonies)
            {
                if (colony.PlayerId == null || colony.PlayerId == session.LocalPlayerId) continue;
                Widgets.Label(new Rect(12f, y, 250f, 24f),
                    colony.PlayerName + " — " + colony.ColonyName + " (tuile " + colony.Tile + ", " + colony.FreeColonists + " colons)");
                if (colony.PlayerId != null && Widgets.ButtonText(new Rect(270f, y, 110f, 24f), "Cadeau"))
                {
                    try { Find.WindowStack.Add(new Dialog_FrontiersGift(session, colony.PlayerId, colony.PlayerName)); }
                    catch (Exception ex) { status = ex.Message; }
                }
                if (Widgets.ButtonText(new Rect(385f, y, 110f, 24f), "Commerce"))
                {
                    status = "Le commerce négocié à deux côtés sera ajouté après les caravanes. Le bouton Cadeau permet déjà un transfert sécurisé.";
                }
                y += 26f;
                if (Widgets.ButtonText(new Rect(270f, y, 220f, 24f), "Envoyer une caravane"))
                {
                    try { Find.WindowStack.Add(new Dialog_FrontiersSendCaravan(session, colony.PlayerId, colony.PlayerName)); }
                    catch (Exception ex) { status = ex.Message; }
                }
                y += 28f;
                if (Widgets.ButtonText(new Rect(270f, y, 110f, 22f), "Diplomatie"))
                {
                    try { session.RequestAction(colony.PlayerId, "diplomacy", actionDetails); }
                    catch (Exception ex) { status = ex.Message; }
                }
                if (Widgets.ButtonText(new Rect(385f, y, 150f, 22f), "Transfert prisonnier"))
                {
                    try { session.RequestAction(colony.PlayerId, "prisoner_transfer", actionDetails); }
                    catch (Exception ex) { status = ex.Message; }
                }
                y += 26f;
                if (Widgets.ButtonText(new Rect(270f, y, 160f, 22f), "Demander de l'aide"))
                {
                    try { session.RequestAction(colony.PlayerId, "aid_request", string.IsNullOrWhiteSpace(actionDetails) ? "Demande de renforts" : actionDetails); }
                    catch (Exception ex) { status = ex.Message; }
                }
                y += 28f;
                if (y > inRect.height - 110f) break;
            }
            Widgets.Label(new Rect(0f, y, inRect.width, 24f), "Caravanes des autres joueurs :");
            y += 26f;
            foreach (FrontiersCaravanPresence caravan in session.RemoteCaravans)
            {
                string state = caravan.Arrived ? "ARRIVÉE" : (caravan.Moving ? "en route" : "à l'arrêt");
                Widgets.Label(new Rect(12f, y, inRect.width - 24f, 24f), caravan.CaravanLabel + " — " + caravan.OwnerName + " → " + caravan.TargetColonyName + " : " + state + " (" + caravan.PawnCount + " pions)");
                y += 24f;
                if (y > inRect.height - 60f) break;
            }
            Widgets.Label(new Rect(0f, y, inRect.width, 24f), "Demandes reçues :");
            y += 26f;
            List<ActionRequest> requests = new List<ActionRequest>(session.IncomingActions);
            foreach (ActionRequest request in requests)
            {
                Widgets.Label(new Rect(12f, y, 250f, 24f), (request.Kind == "gift_offer" ? "Cadeau reçu" : request.Kind) + " • " + (request.RequestId ?? string.Empty).Substring(0, Math.Min(8, (request.RequestId ?? string.Empty).Length)));
                if (Widgets.ButtonText(new Rect(270f, y, 90f, 24f), "Accepter"))
                    session.RespondToAction(request.RequestId, true);
                if (Widgets.ButtonText(new Rect(365f, y, 90f, 24f), "Refuser"))
                    session.RespondToAction(request.RequestId, false);
                y += 28f;
                if (y > inRect.height - 60f) break;
            }
            if (session.IsHost)
                Widgets.Label(new Rect(0f, inRect.height - 26f, inRect.width, 24f), "IP locale à communiquer aux autres joueurs • Port " + session.Port);
        }

        private int ParsePort()
        {
            int value;
            if (!int.TryParse(portText, out value) || value < 1 || value > 65535)
                throw new ArgumentException("Le port doit être compris entre 1 et 65535.");
            return value;
        }
    }
}