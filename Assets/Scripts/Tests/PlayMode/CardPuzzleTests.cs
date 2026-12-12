using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace SGH.Tests
{
    public class CardPuzzleTests : GameTestFixture
    {
        private object savedState;
        private object savedSlots;
        private Component state;

        [SetUp]
        public void ConfigureIsolatedPuzzleState()
        {
            savedState = Get(RuntimeType("PuzzleStateManager"), "Instance");
            savedSlots = Get(RuntimeType("DropSlot"), "allDropSlots");
            Set(RuntimeType("DropSlot"), "allDropSlots", Activator.CreateInstance(savedSlots.GetType()));
            state = Component("PuzzleStateManager");
            // Do not activate the persistent network manager. Only the validators need it.
            Set(RuntimeType("PuzzleStateManager"), "Instance", state);
        }

        [TearDown]
        public void RestorePuzzleState()
        {
            Set(RuntimeType("PuzzleStateManager"), "Instance", savedState);
            Set(RuntimeType("DropSlot"), "allDropSlots", savedSlots);
            Time.timeScale = 1f;
        }

        private void Stage(int value)
        {
            Set(state, "CurrentStage", Enum.ToObject(RuntimeType("PuzzleStateManager+PuzzleStage"), value));
        }

        private Component Card(Component slot, string answer)
        {
            GameObject go = Object("Card");
            go.transform.SetParent(slot.transform, false);
            go.AddComponent<Image>(); go.AddComponent<CanvasGroup>();
            Component card = go.AddComponent(RuntimeType("DraggableCard"));
            Set(card, "symptomName", answer); Set(card, "stepName", answer); Set(card, "lapsesAnswer", answer);
            Call(card, "Awake");
            return card;
        }

        private Component Slot(string type, string answer, bool filled = true)
        {
            Component slot = Component(type);
            ((IList)Get(RuntimeType("DropSlot"), "allDropSlots")).Add(slot);
            if (type == "Activity1DropSlot" || type == "Activity1_2DropSlot")
                Set(slot, "correctAnswers", new System.Collections.Generic.List<string> { answer });
            else if (type == "Activity2DropSlot" || type == "Activity6DropSlot") Set(slot, "stepName", answer);
            if (filled) Card(slot, answer);
            return slot;
        }

        private void EnableValidator(Component manager)
        {
            // Enable the validator alone; its parent stays inactive until dependencies are ready.
            manager.transform.SetParent(null);
            manager.gameObject.SetActive(true);
        }

        [UnityTest]
        public IEnumerator ActivityTwoDragFinalizerPreservesAnAcceptedDropAndReturnsAnOutsideDrop()
        {
            GameObject canvasObject = Object("Card drag canvas");
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            GameObject tray = Object("Card tray");
            tray.transform.SetParent(canvas.transform, false);
            Component origin = Slot("Activity2DropSlot", "synthetic", false);
            origin.transform.SetParent(tray.transform, false);
            Component destination = Slot("Activity2DropSlot", "synthetic", false);
            destination.transform.SetParent(canvas.transform, false);
            Component card = Card(origin, "synthetic");
            Set(card, "canvas", canvas);
            Set(card, "panel1GridLayout", tray.transform);
            Set(card, "cardBehavior", Enum.Parse(Get(card, "cardBehavior").GetType(), "Activity2"));
            var group = card.GetComponent<CanvasGroup>();
            EventSystem eventSystem = Object("Card event system").AddComponent<EventSystem>();
            var pointer = new PointerEventData(eventSystem)
            {
                position = new Vector2(140f, 180f),
                pointerDrag = card.gameObject
            };
            Root.SetActive(true);
            yield return null;

            Call(card, "OnBeginDrag", pointer);
            Assert.That(card.transform.parent, Is.SameAs(canvas.transform));
            Assert.That(group.blocksRaycasts, Is.False);
            pointer.position += new Vector2(25f, 15f);
            Call(card, "OnDrag", pointer);
            Call(card, "OnEndDrag", pointer);
            Call(destination, "OnDrop", pointer);
            yield return null;
            yield return null;

            Assert.That(card.transform.parent, Is.SameAs(destination.transform));
            Assert.That(group.interactable && group.blocksRaycasts, Is.True);

            Call(card, "OnBeginDrag", pointer);
            Call(card, "OnEndDrag", pointer);
            yield return null;
            yield return null;

            Assert.That(card.transform.parent, Is.SameAs(tray.transform));
            Assert.That(group.interactable && group.blocksRaycasts, Is.True);
        }

        [TestCase("Default", false)]
        [TestCase("Activity1", true)]
        [TestCase("Activity1_2", false)]
        [TestCase("Activity6", false)]
        [TestCase("Activity9", false)]
        public void OutsideDropRestoresTheDestinationForEachCardBehavior(string behavior, bool returnsToOrigin)
        {
            GameObject canvasObject = Object("Card drag layer");
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            GameObject tray = Object("Card tray");
            tray.transform.SetParent(canvas.transform, false);
            Component origin = Slot("Activity2DropSlot", "synthetic", false);
            origin.transform.SetParent(tray.transform, false);
            Component card = Card(origin, "synthetic");
            Set(card, "canvas", canvas);
            Set(card, "trueHome", tray.transform);
            Set(card, "panel1GridLayout", tray.transform);
            Set(card, "cardBehavior", Enum.Parse(Get(card, "cardBehavior").GetType(), behavior));
            Object("Event system").AddComponent<EventSystem>();
            var rect = (RectTransform)card.transform;
            var position = new Vector2(25f, -15f);
            rect.anchoredPosition = position;
            Call(card, "RecordDragOrigin");
            Set(card, "lastSlotOrParent", origin.transform);
            rect.SetParent(canvas.transform, false);
            card.GetComponent<Image>().color = Color.red;
            Root.SetActive(true);

            Call(card, "HandleUnacceptedEndDrag");

            Assert.That(rect.parent, Is.SameAs(returnsToOrigin ? origin.transform : tray.transform));
            Assert.That(rect.anchoredPosition, Is.EqualTo(returnsToOrigin ? position : new Vector2(100f, -100f)));
            Assert.That(card.GetComponent<Image>().color, Is.EqualTo(Color.white));
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(false, false)]
        public void OccupiedGenericSlotReturnsCardToAnAvailableTray(bool firstPageVisible, bool trayHasSpace)
        {
            Transform firstPage = Object("First page").transform;
            Transform secondPage = Object("Second page").transform;
            Transform home = Object("Home tray").transform;
            Transform space = Object("Tray position").transform;
            space.SetParent(home, false);
            if (!trayHasSpace)
                Card(space, "Stored card");
            Component card = Card(home, "Returning card");
            Component target = Slot("DropSlot", "Occupied", true);
            Set(card, "panel1GridLayout", firstPage);
            Set(card, "panel2GridLayout", secondPage);
            Set(card, "trueHome", home);
            firstPage.gameObject.SetActive(firstPageVisible);
            var occupyingCard = target.transform.GetChild(0);
            card.transform.SetParent(Root.transform, false);

            Call(target, "CompleteDeferredDrop", card);

            Assert.That(card.transform.parent, Is.SameAs(firstPageVisible ? home : trayHasSpace ? space : secondPage));
            Assert.That(((RectTransform)card.transform).anchoredPosition, Is.EqualTo(new Vector2(100f, -100f)));
            Assert.That(target.transform.childCount, Is.EqualTo(1));
            Assert.That(target.transform.GetChild(0), Is.SameAs(occupyingCard));
        }

        [TestCase("Activity2", true)]
        [TestCase("Activity6", true)]
        [TestCase("Default", false)]
        public void CardWithoutRecordedOriginReturnsToItsConfiguredTray(string behavior, bool useFirstPage)
        {
            Transform home = Object("Home tray").transform;
            Transform firstPage = Object("First page").transform;
            Component card = Card(home, "Unplaced card");
            Set(card, "panel1GridLayout", firstPage);
            Set(card, "cardBehavior", Enum.Parse(Get(card, "cardBehavior").GetType(), behavior));
            card.transform.SetParent(Root.transform, false);

            Call(card, "RevertToDragOrigin");

            Assert.That(card.transform.parent, Is.SameAs(useFirstPage ? firstPage : home));
            Assert.That(((RectTransform)card.transform).anchoredPosition, Is.EqualTo(new Vector2(100f, -100f)));
        }

        public enum OwnershipOutcome { Denied, Granted, GrantedWithOccupiedSlot }

        private static readonly OwnershipOutcome[] OwnershipOutcomes =
        {
            OwnershipOutcome.Denied, OwnershipOutcome.Granted, OwnershipOutcome.GrantedWithOccupiedSlot
        };

        [UnityTest]
        public IEnumerator OwnershipResultResolvesTheDeferredDrop(
            [ValueSource(nameof(OwnershipOutcomes))] OwnershipOutcome outcome)
        {
            Canvas canvas = Object("Card drag canvas").AddComponent<Canvas>();
            Component origin = Slot("Activity2DropSlot", "synthetic", false);
            Component target = Slot("Activity2DropSlot", "synthetic", false);
            Component card = Card(origin, "synthetic");
            Type viewType = card.GetType().GetField("pv", Members).FieldType;
            Component view = card.gameObject.AddComponent(viewType);
            Set(card, "canvas", canvas);
            Root.SetActive(true);
            yield return null;

            Set(view, "<IsMine>k__BackingField", false);
            var rect = (RectTransform)card.transform;
            var position = new Vector2(17f, -21f);
            rect.anchoredPosition = position;
            Call(card, "RecordDragOrigin");
            rect.SetParent(canvas.transform, false);
            Set(card, "isDraggingLocal", true);
            Set(card, "waitingForOwnership", true);
            Call(card, "OnEndDrag", new object[] { null });
            Assert.That(Call(card, "QueueDropUntilOwnershipTransferred", target), Is.True);
            yield return null;
            yield return null;
            Assert.That(rect.parent, Is.SameAs(canvas.transform));

            Component occupyingCard = outcome == OwnershipOutcome.GrantedWithOccupiedSlot
                ? Card(target, "another player's card") : null;
            if (outcome != OwnershipOutcome.Denied)
            {
                Set(view, "<IsMine>k__BackingField", true);
                Call(card, "OnOwnershipTransfered", view, null);
            }
            else
            {
                Call(card, "OnOwnershipTransferFailed", view, null);
            }
            yield return null;
            yield return null;

            bool accepted = outcome == OwnershipOutcome.Granted;
            Assert.That(rect.parent, Is.SameAs(accepted ? target.transform : origin.transform));
            Assert.That(rect.anchoredPosition, Is.EqualTo(accepted ? Vector2.zero : position));
            Assert.That(target.transform.childCount, Is.EqualTo(outcome == OwnershipOutcome.Denied ? 0 : 1));
            if (occupyingCard != null)
                Assert.That(target.transform.GetChild(0), Is.SameAs(occupyingCard.transform));
            Assert.That(Get(card, "pendingDropSlot"), Is.Null);
            Assert.That(card.GetComponent<CanvasGroup>().blocksRaycasts, Is.True);
        }

        [UnityTest]
        public IEnumerator GridTrayDisplaysShuffledOrderAfterLayoutAndReset()
        {
            GameObject tray = Object("Grid tray");
            var layout = tray.AddComponent<GridLayoutGroup>();
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 2;
            var firstCard = (RectTransform)Card(tray.transform, "first").transform;
            var secondCard = (RectTransform)Card(tray.transform, "second").transform;
            tray.AddComponent(RuntimeType("DraggableCardShuffler"));

            try
            {
                tray.transform.SetParent(null, false);
                yield return null;
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)tray.transform);
                Assert.That(secondCard.anchoredPosition.x, Is.LessThan(firstCard.anchoredPosition.x));

                secondCard.SetParent(Root.transform, false);
                Call(secondCard.GetComponent(RuntimeType("DraggableCard")), "ResetCard");
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)tray.transform);
                Assert.That(secondCard.anchoredPosition.x, Is.LessThan(firstCard.anchoredPosition.x));

                firstCard.SetParent(Root.transform, false);
                Call(firstCard.GetComponent(RuntimeType("DraggableCard")), "ResetCard");
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)tray.transform);
                Assert.That(firstCard.GetSiblingIndex(), Is.EqualTo(1));
                Assert.That(secondCard.anchoredPosition.x, Is.LessThan(firstCard.anchoredPosition.x));
            }
            finally
            {
                tray.transform.SetParent(Root.transform, false);
            }
        }

        [UnityTest]
        public IEnumerator TrayWithOneCardKeepsItsAuthoredPositionAndIgnoresDecoration()
        {
            GameObject tray = Object("Single card tray");
            var card = (RectTransform)Card(tray.transform, "only card").transform;
            var decoration = (RectTransform)Object("Tray decoration").transform;
            decoration.SetParent(tray.transform, false);
            var cardPosition = new Vector2(40f, -60f);
            var decorationPosition = new Vector2(200f, -60f);
            card.anchoredPosition = cardPosition;
            decoration.anchoredPosition = decorationPosition;
            tray.AddComponent(RuntimeType("DraggableCardShuffler"));

            try
            {
                tray.transform.SetParent(null, false);
                yield return null;
                Assert.That(card.anchoredPosition, Is.EqualTo(cardPosition));
                Assert.That(decoration.anchoredPosition, Is.EqualTo(decorationPosition));
            }
            finally
            {
                tray.transform.SetParent(Root.transform, false);
            }
        }

        [UnityTest]
        public IEnumerator RoomSeedDeterminesCardPositionsWithoutMovingDecoration()
        {
            Type network = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Pun.PhotonNetwork")).First(type => type != null);
            Assert.That(Get(network, "IsConnected"), Is.False);
            var offlineMode = network.GetProperty("OfflineMode");
            bool savedOffline = (bool)Get(network, "OfflineMode");
            GameObject tray = Object("Room card tray");
            var first = (RectTransform)Card(tray.transform, "first").transform;
            var second = (RectTransform)Card(tray.transform, "second").transform;
            var third = (RectTransform)Card(tray.transform, "third").transform;
            var decoration = (RectTransform)Object("Room tray decoration").transform;
            decoration.SetParent(tray.transform, false);
            first.anchoredPosition = new Vector2(10f, 0f);
            second.anchoredPosition = new Vector2(20f, 0f);
            third.anchoredPosition = new Vector2(30f, 0f);
            decoration.anchoredPosition = new Vector2(40f, 0f);
            Type shuffler = RuntimeType("DraggableCardShuffler");
            tray.AddComponent(shuffler);

            try
            {
                offlineMode.SetValue(null, true);
                Assert.That(Call(network, "CreateRoom", "synthetic-card-seed", null, null, null), Is.True);
                yield return null;
                var properties = (IDictionary)Get(Get(network, "CurrentRoom"), "CustomProperties");
                properties[Get(shuffler, "RoomSeedKey")] = 1;
                tray.transform.SetParent(null, false);
                yield return null;

                Assert.That(first.anchoredPosition.x, Is.EqualTo(30f));
                Assert.That(second.anchoredPosition.x, Is.EqualTo(10f));
                Assert.That(third.anchoredPosition.x, Is.EqualTo(20f));
                Assert.That(decoration.anchoredPosition, Is.EqualTo(new Vector2(40f, 0f)));
            }
            finally
            {
                tray.transform.SetParent(Root.transform, false);
                if ((bool)Get(network, "InRoom"))
                    Call(network, "LeaveRoom", false);
                offlineMode.SetValue(null, savedOffline);
            }
        }

        [UnityTest]
        public IEnumerator ShuffledTrayKeepsItsOrderOnReopenAndReset()
        {
            GameObject tray = Object("Card tray");
            var firstCard = (RectTransform)Card(tray.transform, "first").transform;
            var secondCard = (RectTransform)Card(tray.transform, "second").transform;
            Vector2 firstPosition = new Vector2(50f, -75f);
            Vector2 secondPosition = new Vector2(250f, -75f);
            firstCard.anchoredPosition = firstPosition;
            secondCard.anchoredPosition = secondPosition;
            tray.AddComponent(RuntimeType("DraggableCardShuffler"));

            try
            {
                tray.transform.SetParent(null, false);
                yield return null;

                Assert.That(firstCard.anchoredPosition, Is.EqualTo(secondPosition));
                Assert.That(secondCard.anchoredPosition, Is.EqualTo(firstPosition));

                tray.SetActive(false);
                tray.SetActive(true);
                Assert.That(firstCard.anchoredPosition, Is.EqualTo(secondPosition));

                firstCard.SetParent(Root.transform, false);
                Call(firstCard.GetComponent(RuntimeType("DraggableCard")), "ResetCard");
                Assert.That(firstCard.parent, Is.SameAs(tray.transform));
                Assert.That(firstCard.anchoredPosition, Is.EqualTo(secondPosition));
            }
            finally
            {
                tray.transform.SetParent(Root.transform, false);
            }
        }

        [UnityTest]
        public IEnumerator ResetFlippedSymptomsCardRestoresFrontAndOriginalPosition()
        {
            Component origin = Slot("Activity1DropSlot", "synthetic", false);
            Component destination = Slot("Activity1DropSlot", "synthetic", false);
            Component card = Card(origin, "synthetic");
            Image image = card.GetComponent<Image>();
            var texture = new Texture2D(4, 2);
            Sprite front = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f);
            Sprite back = Sprite.Create(texture, new Rect(2, 0, 2, 2), Vector2.one * 0.5f);
            var originalPosition = new Vector3(13f, 9f, 0f);
            Set(card, "cardBehavior", Enum.Parse(Get(card, "cardBehavior").GetType(), "Activity1"));
            Set(card, "frontSprite", front);
            Set(card, "backSprite", back);
            Set(card, "originalParent", origin.transform);
            Set(card, "originalAnchoredPosition", originalPosition);
            try
            {
                card.transform.SetParent(destination.transform, false);
                card.transform.position = new Vector3(-10f, 16f, 0f);
                Call(card, "ShowBack");
                Assert.That(image.sprite, Is.SameAs(back));
                Assert.That(Get(card, "isFlipped"), Is.True);
                Call(card, "SetCardColorAndSync", Color.red);
                Call(card, "MarkAcceptedThisDrag");

                Call(card, "ResetCard");

                Assert.That(card.transform.parent, Is.SameAs(origin.transform));
                Assert.That(((RectTransform)card.transform).anchoredPosition3D, Is.EqualTo(originalPosition));
                Assert.That(image.sprite, Is.SameAs(front));
                Assert.That(image.color, Is.EqualTo(Color.white));
                Assert.That(Get(card, "isFlipped"), Is.False);
                Assert.That(Get(card, "acceptedThisDrag"), Is.False);
            }
            finally
            {
                UnityEngine.Object.Destroy(front);
                UnityEngine.Object.Destroy(back);
                UnityEngine.Object.Destroy(texture);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator TimerExpiryRestoresOnlyTheMatchingActivityCards()
        {
            Component home = Object("Symptoms tray").transform;
            Component otherHome = Object("Separate activity tray").transform;
            Component symptoms = Card(home, "synthetic symptom");
            Component other = Card(otherHome, "synthetic palette card");
            Type behavior = Get(symptoms, "cardBehavior").GetType();
            Set(symptoms, "cardBehavior", Enum.Parse(behavior, "Activity1"));
            Set(other, "cardBehavior", Enum.Parse(behavior, "Activity1_2"));
            Component slot = Slot("Activity1DropSlot", "synthetic symptom", false);
            state.gameObject.SetActive(false);
            Root.SetActive(true);
            yield return null;

            Vector3 homePosition = symptoms.transform.position;
            symptoms.transform.SetParent(slot.transform, false);
            symptoms.transform.position += Vector3.right * 5f;
            symptoms.GetComponent<Image>().color = Color.red;
            other.GetComponent<Image>().color = Color.blue;

            Stage(0);
            Call(state, "OnTimerExpired");
            Assert.That(symptoms.transform.parent, Is.SameAs(slot.transform));
            Assert.That(symptoms.GetComponent<Image>().color, Is.EqualTo(Color.red));

            Stage(1);
            Call(state, "OnTimerExpired");

            Assert.That(slot.transform.childCount, Is.Zero);
            Assert.That(symptoms.transform.parent, Is.SameAs(home));
            Assert.That(symptoms.transform.position, Is.EqualTo(homePosition));
            Assert.That(symptoms.GetComponent<Image>().color, Is.EqualTo(Color.white));
            Assert.That(other.transform.parent, Is.SameAs(otherHome));
            Assert.That(other.GetComponent<Image>().color, Is.EqualTo(Color.blue));

            Vector3 otherHomePosition = other.transform.position;
            other.transform.SetParent(slot.transform, false);
            other.transform.position += Vector3.up * 5f;
            symptoms.GetComponent<Image>().color = Color.red;
            Stage(2);
            Call(state, "OnTimerExpired");

            Assert.That(slot.transform.childCount, Is.Zero);
            Assert.That(other.transform.parent, Is.SameAs(otherHome));
            Assert.That(other.transform.position, Is.EqualTo(otherHomePosition));
            Assert.That(other.GetComponent<Image>().color, Is.EqualTo(Color.white));
            Assert.That(symptoms.transform.parent, Is.SameAs(home));
            Assert.That(symptoms.GetComponent<Image>().color, Is.EqualTo(Color.red));
        }

        [UnityTest]
        public IEnumerator MultipartTimeoutReturnsActiveCardToItsTray(
            [ValueSource(nameof(MultipartCardStages))] int stage)
        {
            (string behavior, string slotType) = stage switch
            {
                4 => ("Activity2", "Activity2DropSlot"),
                10 => ("Activity6", "Activity6DropSlot"),
                _ => ("Activity9", "Activity9DropSlot")
            };
            Stage(stage);
            state.gameObject.SetActive(false);
            if (stage == 4)
            {
                Component manager = Component("Activity2PuzzleManager");
                Set(manager, "input1", Input("15"));
                Set(manager, "input2", Input("4"));
                Set(state, "activity2PuzzleManager", manager);
            }

            Transform tray = Object("Card tray").transform;
            Component slot = Slot(slotType, "synthetic step", false);
            Component card = Card(tray, "synthetic step");
            Set(card, "cardBehavior", Enum.Parse(Get(card, "cardBehavior").GetType(), behavior));
            var rect = (RectTransform)card.transform;
            var homePosition = new Vector2(24f, -32f);
            rect.anchoredPosition = homePosition;
            Root.SetActive(true);
            yield return null;
            Call(card, "ApplyLayoutState", slot.transform, Vector2.zero, Vector2.one);
            card.GetComponent<Image>().color = Color.red;

            Call(state, "OnTimerExpired");

            Assert.That(slot.transform.childCount, Is.Zero);
            Assert.That(rect.parent, Is.SameAs(tray));
            Assert.That(rect.anchoredPosition, Is.EqualTo(homePosition));
            Assert.That(card.GetComponent<Image>().color, Is.EqualTo(Color.white));
            Assert.That(Convert.ToInt32(Get(state, "CurrentStage")), Is.EqualTo(stage));
        }

        private static readonly int[] MultipartCardStages = { 4, 10, 11 };

        [UnityTest]
        public IEnumerator SymptomsRequireEveryRegisteredSlotAndRejectWrongOrMissingCard()
        {
            Stage(1);
            Component manager = Component("SymptomsCardManager");
            Component first = Slot("Activity1DropSlot", "sweating");
            Component second = Slot("Activity1DropSlot", "shaking", false);
            EnableValidator(manager);
            try
            {
                Assert.That(Call(manager, "IsSolved"), Is.False);
                Component card = Card(second, "wrong");
                Assert.That(Call(manager, "IsSolved"), Is.False);
                Set(card, "symptomName", "shaking");
                Assert.That(Call(manager, "IsSolved"), Is.True);
                Assert.That(first.transform.childCount, Is.GreaterThan(0));
                yield return null;
            }
            finally { UnityEngine.Object.DestroyImmediate(manager.gameObject); }
        }

        [UnityTest]
        public IEnumerator PaletteThresholdCountsOnlyFirstCorrectCardPerSlot()
        {
            Stage(2);
            Component manager = Component("BearCardManager"); Set(manager, "required", 10);
            for (int i = 0; i < 9; i++) Slot("Activity1_2DropSlot", "symptom " + i);
            Component last = Slot("Activity1_2DropSlot", "last", false);
            EnableValidator(manager);
            try
            {
                Assert.That(Call(manager, "IsSolved"), Is.False);
                Card(last, "last");
                Assert.That(Call(manager, "IsSolved"), Is.True);
                Slot("Activity1_2DropSlot", "extra", false);
                Assert.That(Call(manager, "IsSolved"), Is.True, "Palette uses a threshold rather than all slots");
                yield return null;
            }
            finally { UnityEngine.Object.DestroyImmediate(manager.gameObject); }
        }

        [UnityTest]
        public IEnumerator SurvivalCardsRequireTwentyAndPartTwoDoesNotCompleteFromPartOne()
        {
            Stage(4);
            Component manager = Component("Activity2PuzzleManager"); Set(manager, "required", 20);
            GameObject part1 = Object("Part 1"), part2 = Object("Part 2"); part2.SetActive(false);
            Set(manager, "panel1", part1); Set(manager, "panel2", part2);
            Set(manager, "input1", Input("15")); Set(manager, "input2", Input("4"));
            for (int i = 0; i < 19; i++) Slot("Activity2DropSlot", "Step " + i);
            EnableValidator(manager);
            try
            {
                Assert.That(Call(manager, "SubmitActivity2Stage").ToString(), Is.EqualTo("Incorrect"));
                Slot("Activity2DropSlot", "last");
                Assert.That(Call(manager, "SubmitActivity2Stage").ToString(), Is.EqualTo("Advanced"));
                Assert.That(Get(manager, "CurrentPart"), Is.EqualTo(1));
                Set(state, "activity2PuzzleManager", manager);
                Call(state, "RPC_Activity2GoToPart2");
                Assert.That(part1.activeSelf, Is.False); Assert.That(part2.activeSelf, Is.True);
                Assert.That(Call(manager, "SubmitActivity2Stage").ToString(), Is.EqualTo("Completed"));
                Set(state, "Puzzle4Panel1", part1);
                Set(state, "Puzzle4Panel2", part2);
                Call(state, "OnTimerExpired");
                Assert.That(Get(manager, "CurrentPart"), Is.EqualTo(1));
                Assert.That(part1.activeSelf, Is.True);
                Assert.That(part2.activeSelf, Is.False);
                yield return null;
            }
            finally { UnityEngine.Object.DestroyImmediate(manager.gameObject); }
        }

        [UnityTest]
        public IEnumerator InsulinRequiresNineCorrectCardsAndResetRestoresSyringePage()
        {
            Component manager = Component("InsulinPuzzleManager"); Set(manager, "required", 9);
            GameObject part1 = Object("Part 1"), part2 = Object("Part 2");
            Set(manager, "panel1", part1); Set(manager, "panel2", part2);
            Set(manager, "syringeDropdown", Dropdown(1));
            for (int i = 0; i < 8; i++) Slot("Activity6DropSlot", "Step " + i);
            EnableValidator(manager);
            try
            {
                Assert.That(Call(manager, "IsSolved"), Is.False);
                Slot("Activity6DropSlot", "last");
                Assert.That(Call(manager, "IsSolved"), Is.True);
                Stage(10);
                Set(state, "insulinPuzzleManager", manager);
                Call(state, "BroadcastInsulinPart2Transition");
                Assert.That(Get(manager, "CurrentPart"), Is.EqualTo(2));
                Call(state, "OnTimerExpired");
                Assert.That(Get(manager, "CurrentPart"), Is.EqualTo(1));
                Assert.That(part1.activeSelf, Is.True); Assert.That(part2.activeSelf, Is.False);
                yield return null;
            }
            finally { UnityEngine.Object.DestroyImmediate(manager.gameObject); }
        }

        [UnityTest]
        public IEnumerator LapsesStoreFiveAnswersThenRequireFourLinkedMatches()
        {
            Component manager = Component("DeathLapsesManager");
            Set(manager, "requiredAnswer1", 5); Set(manager, "requiredAnswer2", 4);
            Set(manager, "answer2Cards", Object("Part2Cards")); Set(manager, "answer2Slots", Object("Part2Slots"));
            var first = new System.Collections.Generic.List<Component>();
            for (int i = 0; i < 5; i++)
            {
                Component slot = Slot("Activity9DropSlot", " Answer " + i + " "); slot.tag = "Stage1Slot"; first.Add(slot);
            }
            EnableValidator(manager);
            try
            {
                Assert.That(Call(manager, "SubmitDeathLapsesStage").ToString(), Is.EqualTo("Advanced"));
                Assert.That(Get(first[0], "stage1Answer"), Is.EqualTo("answer 0"));
                Stage(11);
                Set(state, "deathLapsesManager", manager);
                Call(state, "RPC_DeathLapsesGoToStage2");
                Assert.That(Get(manager, "CurrentStage"), Is.EqualTo(2));
                Assert.That(Call(manager, "SubmitDeathLapsesStage").ToString(), Is.EqualTo("Incorrect"));
                for (int i = 0; i < 4; i++)
                {
                    Component slot = Slot("Activity9DropSlot", "ANSWER " + i); slot.tag = "Stage2Slot";
                    Set(slot, "linkedStage1Slot", first[i]);
                }
                Assert.That(Call(manager, "SubmitDeathLapsesStage").ToString(), Is.EqualTo("Completed"));
                Call(state, "OnTimerExpired");
                Assert.That(Get(manager, "CurrentStage"), Is.EqualTo(1));
                yield return null;
            }
            finally { UnityEngine.Object.DestroyImmediate(manager.gameObject); }
        }
    }
}
