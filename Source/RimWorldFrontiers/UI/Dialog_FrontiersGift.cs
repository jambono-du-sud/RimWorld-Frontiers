using System;
using System.Collections.Generic;
using RimWorld;
using RimWorldFrontiers.Sessions;
using UnityEngine;
using Verse;

namespace RimWorldFrontiers.UI
{
    public sealed class Dialog_FrontiersGift : Window
    {
        private sealed class GiftSelection
        {
            public ThingDef Def;
            public int Available;
        }

        private readonly FrontiersGameComponent session;
        private readonly string targetPlayerId;
        private readonly string targetPlayerName;
        private readonly List<GiftSelection> selections = new List<GiftSelection>();
        private readonly Dictionary<string, int> selectedCounts = new Dictionary<string, int>();
        private Vector2 scrollPosition;
        private string message = string.Empty;

        public Dialog_FrontiersGift(FrontiersGameComponent session, string targetPlayerId, string targetPlayerName)
        {
            this.session = session;
            this.targetPlayerId = targetPlayerId;
            this.targetPlayerName = targetPlayerName;
            forcePause = true;
            doCloseX = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            draggable = true;
            layer = WindowLayer.Dialog;
            BuildInventoryList();
        }

        public override Vector2 InitialSize { get { return new Vector2(620f, 600f); } }

        private void BuildInventoryList()
        {
            Map map = Find.CurrentMap;
            if (map == null) return;
            Dictionary<string, GiftSelection> byDef = new Dictionary<string, GiftSelection>(StringComparer.Ordinal);
            List<Thing> things = map.listerThings.AllThings;
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing == null || !thing.Spawned || thing.def == null ||
                    thing.def.category != ThingCategory.Item || thing.stackCount <= 0 ||
                    thing is MinifiedThing || thing is Corpse ||
                    thing.def.defName == "MinifiedThing" || thing.def.defName == "Corpse")
                    continue;

                GiftSelection selection;
                if (!byDef.TryGetValue(thing.def.defName, out selection))
                {
                    selection = new GiftSelection { Def = thing.def, Available = 0 };
                    byDef.Add(thing.def.defName, selection);
                    selections.Add(selection);
                }
                selection.Available += thing.stackCount;
            }
            selections.Sort(delegate(GiftSelection a, GiftSelection b)
            {
                return string.Compare(a.Def.LabelCap, b.Def.LabelCap, StringComparison.CurrentCultureIgnoreCase);
            });
        }

        public override void DoWindowContents(Rect rect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, rect.width, 36f), "Envoyer un cadeau à " + targetPlayerName);
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0f, 42f, rect.width, 28f), "Sélectionne les objets à envoyer depuis ta colonie.");
            float totalSelected = 0f;
            foreach (KeyValuePair<string, int> pair in selectedCounts) totalSelected += pair.Value;
            Widgets.Label(new Rect(0f, 72f, rect.width, 24f), "Objets sélectionnés : " + totalSelected);

            Rect viewRect = new Rect(0f, 102f, rect.width, rect.height - 172f);
            float contentHeight = Math.Max(viewRect.height, selections.Count * 34f);
            Rect contentRect = new Rect(0f, 0f, viewRect.width - 18f, contentHeight);
            Widgets.BeginScrollView(viewRect, ref scrollPosition, contentRect);
            float y = 0f;
            for (int i = 0; i < selections.Count; i++)
            {
                GiftSelection entry = selections[i];
                int selected;
                selectedCounts.TryGetValue(entry.Def.defName, out selected);
                Widgets.Label(new Rect(4f, y + 3f, 300f, 26f), entry.Def.LabelCap + "  (" + entry.Available + ")");
                Widgets.Label(new Rect(310f, y + 3f, 70f, 26f), selected.ToString());
                if (Widgets.ButtonText(new Rect(386f, y, 42f, 28f), "-"))
                    selectedCounts[entry.Def.defName] = Math.Max(0, selected - 1);
                if (Widgets.ButtonText(new Rect(434f, y, 42f, 28f), "+"))
                    selectedCounts[entry.Def.defName] = Math.Min(entry.Available, selected + 1);
                if (Widgets.ButtonText(new Rect(482f, y, 64f, 28f), "Max"))
                    selectedCounts[entry.Def.defName] = entry.Available;
                y += 34f;
            }
            Widgets.EndScrollView();

            Widgets.Label(new Rect(0f, rect.height - 64f, rect.width - 180f, 28f), message);
            if (Widgets.ButtonText(new Rect(rect.width - 170f, rect.height - 48f, 170f, 42f), "Envoyer le cadeau"))
            {
                string specification = BuildSpecification();
                if (string.IsNullOrEmpty(specification))
                {
                    message = "Sélectionne au moins un objet.";
                    return;
                }
                try
                {
                    session.RequestGift(targetPlayerId, specification);
                    Close();
                }
                catch (Exception ex)
                {
                    message = ex.Message;
                }
            }
        }

        private string BuildSpecification()
        {
            List<string> entries = new List<string>();
            foreach (GiftSelection entry in selections)
            {
                int count;
                if (selectedCounts.TryGetValue(entry.Def.defName, out count) && count > 0)
                    entries.Add(entry.Def.defName + ":" + count);
            }
            return string.Join(";", entries.ToArray());
        }
    }
}