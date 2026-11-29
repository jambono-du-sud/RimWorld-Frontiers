using RimWorldFrontiers.Networking;
using RimWorldFrontiers.Sessions;
using UnityEngine;
using Verse;

namespace RimWorldFrontiers.UI
{
    public sealed class Dialog_FrontiersCaravanInvite : Window
    {
        private readonly FrontiersGameComponent session;
        private readonly ActionRequest request;
        private readonly FrontiersCaravanPresence manifest;

        public Dialog_FrontiersCaravanInvite(FrontiersGameComponent session, ActionRequest request)
        {
            this.session = session;
            this.request = request;
            manifest = SessionPayloadCodec.Deserialize<FrontiersCaravanPresence>(request.Payload);
            doCloseX = false;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            forcePause = false;
            closeOnAccept = false;
            closeOnCancel = false;
        }

        public override Vector2 InitialSize { get { return new Vector2(560f, 520f); } }

        public override void DoWindowContents(Rect inRect)
        {
            float y = 0f;
            Widgets.Label(new Rect(0f, y, inRect.width, 34f), "UNE CARAVANE DEMANDE À COMMERÇER");
            y += 38f;
            Widgets.Label(new Rect(0f, y, inRect.width, 44f),
                (manifest.OwnerName ?? "Un joueur") + " est arrivé avec " + (manifest.CaravanLabel ?? "une caravane") + " à votre colonie.");
            y += 50f;
            Widgets.Label(new Rect(0f, y, inRect.width, 24f), "Pions et animaux :");
            y += 25f;
            if (manifest.PawnLabels != null)
                for (int i = 0; i < manifest.PawnLabels.Count && i < 10; i++)
                {
                    Widgets.Label(new Rect(12f, y, inRect.width - 24f, 20f), "• " + manifest.PawnLabels[i]);
                    y += 20f;
                }
            y += 8f;
            Widgets.Label(new Rect(0f, y, inRect.width, 24f), "Marchandises transportées :");
            y += 25f;
            if (manifest.Cargo == null || manifest.Cargo.Count == 0)
                Widgets.Label(new Rect(12f, y, inRect.width - 24f, 22f), "Aucune marchandise répertoriée.");
            else
                for (int i = 0; i < manifest.Cargo.Count && i < 8; i++)
                {
                    TradeItemStack item = manifest.Cargo[i];
                    Widgets.Label(new Rect(12f, y, inRect.width - 24f, 20f), item.DefName + " × " + item.Count);
                    y += 20f;
                }
            y = inRect.height - 48f;
            if (Widgets.ButtonText(new Rect(0f, y, 250f, 38f), "Accepter l'invitation"))
            {
                session.RespondToCaravanInvitation(request.RequestId, true);
                Close();
            }
            if (Widgets.ButtonText(new Rect(270f, y, 250f, 38f), "Refuser la visite"))
            {
                session.RespondToCaravanInvitation(request.RequestId, false);
                Close();
            }
        }
    }
}