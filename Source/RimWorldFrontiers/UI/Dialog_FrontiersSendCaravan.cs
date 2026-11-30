using System;
using RimWorld;
using RimWorld.Planet;
using RimWorldFrontiers.Sessions;
using UnityEngine;
using Verse;

namespace RimWorldFrontiers.UI
{
    public sealed class Dialog_FrontiersSendCaravan : Window
    {
        private readonly FrontiersGameComponent session;
        private readonly string targetPlayerId;
        private readonly string targetPlayerName;

        public Dialog_FrontiersSendCaravan(FrontiersGameComponent session, string targetPlayerId, string targetPlayerName)
        {
            this.session = session;
            this.targetPlayerId = targetPlayerId;
            this.targetPlayerName = targetPlayerName;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = false;
            closeOnClickedOutside = true;
            closeOnAccept = false;
            closeOnCancel = true;
        }

        public override Vector2 InitialSize { get { return new Vector2(560f, 420f); } }

        public override void DoWindowContents(Rect inRect)
        {
            float y = 0f;
            Widgets.Label(new Rect(0f, y, inRect.width, 34f), "Envoyer une caravane vers " + targetPlayerName);
            y += 42f;
            Widgets.Label(new Rect(0f, y, inRect.width, 48f), "Sélectionnez une caravane vanilla déjà présente sur la carte du monde. RimWorld gère son itinéraire, sa vitesse, son inventaire et ses pions.");
            y += 58f;
            if (session.LocalCaravans.Count == 0)
                Widgets.Label(new Rect(0f, y, inRect.width, 28f), "Aucune caravane disponible. Formez d'abord une caravane avec l'interface vanilla.");
            else
            {
                foreach (Caravan caravan in session.LocalCaravans)
                {
                    if (caravan == null) continue;
                    Rect row = new Rect(0f, y, inRect.width, 54f);
                    Widgets.DrawMenuSection(row);
                    string details = caravan.Label + " — tuile " + caravan.Tile + " — " + (caravan.PawnsListForReading == null ? 0 : caravan.PawnsListForReading.Count) + " pions";
                    Widgets.Label(new Rect(10f, y + 4f, 330f, 44f), details);
                    if (Widgets.ButtonText(new Rect(inRect.width - 170f, y + 8f, 160f, 36f), "Définir destination"))
                    {
                        try
                        {
                            session.SendCaravanToColony(caravan.GetUniqueLoadID(), targetPlayerId);
                            Close();
                        }
                        catch (Exception ex) { Messages.Message(ex.Message, MessageTypeDefOf.RejectInput, false); }
                    }
                    y += 60f;
                    if (y > inRect.height - 70f) break;
                }
            }
            if (Widgets.ButtonText(new Rect(0f, inRect.height - 38f, 140f, 32f), "Fermer")) Close();
        }
    }
}