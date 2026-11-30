using System.Collections.Generic;
using System.Text.RegularExpressions;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MassColonistsWithRename
{
    /// <summary>
    /// Dev-mode action (Debug actions menu → Pawns). The game discovers [DebugAction]
    /// methods by reflection, so no Harmony or XML is needed.
    /// </summary>
    public static class MassColonistsDebugActions
    {
        [DebugAction("Pawns", "Mass spawn colonists...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void SpawnBaselinerColonists()
        {
            Find.WindowStack.Add(new Dialog_SpawnColonists());
        }

        /// <summary>After the options are chosen, switch to a click-on-map tool like vanilla's spawn actions.</summary>
        public static void BeginPlacement(SpawnOptions options)
        {
            DebugTools.curTool = new DebugTool("MassColonists_ToolLabel".Translate(options.count), () =>
            {
                Map map = Find.CurrentMap;
                IntVec3 cell = UI.MouseCell();
                if (map == null || !cell.InBounds(map))
                    return;
                Spawn(options, cell, map);
                DebugTools.curTool = null;
            });
        }

        /// <summary>
        /// Highest N among player pawns nicknamed "{nick}N", so a later batch continues
        /// the sequence instead of producing duplicates.
        /// </summary>
        public static int HighestExistingNumber(string nick)
        {
            var pattern = new Regex("^" + Regex.Escape(nick) + "(\\d+)$");
            int highest = 0;
            foreach (Pawn p in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction)
            {
                if (!(p.Name is NameTriple n) || !n.NickSet)
                    continue;
                Match m = pattern.Match(n.Nick);
                if (m.Success && int.TryParse(m.Groups[1].Value, out int num) && num > highest)
                    highest = num;
            }
            return highest;
        }

        public static void Spawn(SpawnOptions options, IntVec3 center, Map map)
        {
            var spawned = new List<Pawn>();
            int failed = 0;
            // Widen the scatter radius as the group grows so they don't all stack on one cell.
            int radius = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(options.count)) + 2, 3, 30);
            // Recomputed at spawn time in case colonists changed since the dialog closed.
            int next = options.HasNick && options.numbered ? HighestExistingNumber(options.nick) + 1 : 0;

            for (int i = 0; i < options.count; i++)
            {
                if (!CellFinder.TryFindRandomCellNear(center, map, radius,
                        c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReach(center, c, PathEndMode.OnCell, TraverseMode.PassDoors),
                        out IntVec3 cell))
                {
                    cell = CellFinder.StandableCellNear(center, map, radius + 10);
                }

                if (!cell.IsValid)
                {
                    failed++;
                    continue;
                }

                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    PawnKindDefOf.Colonist,
                    Faction.OfPlayer,
                    PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true,
                    forcedXenotype: XenotypeDefOf.Baseliner));

                if (options.HasNick && pawn.Name is NameTriple name)
                {
                    string nick = options.numbered ? options.nick + next++ : options.nick;
                    pawn.Name = new NameTriple(name.First, nick, name.Last);
                }

                GenSpawn.Spawn(pawn, cell, map);
                ApplyPlayerSettings(pawn, options);
                spawned.Add(pawn);
            }

            if (spawned.Count > 0)
                Messages.Message("MassColonists_Spawned".Translate(spawned.Count), new LookTargets(spawned),
                    MessageTypeDefOf.PositiveEvent, historical: false);
            if (failed > 0)
                Messages.Message("MassColonists_NoRoom".Translate(failed), MessageTypeDefOf.RejectInput, historical: false);
        }

        /// <summary>
        /// Applied after spawning (playerSettings exists by then). Follows vanilla's rules: the
        /// self-tend toggle only exists for pawns who can doctor, and pawns incapable of violence
        /// can't be set to Attack.
        /// </summary>
        private static void ApplyPlayerSettings(Pawn pawn, SpawnOptions options)
        {
            Pawn_PlayerSettings settings = pawn.playerSettings;
            if (settings == null)
                return;

            if (options.selfTend && !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Doctor))
                settings.selfTend = true;

            if (options.hostilityResponse is HostilityResponseMode mode)
            {
                if (mode == HostilityResponseMode.Attack && pawn.WorkTagIsDisabled(WorkTags.Violent))
                    mode = HostilityResponseMode.Flee;
                settings.hostilityResponse = mode;
            }
        }
    }

    public class SpawnOptions
    {
        public int count = 5;
        public string nick = "";
        public bool numbered = true;
        public bool selfTend;
        public HostilityResponseMode? hostilityResponse; // null = leave the game's default

        public bool HasNick => !nick.NullOrEmpty();
    }

    public class Dialog_SpawnColonists : Window
    {
        private const int Max = 500;
        private const int MaxNickLength = 16; // same limit as vanilla Dialog_NamePawn
        private const string CountField = "MassColonists_CountField";
        private const float LabelWidth = 110f;
        private const float RowHeight = 30f;

        private static SpawnOptions last = new SpawnOptions(); // remembered between uses this session
        private int count = last.count;
        private string countBuffer;
        private string nick = last.nick;
        private bool numbered = last.numbered;
        private bool selfTend = last.selfTend;
        private HostilityResponseMode? hostilityResponse = last.hostilityResponse;
        private bool focused;
        private string previewNick;
        private int previewHighest;

        public Dialog_SpawnColonists()
        {
            forcePause = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;
            closeOnAccept = false; // handled in DoWindowContents so Enter confirms
        }

        public override Vector2 InitialSize => new Vector2(440f, 400f);

        private static string HostilityLabel(HostilityResponseMode? mode) =>
            mode is HostilityResponseMode m ? m.GetLabel() : "MassColonists_HostilityDefault".Translate().ToString();

        /// <summary>
        /// Room left for the base nickname once the number is appended, so the full nick stays within
        /// the vanilla limit. Reserves 4 digits (up to 9999) so later batches still fit.
        /// </summary>
        private int MaxBaseLength => numbered ? MaxNickLength - 4 : MaxNickLength;

        public override void DoWindowContents(Rect inRect)
        {
            bool enterPressed = Event.current.type == EventType.KeyDown &&
                                (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
            if (enterPressed)
                Event.current.Use();

            float y = inRect.y;

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, y, inRect.width, 35f), "MassColonists_DialogTitle".Translate());
            y += 38f;

            Text.Font = GameFont.Small;
            GUI.color = Color.gray;
            // Height measured so the hint wraps instead of being cut off (also covers longer translations).
            string hint = "MassColonists_DialogHint".Translate();
            float hintHeight = Text.CalcHeight(hint, inRect.width);
            Widgets.Label(new Rect(inRect.x, y, inRect.width, hintHeight), hint);
            GUI.color = Color.white;
            y += hintHeight + 6f;

            // Count
            RowLabel(inRect, y, "MassColonists_Count".Translate());
            GUI.SetNextControlName(CountField);
            Widgets.TextFieldNumeric(FieldRect(inRect, y), ref count, ref countBuffer, 1, Max);
            if (!focused)
            {
                GUI.FocusControl(CountField);
                focused = true;
            }
            y += RowHeight + 6f;

            // Nickname
            RowLabel(inRect, y, "MassColonists_Nickname".Translate());
            CharacterCardUtility.DoNameInputRect(FieldRect(inRect, y), ref nick, MaxBaseLength);
            if (nick.Length > MaxBaseLength)
                nick = nick.Substring(0, MaxBaseLength);
            y += RowHeight + 6f;

            // Numbering
            string trimmed = nick.Trim();
            bool hasNick = trimmed.Length > 0;
            Widgets.CheckboxLabeled(new Rect(inRect.x, y, inRect.width, 24f), "MassColonists_Numbered".Translate(),
                ref numbered, disabled: !hasNick, placeCheckboxNearText: true);
            y += 28f;

            // Preview
            GUI.color = Color.gray;
            Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), Preview(trimmed));
            GUI.color = Color.white;
            y += 34f;

            // Fight / flee
            RowLabel(inRect, y, "MassColonists_Hostility".Translate());
            if (Widgets.ButtonText(FieldRect(inRect, y), HostilityLabel(hostilityResponse)))
            {
                var menu = new List<FloatMenuOption>
                {
                    new FloatMenuOption(HostilityLabel(null), () => hostilityResponse = null),
                };
                foreach (HostilityResponseMode mode in new[] { HostilityResponseMode.Attack, HostilityResponseMode.Flee, HostilityResponseMode.Ignore })
                    menu.Add(new FloatMenuOption(HostilityLabel(mode), () => hostilityResponse = mode));
                Find.WindowStack.Add(new FloatMenu(menu));
            }
            y += RowHeight + 6f;

            // Self-tend
            Widgets.CheckboxLabeled(new Rect(inRect.x, y, inRect.width, 24f), "MassColonists_SelfTend".Translate(),
                ref selfTend, placeCheckboxNearText: true);

            float buttonWidth = (inRect.width - 10f) / 2f;
            Rect buttons = new Rect(inRect.x, inRect.yMax - 35f, inRect.width, 35f);
            if (Widgets.ButtonText(new Rect(buttons.x, buttons.y, buttonWidth, buttons.height), "CancelButton".Translate()))
                Close();
            if (Widgets.ButtonText(new Rect(buttons.xMax - buttonWidth, buttons.y, buttonWidth, buttons.height), "MassColonists_Confirm".Translate())
                || enterPressed)
            {
                last = new SpawnOptions
                {
                    count = count, nick = trimmed, numbered = numbered,
                    selfTend = selfTend, hostilityResponse = hostilityResponse,
                };
                Close();
                MassColonistsDebugActions.BeginPlacement(last);
            }
        }

        private string Preview(string trimmed)
        {
            if (trimmed.Length == 0)
                return "MassColonists_PreviewRandom".Translate();
            if (!numbered)
                return "MassColonists_PreviewSame".Translate(trimmed);
            // Cached per nickname: the dialog redraws every frame and this scans every colonist.
            if (trimmed != previewNick)
            {
                previewNick = trimmed;
                previewHighest = MassColonistsDebugActions.HighestExistingNumber(trimmed);
            }
            int first = previewHighest + 1;
            return count == 1
                ? "MassColonists_PreviewSame".Translate(trimmed + first)
                : "MassColonists_PreviewRange".Translate(trimmed + first, trimmed + (first + count - 1));
        }

        private static void RowLabel(Rect inRect, float y, string label)
        {
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(inRect.x, y, LabelWidth, RowHeight), label);
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private static Rect FieldRect(Rect inRect, float y) =>
            new Rect(inRect.x + LabelWidth + 5f, y, inRect.width - LabelWidth - 5f, RowHeight);
    }
}
