using System;
using RimWorld;
using RimWorldFrontiers.Sessions;
using UnityEngine;
using Verse;

namespace RimWorldFrontiers.UI
{
    public sealed class Dialog_FrontiersSessionPaused : Window
    {
        private readonly FrontiersGameComponent session;
        public Dialog_FrontiersSessionPaused(FrontiersGameComponent session)
        {
            this.session = session;
            forcePause = true;
            doCloseX = false;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            draggable = false;
            layer = WindowLayer.Dialog;
        }
        public override Vector2 InitialSize { get { return new Vector2(560f, 230f); } }
        public override void DoWindowContents(Rect rect)
        {
            if (session == null || !session.IsSessionPaused) { Close(false); return; }
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, rect.width, 36f), "SESSION FRONTIERS EN PAUSE");
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0f, 48f, rect.width, 48f),
                session.DisconnectedPlayerName + " s'est déconnecté. Le serveur attend la reconnexion de tous les joueurs.");
            Widgets.Label(new Rect(0f, 104f, rect.width, 28f),
                "Arrêt automatique dans : " + TimeSpan.FromSeconds(session.PauseRemainingSeconds).ToString(@"mm\:ss"));
            if (session.IsWaitingForReconnect)
                Widgets.Label(new Rect(0f, 136f, rect.width, 24f), "Vous attendez la reconnexion des autres joueurs.");
            if (Widgets.ButtonText(new Rect(0f, 168f, 250f, 42f),
                session.IsWaitingForReconnect ? "En attente..." : "Attendre la reconnexion"))
                session.SetWaitingForReconnect();
            if (Widgets.ButtonText(new Rect(270f, 168f, 250f, 42f), "Me déconnecter"))
            {
                session.LeaveDuringPause();
                Close(false);
            }
        }
    }
}