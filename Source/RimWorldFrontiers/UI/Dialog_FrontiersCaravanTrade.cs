using System;
using RimWorld;
using RimWorldFrontiers.Networking;
using RimWorldFrontiers.Sessions;
using UnityEngine;
using Verse;

namespace RimWorldFrontiers.UI
{
    public sealed class Dialog_FrontiersCaravanTrade : Window
    {
        private readonly FrontiersGameComponent session;
        private readonly CaravanTradeInvitePayload invite;
        private string itemSpecification = "Steel:100";

        public Dialog_FrontiersCaravanTrade(FrontiersGameComponent session, CaravanTradeInvitePayload invite)
        {
            this.session = session;
            this.invite = invite;
            doCloseX = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            forcePause = false;
            closeOnAccept = false;
        }

        public override Vector2 InitialSize { get { return new Vector2(620f, 560f); } }

        public override void DoWindowContents(Rect inRect)
        {
            FrontiersCaravanPresence caravan = invite.Manifest;
            string counterpartId = session.LocalPlayerId == invite.OwnerPlayerId ? invite.TargetPlayerId : invite.OwnerPlayerId;
            string counterpartName = session.LocalPlayerId == invite.OwnerPlayerId ? "la colonie visitée" : (caravan.OwnerName ?? "le visiteur");
            float y = 0f;
            Widgets.Label(new Rect(0f, y, inRect.width, 34f), "NÉGOCIATION FRONTIERS — " + (caravan.CaravanLabel ?? "Caravane"));
            y += 40f;
            Widgets.Label(new Rect(0f, y, inRect.width, 42f), "Invitation acceptée. Vous pouvez proposer un transfert de ressources à " + counterpartName + ".");
            y += 48f;
            Widgets.Label(new Rect(0f, y, inRect.width, 24f), "Composition de la caravane :");
            y += 26f;
            if (caravan.PawnLabels != null)
                for (int i = 0; i < caravan.PawnLabels.Count && i < 8; i++)
                {
                    Widgets.Label(new Rect(12f, y, inRect.width - 24f, 20f), "• " + caravan.PawnLabels[i]);
                    y += 20f;
                }
            y += 8f;
            Widgets.Label(new Rect(0f, y, inRect.width, 24f), "Inventaire déclaré à l'arrivée :");
            y += 26f;
            if (caravan.Cargo == null || caravan.Cargo.Count == 0)
                Widgets.Label(new Rect(12f, y, inRect.width - 24f, 20f), "Aucune marchandise répertoriée.");
            else
                for (int i = 0; i < caravan.Cargo.Count && i < 10; i++)
                {
                    TradeItemStack item = caravan.Cargo[i];
                    Widgets.Label(new Rect(12f, y, inRect.width - 24f, 20f), item.DefName + " × " + item.Count);
                    y += 20f;
                }
            y += 16f;
            Widgets.Label(new Rect(0f, y, inRect.width, 24f), "Proposer des ressources de ma colonie (DefName:quantité;DefName:quantité) :");
            y += 26f;
            itemSpecification = Widgets.TextField(new Rect(0f, y, inRect.width, 30f), itemSpecification);
            y += 40f;
            Widgets.Label(new Rect(0f, y, inRect.width, 56f),
                "Chaque proposition est réservée et doit être acceptée par l'autre joueur. Les objets refusés ou non livrables sont restitués. Les offres bilatérales avec prix, troc équilibré et double confirmation finale seront ajoutées dans le prochain jalon.");
            y += 62f;
            if (Widgets.ButtonText(new Rect(0f, y, 270f, 36f), "Envoyer une proposition"))
            {
                try
                {
                    session.OpenTradeOfferForCaravan(counterpartId, itemSpecification);
                    Messages.Message("Proposition envoyée. L'autre joueur doit l'accepter.", MessageTypeDefOf.NeutralEvent, false);
                }
                catch (Exception ex) { Messages.Message(ex.Message, MessageTypeDefOf.RejectInput, false); }
            }
            if (Widgets.ButtonText(new Rect(inRect.width - 130f, y, 130f, 36f), "Fermer")) Close();
        }
    }
}