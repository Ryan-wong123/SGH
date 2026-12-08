using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace SGH.Tests
{
    public class GridAndInteractionTests : GameTestFixture
    {
        [TestCase(2, 2, "Across", 2)]
        [TestCase(9, 0, "Down", 1)]
        [TestCase(0, 0, "Across", 0)]
        [TestCase(0, 0, "Down", 0)]
        public void CrosswordNumbersOnlyConfiguredClueStarts(int x, int y, string direction, int expected)
        {
            Assert.That(Call(RuntimeType("CrosswordManager"), "GetClueNumber", x, y, direction),
                Is.EqualTo(expected));
        }

        [Test]
        public void PictureGridAppliesAnswerFeedbackThroughSyncedTileState()
        {
            Component grid = Component("PictureGridManager");
            GameObject correct = Object("Correct synchronized picture");
            GameObject wrong = Object("Wrong synchronized picture");
            correct.AddComponent<Image>();
            wrong.AddComponent<Image>();
            Button correctButton = correct.AddComponent<Button>();
            Button wrongButton = wrong.AddComponent<Button>();
            Type syncType = RuntimeType("PhotonSyncedUIButtonColor");
            Component correctSync = correct.AddComponent(syncType);
            Component wrongSync = wrong.AddComponent(syncType);
            Call(correctSync, "Awake");
            Call(wrongSync, "Awake");
            Set(grid, "pictureButtons", new List<Button> { correctButton, wrongButton });
            Set(grid, "correctIndexes", new List<int> { 0 });
            Call(grid, "Start");
            try
            {
                Assert.That(Call(grid, "IsWrongPictureButton", (object)null), Is.False);
                Assert.That(Call(grid, "IsWrongPictureButton", Object("Unrelated object")), Is.False);
                Assert.That(Call(grid, "IsWrongPictureButton", correct), Is.False);
                Assert.That(Call(grid, "IsWrongPictureButton", wrong), Is.True);

                Call(grid, "SetButtonColor", 0, Color.yellow);
                Call(grid, "SetButtonColor", 1, Color.cyan);
                Assert.That(Get(correctSync, "IsSelected"), Is.True);
                Assert.That(Get(wrongSync, "IsSelected"), Is.True);
                Assert.That(Call(grid, "IsSolved"), Is.False);
                Assert.That(Get(correctSync, "CurrentResultState").ToString(), Is.EqualTo("Correct"));
                Assert.That(Get(wrongSync, "CurrentResultState").ToString(), Is.EqualTo("Wrong"));

                Call(grid, "ResetGrid");
                Assert.That(Get(correctSync, "IsSelected"), Is.False);
                Assert.That(Get(wrongSync, "IsSelected"), Is.False);
                Assert.That(Get(correctSync, "CurrentResultState").ToString(), Is.EqualTo("Normal"));
                Assert.That(Get(wrongSync, "CurrentResultState").ToString(), Is.EqualTo("Normal"));
            }
            finally
            {
                Call(grid, "OnDestroy");
                Call(correctSync, "OnDestroy");
                Call(wrongSync, "OnDestroy");
            }
        }

        [Test]
        public void PictureGridTracksClicksAndReconcilesChangedVisualSelection()
        {
            Component grid = Component("PictureGridManager");
            GameObject correct = Object("Correct picture");
            GameObject wrong = Object("Wrong picture");
            Image correctImage = correct.AddComponent<Image>();
            Image wrongImage = wrong.AddComponent<Image>();
            Button correctButton = correct.AddComponent<Button>();
            Button wrongButton = wrong.AddComponent<Button>();
            GameObject submit = Object("Submit");
            TMP_Text count = Object("Selection count").AddComponent<TextMeshProUGUI>();
            Set(grid, "pictureButtons", new List<Button> { correctButton, wrongButton });
            Set(grid, "correctIndexes", new List<int> { 0 });
            Set(grid, "submitButton", submit);
            Set(grid, "selectedCountText", count);
            Call(grid, "Start");
            Assert.That(submit.activeSelf, Is.False);
            Assert.That(count.text, Is.EqualTo("Selected: 0/1"));

            correctButton.onClick.Invoke();
            Assert.That(submit.activeSelf, Is.True);
            Assert.That(count.text, Is.EqualTo("Selected: 1/1"));
            Assert.That(correctImage.color, Is.EqualTo(Color.yellow));
            correctButton.onClick.Invoke();
            Assert.That(submit.activeSelf, Is.False);
            Assert.That(correctImage.color, Is.EqualTo(Color.white));

            wrongImage.color = Color.yellow;
            Call(grid, "LateUpdate");
            Assert.That(submit.activeSelf, Is.True);
            Assert.That(count.text, Is.EqualTo("Selected: 1/1"));
            Assert.That(Call(grid, "IsSolved"), Is.False);
            Assert.That(wrongImage.color, Is.EqualTo(Color.red));

            wrongButton.interactable = false;
            Call(grid, "ResetGrid");
            Assert.That(wrongImage.color, Is.EqualTo(Color.white));
            Assert.That(wrongButton.interactable, Is.True);
            Assert.That(Call(grid, "IsSolved"), Is.False);
        }

        [Test]
        public void ClueDefinitionsWarnAboutMissingIdAndRequiredSprites()
        {
            Component clues = Component("ClueSystem");
            var definitions = (IList)Get(clues, "allClues");
            definitions.Add(null);
            definitions.Add(Activator.CreateInstance(RuntimeType("ClueDef")));

            LogAssert.Expect(LogType.Warning, "[ClueSystem] Clue at index 1 has empty id.");
            LogAssert.Expect(LogType.Warning, "[ClueSystem] Clue '' has no lockedSprite assigned (required).");
            LogAssert.Expect(LogType.Warning, "[ClueSystem] Clue '' has no revealedSprite assigned (required).");
            Call(clues, "OnValidate");
            Assert.That(Call(clues, "TryShowClueImageById", "Ward map"), Is.False);
        }

        [Test]
        public void PuzzlePanelCountsAsOpenOnlyWhileVisibleInTheHierarchy()
        {
            Component flow = Component("PuzzleStateManager");
            GameObject parent = Object("Puzzle canvas");
            GameObject panel = Object("Puzzle panel");
            panel.transform.SetParent(parent.transform, false);
            var panels = (IDictionary)Get(flow, "stagePanels");
            Type stage = RuntimeType("PuzzleStateManager+PuzzleStage");
            panels.Add(Enum.Parse(stage, "Puzzle1"), null);
            panels.Add(Enum.Parse(stage, "Puzzle3"), panel);
            flow.gameObject.SetActive(false);
            Root.SetActive(true);

            Assert.That(Get(flow, "HasOpenPuzzlePanel"), Is.True);
            parent.SetActive(false);
            Assert.That(panel.activeSelf, Is.True);
            Assert.That(Get(flow, "HasOpenPuzzlePanel"), Is.False);
            parent.SetActive(true);
            Assert.That(Get(flow, "HasOpenPuzzlePanel"), Is.True);
        }

        private string ReadWrongGridSnapshot(string stageName, string managerField, Component manager)
        {
            Component flow = Component("PuzzleStateManager");
            Set(flow, "CurrentStage", Enum.Parse(RuntimeType("PuzzleStateManager+PuzzleStage"), stageName));
            Set(flow, managerField, manager);
            return (string)Call(flow, "BuildCurrentAnswerSnapshot", false);
        }

        [Test]
        public void CrosswordRebindsOnlyPlayableCellsAndAppliesSharedTextAndFeedback()
        {
            Component crossword = Component("CrosswordManager");
            crossword.gameObject.SetActive(false);
            Set(crossword, "gridSize", 2);
            Type cellType = RuntimeType("CrosswordCell");
            Array grid = Array.CreateInstance(cellType, 2, 2);
            TMP_InputField playable = Input();
            Component cell = playable.gameObject.AddComponent(cellType);
            Set(cell, "inputField", playable);
            grid.SetValue(cell, 1, 0);
            TMP_InputField blocked = Input();
            blocked.interactable = false;
            Component blockedCell = blocked.gameObject.AddComponent(cellType);
            Set(blockedCell, "inputField", blocked);
            grid.SetValue(blockedCell, 0, 0);
            Set(crossword, "grid", grid);
            Root.SetActive(true);

            Call(crossword, "RegisterExistingGridListeners");
            Call(crossword, "RegisterExistingGridListeners");
            var listeners = (IDictionary)Get(crossword, "inputListeners");
            Assert.That(listeners.Count, Is.EqualTo(1));
            Assert.That(listeners.Contains(playable), Is.True);

            Call(crossword, "ApplyRemoteText", 0, 1, "L");
            Assert.That(playable.text, Is.EqualTo("L"));
            Assert.That(blocked.text, Is.Empty);
            Assert.That(Get(crossword, "suppressInputSync"), Is.False);

            Type state = RuntimeType("CrosswordManager+CrosswordCellResultState");
            Call(crossword, "ApplyRemoteResultState", 0, 1, Enum.Parse(state, "Correct"));
            Assert.That(playable.image.color, Is.EqualTo(Color.green));
            Call(crossword, "UnregisterGridListeners");
            Assert.That(listeners, Is.Empty);
        }

        [Test]
        public void PuzzleButtonFeedbackOverridesSelectionUntilCleared()
        {
            GameObject control = Object("Puzzle choice");
            Image image = control.AddComponent<Image>();
            control.AddComponent<Button>();
            Component choice = control.AddComponent(RuntimeType("PhotonSyncedUIButtonColor"));
            Set(choice, "image", image);

            Call(choice, "MarkSelectedAndSync");
            Assert.That(Get(choice, "IsSelected"), Is.True);
            Assert.That(image.color, Is.EqualTo(Get(choice, "selectedColor")));
            Call(choice, "MarkWrongAndSync");
            Assert.That(Get(choice, "IsSelected"), Is.True);
            Assert.That(image.color, Is.EqualTo(Get(choice, "wrongColor")));
            Call(choice, "ClearResultAndSync");
            Assert.That(image.color, Is.EqualTo(Get(choice, "selectedColor")));
            Call(choice, "ClearSelectionAndSync");
            Assert.That(Get(choice, "IsSelected"), Is.False);
            Assert.That(image.color, Is.EqualTo(Get(choice, "normalColor")));

            Type resultType = Get(choice, "CurrentResultState").GetType();
            int correct = Convert.ToInt32(Enum.Parse(resultType, "Correct"));
            Call(choice, "RPC_SetState", true, correct);
            Assert.That(Get(choice, "IsSelected"), Is.True);
            Assert.That(image.color, Is.EqualTo(Get(choice, "correctColor")));
            Call(choice, "ResetStateAndSync");
            Assert.That(Get(choice, "IsSelected"), Is.False);
            Assert.That(Get(choice, "CurrentResultState").ToString(), Is.EqualTo("Normal"));
            Assert.That(image.color, Is.EqualTo(Get(choice, "normalColor")));
        }

        [Test]
        public void ProgrammaticClueHideRestoresTimeAndClosesTheBadgeWithoutInvokingPlayerCallback()
        {
            Component clue = Component("ClueUI");
            GameObject main = Object("Clue root");
            GameObject panel = Object("Active clue");
            panel.transform.SetParent(main.transform, false);
            GameObject badgePanel = Object("Badge panel");
            int callbacks = 0;
            Set(clue, "mainRoot", main);
            Set(clue, "_currentPanel", panel);
            Set(clue, "badgePanelRoot", badgePanel);
            Set(clue, "_onClosed", (Action)(() => callbacks++));
            Set(clue, "requireAllPlayersToClickClose", false);
            float previousTimeScale = Time.timeScale;
            try
            {
                Time.timeScale = 0f;
                Call(clue, "Hide", false);

                Assert.That(main.activeSelf || panel.activeSelf || badgePanel.activeSelf, Is.False);
                Assert.That(Get(clue, "_currentPanel"), Is.Null);
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                Assert.That(callbacks, Is.Zero);
            }
            finally
            {
                Time.timeScale = previousTimeScale;
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ComicNavigationRespectsLoopSettingAndShowsCloseOnlyOnLastSlide(bool loop)
        {
            Component comic = Component("SlideshowUI");
            Button previous = Object("Previous").AddComponent<Button>();
            Button next = Object("Next").AddComponent<Button>();
            Button close = Object("Close").AddComponent<Button>();
            Image image = Object("Comic image").AddComponent<Image>();
            Type slideType = RuntimeType("SlideshowUI+SlideData");
            Array slides = Array.CreateInstance(slideType, 2);
            object portrait = Activator.CreateInstance(slideType);
            Type orientation = slideType.GetField("orientationMode", Members).FieldType;
            Set(portrait, "orientationMode", Enum.Parse(orientation, "ForcePortrait"));
            Set(portrait, "duration", 1.25f);
            slides.SetValue(portrait, 1);
            Set(comic, "slides", slides);
            Set(comic, "prevButton", previous);
            Set(comic, "nextButton", next);
            Set(comic, "closeButton", close);
            Set(comic, "displayImage", image);
            Set(comic, "loop", loop);
            Set(comic, "defaultSlideDuration", 2.5f);
            Set(comic, "requireAllPlayersToClickClose", false);

            Call(comic, "UpdateImage");
            Call(comic, "UpdateButtonState");
            Assert.That(previous.interactable, Is.EqualTo(loop));
            Assert.That(close.gameObject.activeSelf, Is.False);
            Call(comic, "ShowPrevImage");
            Assert.That(close.gameObject.activeSelf, Is.EqualTo(loop));
            if (!loop)
                Call(comic, "ShowNextImage");

            Assert.That(close.gameObject.activeSelf, Is.True);
            Assert.That(next.interactable, Is.EqualTo(loop));
            Assert.That(image.rectTransform.sizeDelta, Is.EqualTo(new Vector2(600, 900)));
            Call(comic, "ShowNextImage");
            Assert.That(close.gameObject.activeSelf, Is.EqualTo(!loop));
            if (!loop)
                Call(comic, "ShowPrevImage");

            Assert.That(close.gameObject.activeSelf, Is.False);
            Assert.That(image.rectTransform.sizeDelta, Is.EqualTo(new Vector2(900, 600)));

            var autoplay = (IEnumerator)Call(comic, "AutoPlayRoutine");
            try
            {
                Assert.That(autoplay.MoveNext(), Is.True);
                Assert.That(((WaitForSecondsRealtime)autoplay.Current).waitTime, Is.EqualTo(2.5f));
                Assert.That(autoplay.MoveNext(), Is.True);
                Assert.That(close.gameObject.activeSelf, Is.True);
                Assert.That(((WaitForSecondsRealtime)autoplay.Current).waitTime, Is.EqualTo(1.25f));
                Assert.That(autoplay.MoveNext(), Is.EqualTo(loop));
                Assert.That(close.gameObject.activeSelf, Is.EqualTo(!loop));
                Assert.That(Get(comic, "currentIndex"), Is.EqualTo(loop ? 0 : 1));
            }
            finally
            {
                ((IDisposable)autoplay).Dispose();
            }

            Component clue = Component("ClueUI");
            clue.gameObject.SetActive(false);
            GameObject cluePanel = Object("Legacy clue panel");
            Set(clue, "mainRoot", cluePanel);
            Type comicType = comic.GetType();
            object previouslyActive = Get(comicType, "activeInstance");
            try
            {
                Root.SetActive(true);
                Set(comicType, "activeInstance", comic);
                Assert.That(Call(comicType, "ShouldSuppressLegacyCloseHandlers"), Is.True);
                Call(clue, "Hide", true);
                Assert.That(cluePanel.activeSelf, Is.True);
                Assert.That(comic.gameObject.activeSelf, Is.True);
            }
            finally
            {
                Root.SetActive(false);
                Set(comicType, "activeInstance", previouslyActive);
            }
        }

        [Test]
        public void ClueCloseButtonMakesRoomForWrappedWaitingTextAndShrinksAfterReset()
        {
            Component clue = Component("ClueUI");
            var rect = (RectTransform)Object("Close button").transform;
            TMP_Text label = Object("Close label").AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(rect, false);
            label.font = TMP_Settings.defaultFontAsset;
            label.fontSize = 24;
            label.textWrappingMode = TextWrappingModes.Normal;
            Assert.That(label.font, Is.Not.Null);
            clue.gameObject.SetActive(false);
            Root.AddComponent<Canvas>();
            Root.SetActive(true);

            Set(clue, "_closeButtonRect", rect);
            Set(clue, "_closeButtonLabel", label);
            Set(clue, "_defaultCloseButtonText", "Close");
            Set(clue, "_closeButtonMinSize", new Vector2(80, 50));
            Set(clue, "closeButtonMaxWidth", 150f);
            Set(clue, "closeButtonTextPadding", new Vector2(24, 10));
            Call(clue, "RestoreDefaultCloseButtonText");
            float initialHeight = rect.rect.height;
            Assert.That(initialHeight, Is.GreaterThanOrEqualTo(50f));

            const string waitingText = "Waiting for the other players to close the clue";
            Call(clue, "SetCloseButtonText", waitingText);
            Assert.That(label.text, Is.EqualTo(waitingText));
            Assert.That(rect.rect.width, Is.EqualTo(150f));
            Assert.That(rect.rect.height, Is.GreaterThan(initialHeight));

            Call(clue, "RestoreDefaultCloseButtonText");
            Assert.That(label.text, Is.EqualTo("Close"));
            Assert.That(rect.rect.height, Is.EqualTo(initialHeight));
        }

        [TestCase("Activity1", "Panel1", false)]
        [TestCase("Activity1_2", "Panel1", false)]
        [TestCase("Activity1_2", "Panel2", false)]
        [TestCase("Activity1_2", "Panel2", true)]
        [TestCase("Default", "Panel1", false)]
        [TestCase("Default", "Panel2", false)]
        [TestCase("Default", "Panel2", true)]
        [TestCase("Activity2", "Panel1", false)]
        [TestCase("Activity2", "Panel2", false)]
        [TestCase("Activity2", "Panel2", true)]
        [TestCase("Activity6", "Panel1", false)]
        [TestCase("Activity6", "Panel2", false)]
        [TestCase("Activity6", "Panel2", true)]
        [TestCase("Activity9", "Panel1", false)]
        [TestCase("Activity9", "Panel2", false)]
        [TestCase("Activity9", "Panel2", true)]
        public void PanelDropUsesTheTrayOrFirstFreeSlot(string behavior, string panelTag, bool full)
        {
            Canvas canvas = Object("Drag canvas").AddComponent<Canvas>();
            Transform tray = Object("Card tray").transform;
            Transform slots = Object("Slot panel").transform;
            Transform origin = Object("Original slot").transform;
            origin.SetParent(slots, false);
            Object("Occupied slot content").transform.SetParent(origin, false);
            Transform firstFree = null;
            if (!full)
            {
                firstFree = Object("First free slot").transform;
                firstFree.SetParent(slots, false);
                Object("Second free slot").transform.SetParent(slots, false);
            }

            GameObject cardObject = Object("Dragged card");
            cardObject.AddComponent<Image>();
            cardObject.AddComponent<CanvasGroup>();
            Component card = cardObject.AddComponent(RuntimeType("DraggableCard"));
            Call(card, "Awake");
            Set(card, "canvas", canvas);
            Set(card, "panel1GridLayout", tray);
            Set(card, "panel2GridLayout", slots);
            Set(card, "cardBehavior", Enum.Parse(Get(card, "cardBehavior").GetType(), behavior));
            Set(card, "lastSlotOrParent", origin);
            card.transform.SetParent(canvas.transform, false);
            card.GetComponent<Image>().color = Color.red;

            EventSystem previousEventSystem = EventSystem.current;
            var eventSystem = Object("Event system").AddComponent<EventSystem>();
            GameObject hit = Object("Panel under pointer");
            hit.tag = panelTag;
            var raycaster = Object("Panel raycaster").AddComponent<CardPanelTestRaycaster>();
            raycaster.Hit = hit;
            Root.SetActive(true);

            Call(eventSystem, "OnEnable");
            Call(raycaster, "OnEnable");
            EventSystem.current = eventSystem;
            try
            {
                Call(card, "HandleUnacceptedEndDrag");
            }
            finally
            {
                Call(raycaster, "OnDisable");
                Call(eventSystem, "OnDisable");
                if (previousEventSystem != null)
                    EventSystem.current = previousEventSystem;
            }

            Transform expectedParent = panelTag == "Panel1" ? tray : firstFree ?? slots;
            Assert.That(card.transform.parent, Is.SameAs(expectedParent));
            Assert.That(origin.childCount, Is.EqualTo(1));
            Assert.That(card.GetComponent<Image>().color, Is.EqualTo(Color.white));
        }

        [TestCase("Activity1DropSlot", false, true)]
        [TestCase("Activity1DropSlot", true, true)]
        [TestCase("Activity1_2DropSlot", false, true)]
        [TestCase("Activity1_2DropSlot", true, true)]
        [TestCase("Activity2DropSlot", false, false)]
        [TestCase("Activity2DropSlot", true, false)]
        [TestCase("Activity6DropSlot", false, false)]
        [TestCase("Activity6DropSlot", true, false)]
        [TestCase("Activity9DropSlot", false, false)]
        [TestCase("Activity9DropSlot", true, false)]
        public void CardDropsPreserveOccupiedSlotsAndSnapToEmptySlots(string slotType, bool deferred, bool marksAccepted)
        {
            Component origin = Component(slotType);
            Component occupied = Component(slotType);
            Transform existing = Object("Existing card").transform;
            existing.SetParent(occupied.transform, false);
            Component empty = Component(slotType);
            GameObject cardObject = Object("Dragged card");
            cardObject.transform.SetParent(origin.transform, false);
            cardObject.AddComponent<Image>();
            cardObject.AddComponent<CanvasGroup>();
            Component card = cardObject.AddComponent(RuntimeType("DraggableCard"));
            Call(card, "Awake");
            var rect = (RectTransform)card.transform;
            var dragOrigin = new Vector2(31f, -12f);
            var dragScale = new Vector2(0.7f, 0.8f);
            rect.anchoredPosition = dragOrigin;
            rect.localScale = dragScale;
            Call(card, "RecordDragOrigin");

            Transform dragLayer = Object("Drag canvas").transform;
            rect.SetParent(dragLayer, false);
            rect.anchoredPosition = new Vector2(200f, 100f);
            rect.localScale = Vector3.one;
            var eventSystem = Object("Drop event system").AddComponent<EventSystem>();
            var drop = new PointerEventData(eventSystem) { pointerDrag = card.gameObject };
            if (deferred)
                Call(occupied, "CompleteDeferredDrop", card);
            else
                Call(occupied, "OnDrop", drop);

            Assert.That(rect.parent, Is.SameAs(origin.transform));
            Assert.That(rect.anchoredPosition, Is.EqualTo(dragOrigin));
            Assert.That((Vector2)rect.localScale, Is.EqualTo(dragScale));
            Assert.That(occupied.transform.childCount, Is.EqualTo(1));
            Assert.That(occupied.transform.GetChild(0), Is.SameAs(existing));

            var snapPosition = new Vector2(-15f, 20f);
            var snapScale = new Vector2(0.6f, 0.9f);
            Set(empty, "positionSnap", snapPosition);
            Set(empty, "scaleSnap", snapScale);
            rect.SetParent(dragLayer, false);
            if (deferred)
                Call(empty, "CompleteDeferredDrop", card);
            else
                Call(empty, "OnDrop", drop);

            Assert.That(rect.parent, Is.SameAs(empty.transform));
            Assert.That(rect.anchoredPosition, Is.EqualTo(snapPosition));
            Assert.That((Vector2)rect.localScale, Is.EqualTo(snapScale));
            Assert.That(Get(card, "acceptedThisDrag"), Is.EqualTo(marksAccepted));
        }

        [TestCase("correct", true)]
        [TestCase("upper", true)]
        [TestCase("missing", false)]
        [TestCase("wrong", false)]
        [TestCase("empty", false)]
        public void CrosswordChecksEveryActiveLetter(string mode, bool expected)
        {
            Component manager = Component("CrosswordManager");
            var solution = (char[,])Get(manager, "solution");
            Array grid = Array.CreateInstance(RuntimeType("CrosswordCell"), 13, 13);
            bool changed = false;
            for (int y = 0; y < 13; y++)
                for (int x = 0; x < 13; x++)
                {
                    if (solution[y, x] == '\0') continue;
                    Component cell = Component("CrosswordCell");
                    string value = mode == "upper" ? char.ToUpperInvariant(solution[y, x]).ToString() : solution[y, x].ToString();
                    if (mode == "empty") value = "";
                    if (!changed && (mode == "missing" || mode == "wrong")) { value = mode == "missing" ? "" : "?"; changed = true; }
                    Set(cell, "inputField", Input(value)); grid.SetValue(cell, y, x);
                }
            Set(manager, "grid", grid);
            Assert.That(Call(manager, "IsSolved"), Is.EqualTo(expected));
            if (!expected)
                Assert.That(ReadWrongGridSnapshot("Puzzle9", "crosswordManager", manager), Does.Contain("expected"));
        }

        private Component WordSearch(out Array grid)
        {
            Component manager = Component("WordSearchManager"); Set(manager, "gridSize", 21);
            var solution = (char[,])Get(manager, "solution");
            grid = Array.CreateInstance(RuntimeType("LetterCell"), 21, 21);
            for (int y = 0; y < 21; y++)
                for (int x = 0; x < 21; x++)
                {
                    Component cell = Component("LetterCell");
                    Set(cell, "letterText", Object("Letter").AddComponent<TextMeshProUGUI>());
                    Set(cell, "backgroundImage", cell.gameObject.AddComponent<Image>());
                    Call(cell, "Init", manager, new Vector2Int(x, y));
                    Call(cell, "SetPlayable", x > 0 && y > 0);
                    Call(cell, "SetLetter", solution[y, x] == '\0' ? 'X' : solution[y, x]);
                    grid.SetValue(cell, x, y);
                }
            Set(manager, "grid", grid);
            return manager;
        }

        [Test]
        public void GridSnapshotFallsBackToSelectedPanelCellsWhenManagerIsUnavailable()
        {
            Component manager = WordSearch(out Array grid);
            GameObject panel = Object("Grid report panel");
            var selected = (Component)grid.GetValue(1, 1);
            var unselected = (Component)grid.GetValue(2, 1);
            selected.transform.SetParent(panel.transform, false);
            unselected.transform.SetParent(panel.transform, false);
            Call(selected, "SetLetter", 'Q');
            Call(manager, "ToggleCell", selected);
            Component flow = Component("PuzzleStateManager");
            Set(flow, "CurrentStage", Enum.Parse(RuntimeType("PuzzleStateManager+PuzzleStage"), "Puzzle5"));
            Set(flow, "currentPuzzlePanel", panel);

            Assert.That(Call(flow, "BuildCurrentAnswerSnapshot", false), Is.EqualTo("Cell(1,1)=Q"));
        }

        [TestCase("correct", true)]
        [TestCase("missing", false)]
        [TestCase("extra", false)]
        [TestCase("wrong", false)]
        [TestCase("empty", false)]
        public void WordSearchRequiresAllSevenWordsWithoutExtras(string mode, bool expected)
        {
            Component manager = WordSearch(out Array grid);
            var positions = new HashSet<Vector2Int>();
            foreach (string word in new[] { "FLUOROQUINOLONES", "SULFONYLUREAS", "LINEZOLID", "AZOLES", "ELDERLY", "IMPAIRED", "REDUCTION" })
            {
                object[] args = { word, null };
                Assert.That(Call(manager, "TryFindWordPositions", args), Is.True, word);
                foreach (Vector2Int position in (IEnumerable)args[1]) positions.Add(position);
            }
            bool changed = false;
            foreach (Vector2Int p in positions)
            {
                if (mode == "empty") continue;
                if (!changed && mode == "missing") { changed = true; continue; }
                object cell = grid.GetValue(p.x, p.y);
                if (!changed && mode == "wrong") { Call(cell, "SetLetter", '?'); changed = true; }
                Call(manager, "ToggleCell", cell);
            }
            if (mode == "extra") Call(manager, "ToggleCell", grid.GetValue(2, 2));
            Assert.That(Call(manager, "IsSolved"), Is.EqualTo(expected));
            string snapshot = ReadWrongGridSnapshot("Puzzle5", "wordSearchManager", manager);
            switch (mode)
            {
                case "correct":
                    Assert.That(snapshot, Is.EqualTo("No wrong word search answer"));
                    break;
                case "missing":
                case "empty":
                    Assert.That(snapshot, Does.Contain("Missing letter(s) for ").And.Contain("position(s)"));
                    break;
                case "wrong":
                    Assert.That(snapshot, Does.Contain("Extra letter(s) for ").And.Contain(": ? [expected "));
                    break;
                case "extra":
                    Assert.That(snapshot, Is.EqualTo(Call(grid.GetValue(2, 2), "GetLetter").ToString()));
                    break;
            }
        }

        [Test]
        public void WordSearchSubmitFlagsFillerAndIgnoresUnavailableCells()
        {
            Component manager = WordSearch(out Array grid);
            object filler = grid.GetValue(2, 2);
            Call(manager, "ToggleCell", filler);
            Call(manager, "Submit");
            Assert.That(Get(filler, "CurrentResultState").ToString(), Is.EqualTo("Wrong"));

            Call(manager, "ApplyEncodedStateToCell", 0, 1, 1);
            Assert.That(Get(grid.GetValue(0, 1), "IsSelected"), Is.False);
            Call(manager, "ApplyCellState", null, true, Get(filler, "CurrentResultState"), false);
            Assert.That(Get(filler, "IsSelected"), Is.True);

            Set(manager, "grid", null);
            var properties = Activator.CreateInstance(manager.GetType()
                .GetMethod("OnRoomPropertiesUpdate", Members).GetParameters()[0].ParameterType);
            Assert.DoesNotThrow(() => Call(manager, "OnRoomPropertiesUpdate", properties));
            LogAssert.Expect(LogType.Error, "[WordSearch] gridPanel is NULL");
            Call(manager, "ResetPuzzle");
            Assert.That(Get(manager, "grid"), Is.Null);
        }

        [Test]
        public void WordSearchWithNoAuthoredWordsCannotBeSolvedAndReportsMissingWords()
        {
            Component manager = WordSearch(out Array grid);
            var solution = (char[,])Get(manager, "solution");
            Array.Clear(solution, 0, solution.Length);
            foreach (Component cell in grid)
                if (cell != null && (bool)Get(cell, "IsPlayable"))
                    Call(cell, "SetLetter", '?');

            Assert.That(Call(manager, "IsSolved"), Is.False);
            Assert.That(Call(manager, "GetWrongAnswerSnapshot"), Is.EqualTo(
                "Missing word(s): FLUOROQUINOLONES, SULFONYLUREAS, LINEZOLID, AZOLES, ELDERLY, IMPAIRED, REDUCTION"));
        }

        [Test]
        public void WordSearchRejectsADuplicateManagerAndReleasesItsClaimWhenDisabled()
        {
            Type managerType = RuntimeType("WordSearchManager");
            object previous = Get(managerType, "_activeInstance");
            Set(managerType, "_activeInstance", null);
            try
            {
                Component first = Component("WordSearchManager", "First search");
                Component duplicate = Component("WordSearchManager", "Duplicate search");
                Call(first, "Awake");
                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning,
                    "[WordSearch] Duplicate WordSearchManager detected -> DISABLING this one on Duplicate search");
                Call(duplicate, "Awake");
                Assert.That(duplicate.gameObject.activeSelf, Is.False);
                Assert.That(Get(managerType, "_activeInstance"), Is.SameAs(first));

                Set(first, "isDragging", true);
                managerType.GetMethod("OnDisable", Members | System.Reflection.BindingFlags.DeclaredOnly)
                    .Invoke(first, null);
                Assert.That(Get(first, "isDragging"), Is.False);
                Call(duplicate, "Awake");
                Assert.That(Get(managerType, "_activeInstance"), Is.SameAs(duplicate));
            }
            finally
            {
                Set(managerType, "_activeInstance", previous);
            }
        }

        [Test]
        public void WordSearchRemoteFeedbackMaintainsSelectionWhenResultIsCleared()
        {
            Component cell = Component("LetterCell");
            Image background = cell.gameObject.AddComponent<Image>();
            var letter = Object("Remote letter").AddComponent<TextMeshProUGUI>();
            Set(cell, "backgroundImage", background);
            Set(cell, "letterText", letter);

            Call(cell, "RPC_SetSelectedVisual", true);
            Color selectedColor = background.color;
            Assert.That(Get(cell, "IsSelected"), Is.True);
            Assert.That(selectedColor, Is.Not.EqualTo(Color.white));
            Call(cell, "RPC_SetResultCorrect");
            Assert.That(background.color, Is.EqualTo(Color.green));
            Call(cell, "RPC_SetResultWrong");
            Assert.That(background.color, Is.EqualTo(Color.red));
            Call(cell, "RPC_ClearResult");
            Assert.That(background.color, Is.EqualTo(selectedColor));
            Assert.That(Get(cell, "IsSelected"), Is.True);

            Call(cell, "RPC_SetTextColor", 0f, 0f, 1f, 1f);
            Call(cell, "RPC_DisableCellUI");
            Assert.That(letter.color, Is.EqualTo(Color.blue));
            Assert.That(background.enabled || background.raycastTarget, Is.False);
            Assert.That(Get(cell, "suppressNet"), Is.False);
        }

        [Test]
        public void WordSearchRoomUpdateRestoresAndClearsSelectionWithFeedback()
        {
            Component manager = WordSearch(out Array grid);
            object cell = grid.GetValue(1, 1);
            object header = grid.GetValue(0, 1);
            var callback = manager.GetType().GetMethod("OnRoomPropertiesUpdate", Members);
            var changed = (IDictionary)Activator.CreateInstance(callback.GetParameters()[0].ParameterType);
            string cellKey = (string)Call(RuntimeType("WordSearchManager"), "BuildCellStateKey", 1, 1);
            string headerKey = (string)Call(RuntimeType("WordSearchManager"), "BuildCellStateKey", 0, 1);
            Type state = RuntimeType("LetterCell+ResultVisualState");
            changed[cellKey] = Call(RuntimeType("WordSearchManager"), "EncodeCellState", true, Enum.Parse(state, "Wrong"));
            changed[headerKey] = changed[cellKey];
            changed[headerKey + "_unrecognized"] = changed[cellKey];
            changed["GameStarted"] = true;
            object disabledCell = grid.GetValue(2, 1);
            Call(disabledCell, "SetPlayable", false);
            string disabledKey = (string)Call(manager.GetType(), "BuildCellStateKey", 2, 1);
            changed[disabledKey] = changed[cellKey];

            Call(manager, "OnRoomPropertiesUpdate", changed);

            Assert.That(Get(cell, "IsSelected"), Is.True);
            Assert.That(Get(cell, "CurrentResultState").ToString(), Is.EqualTo("Wrong"));
            Assert.That(Get(header, "IsSelected"), Is.False);
            Assert.That(Get(disabledCell, "IsSelected"), Is.False);
            Assert.That(Get(manager, "suppressNetworkStateApply"), Is.False);

            changed.Clear();
            changed[cellKey] = 0;
            Call(manager, "OnRoomPropertiesUpdate", changed);

            Assert.That(Get(cell, "IsSelected"), Is.False);
            Assert.That(Get(cell, "CurrentResultState").ToString(), Is.EqualTo("None"));
            Assert.That(Get(manager, "suppressNetworkStateApply"), Is.False);
        }

        [Test]
        public void WordSearchCellOnlyStartsAndEndsSelectionForTheOwningPrimaryPointer()
        {
            Component manager = WordSearch(out Array grid);
            object header = grid.GetValue(0, 1);
            object cell = grid.GetValue(1, 1);
            var eventSystem = Object("Word search event system").AddComponent<EventSystem>();
            var pointer = new PointerEventData(eventSystem) { pointerId = 7, button = PointerEventData.InputButton.Right };

            Call(cell, "OnPointerDown", pointer);
            Assert.That(Get(cell, "IsSelected"), Is.False);
            pointer.button = PointerEventData.InputButton.Left;
            Call(header, "OnPointerDown", pointer);
            Assert.That(Get(manager, "isDragging"), Is.False);
            Call(cell, "OnPointerDown", pointer);
            Assert.That(Get(cell, "IsSelected"), Is.True);

            pointer.pointerId = 8;
            Call(cell, "OnPointerUp", pointer);
            Assert.That(Get(manager, "isDragging"), Is.True);
            pointer.pointerId = 7;
            Call(cell, "OnPointerUp", pointer);
            Assert.That(Get(manager, "isDragging"), Is.False);
        }

        [Test]
        public void WordSearchDragAddsThenRemovesAndIgnoresHeaders()
        {
            Component manager = WordSearch(out Array grid);
            object header = grid.GetValue(0, 1), a = grid.GetValue(1, 1), b = grid.GetValue(2, 1);
            const int pointer = 1;
            const int otherPointer = 2;

            Call(manager, "BeginDrag", header, pointer);
            Assert.That(Get(header, "IsSelected"), Is.False);

            Call(manager, "BeginDrag", a, pointer);
            Call(manager, "BeginDrag", b, otherPointer);
            Call(manager, "DragOver", b, otherPointer);
            Call(manager, "EndDrag", otherPointer);
            Assert.That(Get(a, "IsSelected"), Is.True);
            Assert.That(Get(b, "IsSelected"), Is.False);

            Call(manager, "DragOver", b, pointer);
            Assert.That(Get(b, "IsSelected"), Is.True);
            Call(manager, "EndDrag", pointer);

            Call(manager, "BeginDrag", a, pointer);
            Call(manager, "DragOver", b, pointer);
            Call(manager, "EndDrag", pointer);
            Assert.That(Get(a, "IsSelected"), Is.False);
            Assert.That(Get(b, "IsSelected"), Is.False);
        }

        [Test]
        public void WordSearchFillerIsDeterministicForTheSameSceneAndDimensions()
        {
            Component manager = WordSearch(out Array grid);
            var solution = (char[,])Get(manager, "solution");
            Call(grid.GetValue(2, 2), "SetLetter", ' ');
            Call(manager, "FillRandomLetters"); char first = (char)Call(grid.GetValue(2, 2), "GetLetter");
            Call(grid.GetValue(2, 2), "SetLetter", ' ');
            Call(manager, "FillRandomLetters");
            Assert.That(Call(grid.GetValue(2, 2), "GetLetter"), Is.EqualTo(first));
            Assert.That(Call(grid.GetValue(12, 1), "GetLetter"), Is.EqualTo(solution[1, 12]));
        }

        [Test]
        public void CardHierarchyPathsDisambiguateDuplicateSiblingNames()
        {
            Component card = Component("DraggableCard"); Set(card, "pathRoot", Root.transform);
            GameObject first = Object("Slot"), second = Object("Slot");
            GameObject nested = Object("Nested"); nested.transform.SetParent(second.transform);
            foreach (Transform target in new[] { first.transform, second.transform, nested.transform, Root.transform })
            {
                string path = (string)Call(card, "GetPathFromRoot", target);
                Assert.That(Call(card, "FindByPath", path), Is.SameAs(target));
            }
            Assert.That(Call(card, "GetPathFromRoot", second.transform), Is.EqualTo("Slot|1"));
            Assert.That(Call(card, "FindByPath", "Missing|0"), Is.Null);
        }

        [Test]
        public void KeypadLimitsNineDigitsBackspacesAndIgnoresInputAfterGrant()
        {
            Component keypad = Component("NavKeypad.Keypad"); Call(keypad, "Awake");
            for (int i = 0; i < 12; i++) Call(keypad, "AddInput", "1");
            Assert.That(Get(keypad, "currentInput"), Is.EqualTo("111111111"));
            Call(keypad, "AddInput", "back"); Assert.That(Get(keypad, "currentInput"), Is.EqualTo("11111111"));
            Call(keypad, "ClearInput"); Call(keypad, "AddInput", "back");
            Assert.That(Get(keypad, "currentInput"), Is.Empty);
            Set(keypad, "accessWasGranted", true); Call(keypad, "AddInput", "2");
            Assert.That(Get(keypad, "currentInput"), Is.Empty);
        }

        [Test]
        public void KeypadDenialClearsForRetryButGrantLatches()
        {
            Component keypad = Component("NavKeypad.Keypad");
            Set(keypad, "keypadDisplayText", Object("Display").AddComponent<TextMeshProUGUI>());
            Call(keypad, "Awake"); Call(keypad, "AddInput", "123");
            var denial = (IEnumerator)Call(keypad, "DisplayResultRoutine", false);
            Assert.That(denial.MoveNext(), Is.True); Assert.That(Get(keypad, "displayingResult"), Is.True);
            Assert.That(denial.MoveNext(), Is.False); Assert.That(Get(keypad, "currentInput"), Is.Empty);
            Call(keypad, "AddInput", "325");
            var grant = (IEnumerator)Call(keypad, "DisplayResultRoutine", true);
            Assert.That(grant.MoveNext(), Is.True); Assert.That(grant.MoveNext(), Is.False);
            Assert.That(Get(keypad, "accessWasGranted"), Is.True);
            Assert.That(((TMP_Text)Get(keypad, "keypadDisplayText")).text, Is.EqualTo("Granted"));
        }

        [Test]
        public void GuidanceRejectsOutOfOrderArrivalAndCompletesInSequence()
        {
            Component pointer = Component("ObjectivePointer");
            object path = Nested("ObjectivePointer", "WaypointPath");
            Transform[] points = { Object("A").transform, Object("B").transform, Object("C").transform };
            Set(path, "id", "Canteen"); Set(path, "waypoints", points);
            Array paths = Array.CreateInstance(path.GetType(), 1); paths.SetValue(path, 0); Set(pointer, "paths", paths);
            Call(pointer, "StartPath", "Canteen"); Call(pointer, "ReachWaypoint", "Canteen", 2);
            Assert.That(Get(pointer, "currentTarget"), Is.SameAs(points[0]));
            Call(pointer, "ReachWaypoint", "other", 0); Assert.That(Get(pointer, "currentTarget"), Is.SameAs(points[0]));
            Call(pointer, "ReachWaypoint", "Canteen", 0); Assert.That(Get(pointer, "currentTarget"), Is.SameAs(points[1]));
            Call(pointer, "ReachWaypoint", "Canteen", 1); Call(pointer, "ReachWaypoint", "Canteen", 2);
            Assert.That(Get(pointer, "currentTarget"), Is.Null); Assert.That(Get(pointer, "IsActive"), Is.False);
        }

        [Test]
        public void GuidanceRejectsInvalidRoutesAndIgnoresInactiveWaypointEvents()
        {
            Component pointer = Component("ObjectivePointer");
            Transform first = Object("Route entrance").transform;
            Transform last = Object("Route destination").transform;
            object valid = Nested("ObjectivePointer", "WaypointPath");
            Set(valid, "id", "Valid");
            Set(valid, "waypoints", new[] { first, last });
            object empty = Nested("ObjectivePointer", "WaypointPath");
            Set(empty, "id", "Empty");
            Set(empty, "waypoints", Array.Empty<Transform>());
            Array routes = Array.CreateInstance(valid.GetType(), 2);
            routes.SetValue(valid, 0);
            routes.SetValue(empty, 1);
            Set(pointer, "paths", routes);

            Call(pointer, "ReachWaypoint", 0);
            Assert.That(Get(pointer, "currentTarget"), Is.Null);
            Call(pointer, "StartPath", "Valid");
            Call(pointer, "ReachWaypoint", "Empty", 0);
            Call(pointer, "ReachWaypoint", -1);
            Assert.That(Get(pointer, "currentTarget"), Is.SameAs(first));
            Call(pointer, "ReachWaypoint", 0);
            Assert.That(Get(pointer, "currentTarget"), Is.SameAs(last));

            LogAssert.Expect(LogType.Warning, "[ObjectiveNavigator] No path with id 'Missing'");
            Call(pointer, "StartPath", "Missing");
            Assert.That(Get(pointer, "currentTarget"), Is.Null);

            Call(pointer, "StartPath", "Valid");
            LogAssert.Expect(LogType.Warning, "[ObjectiveNavigator] Invalid path index 2");
            Call(pointer, "StartPath", 2);
            Assert.That(Get(pointer, "currentTarget"), Is.Null);

            Call(pointer, "StartPath", "Valid");
            LogAssert.Expect(LogType.Warning, "[ObjectiveNavigator] Path 'Empty' has no waypoints");
            Call(pointer, "StartPath", "Empty");
            Assert.That(Get(pointer, "currentTarget"), Is.Null);
        }

        [Test]
        public void GuidanceIgnoresArrivalWhenActiveRouteWaypointsAreCleared()
        {
            Component pointer = Component("ObjectivePointer");
            Transform destination = Object("Destination").transform;
            object route = Nested("ObjectivePointer", "WaypointPath");
            Set(route, "id", "Canteen");
            Set(route, "waypoints", new[] { destination });
            Array routes = Array.CreateInstance(route.GetType(), 1);
            routes.SetValue(route, 0);
            Set(pointer, "paths", routes);
            Call(pointer, "StartPath", "Canteen");

            Set(route, "waypoints", Array.Empty<Transform>());
            Call(pointer, "ReachWaypoint", "Canteen", 0);
            Assert.That(Get(pointer, "currentTarget"), Is.SameAs(destination));
            Assert.That(Get(pointer, "IsActive"), Is.True);
        }

        [Test]
        public void GuidanceArrowStaysLevelWhenCameraLooksUpAndTargetIsOnAnotherFloor()
        {
            Component pointer = Component("ObjectivePointer");
            Transform player = Object("Player orientation").transform;
            Transform arrow = Object("Guidance arrow").transform;
            Transform target = Object("Upper floor objective").transform;
            Camera camera = Object("Player camera").AddComponent<Camera>();
            player.rotation = Quaternion.Euler(0f, 90f, 0f);
            camera.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            camera.transform.position = new Vector3(4f, 2f, 5f);
            target.position = new Vector3(8f, 15f, 10f);
            Set(pointer, "player", player);
            Set(pointer, "arrowObject", arrow);
            Set(pointer, "cam", camera);
            Set(pointer, "forwardOffset", 2f);
            Set(pointer, "heightOffset", 1f);

            Call(pointer, "SetTarget", target);
            Call(pointer, "Update");

            Assert.That(arrow.gameObject.activeSelf, Is.True);
            Assert.That(Vector3.Distance(arrow.position, new Vector3(6f, 3f, 5f)), Is.LessThan(0.001f));
            Assert.That(arrow.forward.y, Is.EqualTo(0f).Within(0.001f));
            Assert.That(Vector3.Angle(arrow.forward, new Vector3(2f, 0f, 5f)), Is.LessThan(0.1f));

            Call(pointer, "ClearTarget");
            Call(pointer, "Update");
            Assert.That(arrow.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void GuidanceAutomaticallyAdvancesOnlyWhenPlayerReachesWaypointInThreeDimensions()
        {
            Component pointer = Component("ObjectivePointer");
            Transform player = Object("Player").transform;
            Transform arrow = Object("Arrow").transform;
            Transform stairs = Object("Stairs").transform;
            Transform destination = Object("Destination").transform;
            stairs.position = new Vector3(4f, 3f, 0f);
            destination.position = new Vector3(8f, 3f, 0f);
            object path = Nested("ObjectivePointer", "WaypointPath");
            Set(path, "id", "Upstairs");
            Set(path, "waypoints", new[] { stairs, destination });
            Array paths = Array.CreateInstance(path.GetType(), 1);
            paths.SetValue(path, 0);
            Set(pointer, "paths", paths);
            Set(pointer, "waypointArrivalDistance", 1f);
            Call(pointer, "SetPlayer", player);
            Call(pointer, "SetArrowObject", arrow);
            Call(pointer, "StartPath", 0);

            player.position = new Vector3(4f, 0f, 0f);
            Call(pointer, "Update");
            Assert.That(Get(pointer, "currentTarget"), Is.SameAs(stairs));

            player.position = stairs.position;
            Call(pointer, "Update");
            Assert.That(Get(pointer, "currentTarget"), Is.SameAs(destination));
            Assert.That(arrow.gameObject.activeSelf, Is.True);

            player.position = destination.position;
            Call(pointer, "Update");
            Assert.That(Get(pointer, "IsActive"), Is.False);
            Assert.That(Get(pointer, "currentTarget"), Is.Null);
            Assert.That(arrow.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void GuidanceHidesWhenCameraHasNoHorizontalHeadingOrTargetIsDirectlyAboveArrow()
        {
            Component pointer = Component("ObjectivePointer");
            Camera camera = Object("Camera").AddComponent<Camera>();
            Transform arrow = Object("Arrow").transform;
            Transform target = Object("Target").transform;
            Call(pointer, "SetCamera", camera);
            Call(pointer, "SetArrowObject", arrow);
            Set(pointer, "forwardOffset", 2f);
            Call(pointer, "SetTarget", target);
            camera.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            Call(pointer, "Update");
            Assert.That(arrow.gameObject.activeSelf, Is.False);

            camera.transform.rotation = Quaternion.identity;
            target.position = new Vector3(0f, 5f, 2f);
            Call(pointer, "Update");
            Assert.That(arrow.gameObject.activeSelf, Is.False);

            target.position += Vector3.right;
            Call(pointer, "Update");
            Assert.That(arrow.gameObject.activeSelf, Is.True);
            Assert.That(Vector3.Angle(arrow.forward, Vector3.right), Is.LessThan(0.1f));
        }

        [Test]
        public void GuidanceTriggerOnlyAdvancesForEligibleLocalCollider()
        {
            Component pointer = Component("ObjectivePointer");
            object path = Nested("ObjectivePointer", "WaypointPath");
            Transform[] points = { Object("First waypoint").transform, Object("Second waypoint").transform };
            Set(path, "id", "Canteen");
            Set(path, "waypoints", points);
            Array paths = Array.CreateInstance(path.GetType(), 1);
            paths.SetValue(path, 0);
            Set(pointer, "paths", paths);
            Component trigger = Component("WaypointTrigger");
            Set(trigger, "pathId", "Canteen");
            Set(trigger, "waypointIndex", 0);
            GameObject player = Object("Player body");
            var collider = player.AddComponent<BoxCollider>();
            Type viewType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Pun.PhotonView")).Single(type => type != null);
            Component view = player.AddComponent(viewType);
            Type pointerType = pointer.GetType();
            object previous = Get(pointerType, "Instance");
            Set(pointerType, "<Instance>k__BackingField", pointer);
            try
            {
                Root.SetActive(true);
                Set(view, "<IsMine>k__BackingField", false);
                Call(pointer, "StartPath", "Canteen");
                Call(trigger, "OnTriggerEnter", collider);
                Assert.That(Get(pointer, "currentTarget"), Is.SameAs(points[0]));

                player.tag = "Player";
                Call(trigger, "OnTriggerEnter", collider);
                Assert.That(Get(pointer, "currentTarget"), Is.SameAs(points[0]));

                Set(view, "<IsMine>k__BackingField", true);
                Call(trigger, "OnTriggerEnter", collider);
                Assert.That(Get(pointer, "currentTarget"), Is.SameAs(points[1]));
            }
            finally
            {
                Set(pointerType, "<Instance>k__BackingField", previous);
            }
        }

        [Test]
        public void InventoryAndCluesDeduplicateAndCluesCanReset()
        {
            Component inventory = Component("InventorySystem");
            Call(inventory, "AddItem", "Synthetic key"); Call(inventory, "AddItem", "Synthetic key");
            Assert.That(Call(inventory, "HasItem", "Synthetic key"), Is.True);
            Assert.That(Call(inventory, "HasItem", "Other key"), Is.False);
            Assert.That((IEnumerable)Call(inventory, "GetAllItems"), Is.EquivalentTo(new[] { "Synthetic key" }));
            Component clues = Component("ClueSystem");
            Assert.That(Call(clues, "AddClue", ""), Is.False);
            Assert.That(Call(clues, "AddClue", "synthetic-clue"), Is.True);
            Assert.That(Call(clues, "AddClue", "synthetic-clue"), Is.False);
            Call(clues, "ClearAllClues"); Assert.That(Call(clues, "HasClue", "synthetic-clue"), Is.False);
        }
    }

    public class CardPanelTestRaycaster : BaseRaycaster
    {
        public GameObject Hit { get; set; }
        public override Camera eventCamera => null;

        public override void Raycast(PointerEventData eventData, System.Collections.Generic.List<RaycastResult> results)
        {
            results.Add(new RaycastResult { gameObject = Hit, module = this });
        }
    }
}
