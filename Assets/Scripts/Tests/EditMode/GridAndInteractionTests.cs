using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SGH.Tests
{
    public class GridAndInteractionTests : GameTestFixture
    {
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
            if (!expected) Assert.That((string)Call(manager, "GetWrongAnswerSnapshot"), Does.Contain("expected"));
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
            string snapshot = (string)Call(manager, "GetWrongAnswerSnapshot");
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
}
