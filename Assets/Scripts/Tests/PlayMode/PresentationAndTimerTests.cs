using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace SGH.Tests
{
    public class PresentationAndTimerTests : GameTestFixture
    {
        private float savedTimeScale;
        private CursorLockMode savedCursorLock;
        private bool savedCursorVisible;

        [SetUp]
        public void SavePresentationState()
        {
            savedTimeScale = Time.timeScale;
            savedCursorLock = Cursor.lockState;
            savedCursorVisible = Cursor.visible;
        }

        [TearDown]
        public void RestorePresentationState()
        {
            Time.timeScale = savedTimeScale;
            Cursor.lockState = savedCursorLock;
            Cursor.visible = savedCursorVisible;
        }

        [UnityTest]
        public IEnumerator PlayerTagTracksOwnerAndHidesOnlyForTheLocalAvatar()
        {
            Component display = Component("PlayerTagDisplay");
            Component view = (Component)Get(display, "photonView");
            var camera = Object("Tag camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(3f, 2f, -5f);
            Set(display, "targetCamera", camera);
            Root.SetActive(true);
            var label = (TextMeshPro)Get(display, "textMesh");
            Assert.That(label.text, Is.EqualTo("Player"));

            Type ownerType = view.GetType().GetProperty("Owner").PropertyType;
            object owner = Activator.CreateInstance(ownerType, Members, null,
                new object[] { " Synthetic player ", 7, false }, null);
            Set(view, "<Owner>k__BackingField", owner);
            Set(view, "<IsMine>k__BackingField", false);
            Call(display, "UpdateTagText");
            Call(display, "ApplyLocalVisibility");
            Assert.That(label.text, Is.EqualTo("Synthetic player"));
            Assert.That(label.enabled, Is.True);

            var properties = (IDictionary)Get(owner, "CustomProperties");
            properties["PlayerTag"] = " Synthetic teammate ";
            Call(display, "OnPlayerPropertiesUpdate", owner, properties);
            Assert.That(label.text, Is.EqualTo("Synthetic teammate"));
            display.transform.position = Vector3.right * 5f;
            Call(display, "LateUpdate");
            Assert.That(label.transform.position, Is.EqualTo(display.transform.position + (Vector3)Get(display, "resolvedOffset")));
            Assert.That(Vector3.Angle(label.transform.forward, label.transform.position - camera.transform.position), Is.LessThan(0.1f));

            Set(view, "<IsMine>k__BackingField", true);
            Call(display, "ApplyLocalVisibility");
            Assert.That(label.enabled, Is.False);
            UnityEngine.Object.Destroy(display.gameObject);
            yield return null;
            yield return null;
            Assert.That(label == null, Is.True);
        }

        [UnityTest]
        public IEnumerator PuzzleTriggerOpensAfterClueClosesAndFallsBackWhenClueIsMissing()
        {
            Component trigger = Component("PuzzleTrigger");
            Component clue = Component("ClueUI");
            Component flow = Component("PuzzleStateManager");
            GameObject puzzlePanel = Object("Puzzle panel");
            GameObject cluePanel = Object("Clue page");
            puzzlePanel.SetActive(false);
            cluePanel.SetActive(false);
            object stage = Enum.ToObject(RuntimeType("PuzzleStateManager+PuzzleStage"), 4);
            Set(flow, "CurrentStage", stage);
            ((IDictionary)Get(flow, "stagePanels"))[stage] = puzzlePanel;
            ((IDictionary)Get(clue, "_panels"))["fixture-clue"] = cluePanel;
            Set(trigger, "clueUI", clue);
            Set(trigger, "puzzleStateManager", flow);

            Call(trigger, "ShowClueLocalThenOpen", "fixture-clue", -1);
            Assert.That(cluePanel.activeSelf, Is.True);
            Assert.That(puzzlePanel.activeSelf, Is.False);
            Call(clue, "Hide", true);
            Assert.That(cluePanel.activeSelf, Is.False);
            Assert.That(puzzlePanel.activeSelf, Is.True);

            puzzlePanel.SetActive(false);
            Call(trigger, "RPC_ShowClueForAll", "fixture-clue", -1);
            Assert.That(cluePanel.activeSelf, Is.True);
            Assert.That(puzzlePanel.activeSelf, Is.False);
            Call(clue, "Hide", true);
            Assert.That(puzzlePanel.activeSelf, Is.True);

            puzzlePanel.SetActive(false);
            LogAssert.Expect(LogType.Warning, "[PuzzleTrigger] ClueUI missing or clue id not found: 'fixture-missing'");
            Call(trigger, "RPC_ShowClueForAll", "fixture-missing", -1);
            Assert.That(puzzlePanel.activeSelf, Is.True);
            Assert.That(cluePanel.activeSelf, Is.False);

            puzzlePanel.SetActive(false);
            Call(trigger, "ShowClueLocalThenOpen", "fixture-missing", -1);
            Assert.That(puzzlePanel.activeSelf, Is.True);
            puzzlePanel.SetActive(false);
            Call(trigger, "RPC_OpenPuzzle", -1);
            Assert.That(puzzlePanel.activeSelf, Is.True);

            LogAssert.Expect(LogType.Warning, "ClueUI: No panel found for id 'fixture-missing'.");
            Assert.That(Call(clue, "ShowById", "fixture-missing", null), Is.False);
            Assert.That(cluePanel.activeSelf, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BlockedPuzzleWarningReplacesEarlierMessageAndExpiresWhilePaused()
        {
            Component trigger = Component("PuzzleTrigger");
            Component flow = Component("PuzzleStateManager");
            flow.gameObject.SetActive(false);
            Set(flow, "CurrentStage", Enum.ToObject(RuntimeType("PuzzleStateManager+PuzzleStage"), 10));
            Set(trigger, "puzzleStateManager", flow);
            GameObject warning = Object("Puzzle warning");
            var message = Object("Warning text").AddComponent<TextMeshProUGUI>();
            message.transform.SetParent(warning.transform, false);
            Set(trigger, "alreadyPlayedImage", warning);
            Set(trigger, "warningMessage", message);
            Set(trigger, "showDuration", 0.1f);
            Root.SetActive(true);
            Assert.That(warning.activeSelf, Is.False);

            Time.timeScale = 0f;
            Call(trigger, "Interact");
            Assert.That(warning.activeSelf, Is.True);
            Assert.That(message.text, Is.EqualTo("Open the chestbox before starting the syringe puzzle."));
            Call(trigger, "ShowAlreadyPlayedUI", "You have already played this round.");
            Assert.That(message.text, Is.EqualTo("You have already played this round."));

            float deadline = Time.realtimeSinceStartup + 3f;
            while (warning.activeSelf && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(warning.activeSelf, Is.False);
            Assert.That(Time.timeScale, Is.Zero);
        }

        [UnityTest]
        public IEnumerator WordSearchResetRebuildsTheSameBoardAndClearsSelectedCells()
        {
            Component manager = Component("WordSearchManager");
            GameObject panel = Object("Word search grid");
            GameObject template = Object("Letter cell template");
            Component cell = template.AddComponent(RuntimeType("LetterCell"));
            Set(cell, "backgroundImage", template.AddComponent<Image>());
            var letter = Object("Letter text").AddComponent<TextMeshProUGUI>();
            letter.transform.SetParent(template.transform, false);
            Set(cell, "letterText", letter);
            Set(manager, "gridPanel", panel);
            Set(manager, "cellPrefab", template);
            Set(manager, "gridSize", 4);
            Call(manager, "ResetPuzzle");

            var original = (Array)Get(manager, "grid");
            var chosen = (Component)original.GetValue(1, 1);
            object originalLetter = Call(chosen, "GetLetter");
            Call(manager, "BeginDrag", chosen, 7);
            Assert.That(Get(chosen, "IsSelected"), Is.True);

            Call(manager, "ResetPuzzle");
            yield return null;

            var rebuilt = (Array)Get(manager, "grid");
            var replacement = (Component)rebuilt.GetValue(1, 1);
            Assert.That(chosen == null, Is.True);
            Assert.That(panel.transform.childCount, Is.EqualTo(16));
            Assert.That(Call(replacement, "GetLetter"), Is.EqualTo(originalLetter));
            Assert.That(Get(replacement, "IsSelected"), Is.False);
            Assert.That(Get(rebuilt.GetValue(0, 1), "IsPlayable"), Is.False);
            Assert.That(Get(manager, "isDragging"), Is.False);
        }

        [UnityTest]
        public IEnumerator RoomListCreatesSelectableRowsAndClearsRemovedSelection()
        {
            Component join = Component("JoinRoomManager");
            GameObject content = Object("Room rows");
            GameObject template = Object("Room row template");
            template.AddComponent<Text>();
            template.AddComponent<Button>();
            TMP_Text selected = Object("Room selection").AddComponent<TextMeshProUGUI>();
            TMP_Text feedback = Object("Join feedback").AddComponent<TextMeshProUGUI>();
            Set(join, "roomItemPrefab", template);
            Set(join, "contentPanel", content.transform);
            Set(join, "selectedRoomLabelText", selected);
            Set(join, "joinRoomFeedbackText", feedback);

            Type room = Get(join, "cachedRoomList").GetType().GetGenericArguments()[1];
            Type listType = typeof(System.Collections.Generic.List<>).MakeGenericType(room);
            ConstructorInfo constructor = room.GetConstructors(Members).Single();
            Type propertiesType = constructor.GetParameters()[1].ParameterType;
            var lobbyProperties = (IDictionary)Activator.CreateInstance(propertiesType);
            lobbyProperties["RoomPassword"] = "synthetic-room-code";
            var startedProperties = (IDictionary)Activator.CreateInstance(propertiesType);
            startedProperties["GameStarted"] = true;
            object lobbyRoom = constructor.Invoke(new object[] { "Synthetic lobby", lobbyProperties });
            object startedRoom = constructor.Invoke(new object[] { "Synthetic in progress", startedProperties });
            var updates = (IList)Activator.CreateInstance(listType);
            updates.Add(lobbyRoom);
            updates.Add(startedRoom);
            Call(join, "OnRoomListUpdate", updates);

            Text[] labels = content.GetComponentsInChildren<Text>(true);
            Assert.That(labels.Length, Is.EqualTo(2));
            labels.Single(label => label.text.StartsWith("Synthetic lobby")).GetComponent<Button>().onClick.Invoke();
            Assert.That(selected.text, Is.EqualTo("Selected Room: Synthetic lobby"));
            Call(join, "JoinSelectedRoom");
            Assert.That(feedback.text, Is.EqualTo("Incorrect password."));

            labels.Single(label => label.text == "Synthetic in progress (Rejoin game)").GetComponent<Button>().onClick.Invoke();
            Assert.That(feedback.text, Is.EqualTo("Only a player returning to this game can rejoin."));
            Set(startedRoom, "RemovedFromList", true);
            updates.Clear();
            updates.Add(startedRoom);
            Call(join, "OnRoomListUpdate", updates);
            yield return null;

            Assert.That(content.transform.childCount, Is.EqualTo(1));
            Assert.That(selected.text, Is.EqualTo("Selected Room: None"));
            Call(join, "JoinSelectedRoom");
            Assert.That(feedback.text, Is.EqualTo("Select a room first."));
        }

        [UnityTest]
        public IEnumerator MobileControlsAnchorAndClearPendingInputWhenDisabled()
        {
            object controls = Activator.CreateInstance(RuntimeType("MobilePlayerControls"), nonPublic: true);
            Canvas canvas = (Canvas)Get(controls, "canvas");
            RectTransform joystick = (RectTransform)Get(controls, "joystick");
            RectTransform thumb = (RectTransform)Get(controls, "thumb");
            Button interact = (Button)Get(controls, "interact");
            Sprite circle = (Sprite)Get(controls, "circle");
            Texture2D circleTexture = circle.texture;
            try
            {
                Assert.That(canvas.gameObject.activeSelf, Is.False);
                Assert.That(joystick.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(joystick.anchorMax, Is.EqualTo(Vector2.zero));
                var buttonRect = (RectTransform)interact.transform;
                Assert.That(buttonRect.anchorMin, Is.EqualTo(Vector2.right));
                Assert.That(buttonRect.anchorMax, Is.EqualTo(Vector2.right));
                Assert.That(joystick.GetComponent<Image>().sprite, Is.SameAs(circle));
                Assert.That(((Image)interact.targetGraphic).sprite, Is.SameAs(circle));
                Assert.That(circleTexture.GetPixel(0, 0).a, Is.Zero);
                Assert.That(circleTexture.GetPixel(64, 64).a, Is.EqualTo(1f));

                Call(controls, "ReadTouches", true);
                Assert.That(canvas.gameObject.activeSelf, Is.True);
                Call(controls, "SetInteractionAvailable", true);
                Assert.That(interact.gameObject.activeInHierarchy, Is.True);
                interact.onClick.Invoke();
                Assert.That(Call(controls, "ConsumeInteraction"), Is.True);
                Assert.That(Call(controls, "ConsumeInteraction"), Is.False);

                interact.onClick.Invoke();
                Call(controls, "ReadTouches", false);
                Assert.That(canvas.gameObject.activeSelf, Is.False);
                Assert.That(interact.gameObject.activeSelf, Is.False);
                Assert.That(Call(controls, "ConsumeInteraction"), Is.False);
                Assert.That(Get(controls, "Movement"), Is.EqualTo(Vector2.zero));
                Assert.That(Get(controls, "LookDelta"), Is.EqualTo(Vector2.zero));
                Assert.That(thumb.anchoredPosition, Is.EqualTo(Vector2.zero));
            }
            finally
            {
                Call(controls, "DestroyCanvas");
            }
            yield return null;
            Assert.That(canvas == null && circle == null && circleTexture == null, Is.True);
        }

        [UnityTest]
        public IEnumerator SharedPickupFallsBackToCaseInsensitiveClueImageLookup()
        {
            Component pickup = Component("PickupItem");
            Component clues = Component("ClueSystem");
            Component ui = Component("ClueUI");
            GameObject panel = Object("Detail panel");
            Image image = Object("Detail image").AddComponent<Image>();
            image.transform.SetParent(panel.transform, false);
            panel.SetActive(false);
            Set(ui, "detailPanelRoot", panel);
            Set(ui, "detailImage", image);
            Set(ui, "comics", Array.Empty<GameObject>());
            var texture = new Texture2D(2, 2);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f);
            object definition = Activator.CreateInstance(RuntimeType("ClueDef"));
            Set(definition, "id", "Ward Map");
            Set(definition, "fullImage", sprite);
            ((IList)Get(clues, "allClues")).Add(definition);
            Type uiType = ui.GetType();
            Type clueType = clues.GetType();
            object oldUi = Get(uiType, "Instance");
            object oldClues = Get(clueType, "Instance");
            Set(uiType, "Instance", null);
            Set(clueType, "Instance", clues);
            try
            {
                LogAssert.Expect(LogType.Warning, "[ClueSystem] ClueUI not present in scene.");
                Assert.That(Call(clues, "TryShowClueImageById", "ward map"), Is.False);
                Set(uiType, "Instance", ui);
                LogAssert.Expect(LogType.Warning, "ClueUI: No panel found for id 'ward map'.");
                var open = (IEnumerator)Call(pickup, "ShowSharedDisplaySafe", "ward map");
                Assert.That(open.MoveNext(), Is.False);
                Assert.That(panel.activeSelf, Is.True);
                Assert.That(image.sprite, Is.SameAs(sprite));
                Assert.That(Call(clues, "TryShowClueImageById", ""), Is.False);
                Assert.That(Call(clues, "TryShowClueImageById", "Unknown clue"), Is.False);
                Call(ui, "HideImage");
                Assert.That(panel.activeSelf, Is.False);
            }
            finally
            {
                Set(uiType, "Instance", oldUi);
                Set(clueType, "Instance", oldClues);
                UnityEngine.Object.Destroy(sprite);
                UnityEngine.Object.Destroy(texture);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator CluePickupWaitsForInitializationAndOnlyAddsOneUnreadEntry()
        {
            Component pickup = Component("PickupItem");
            Component clueSystem = Component("ClueSystem");
            Component clueUi = Component("ClueUI");
            Type systemType = clueSystem.GetType();
            Type uiType = clueUi.GetType();
            object oldSystem = Get(systemType, "Instance");
            object oldUi = Get(uiType, "Instance");
            Set(systemType, "Instance", null);
            Set(uiType, "Instance", null);
            try
            {
                const string id = "fixture-pickup-clue";
                var sync = (IEnumerator)Call(pickup, "SafeSync", id, true);
                Assert.That(sync.MoveNext(), Is.True);
                GameObject page = Object("Collected clue page");
                page.SetActive(false);
                ((IDictionary)Get(clueUi, "_panels"))[id] = page;
                Set(clueSystem.GetType(), "Instance", clueSystem);
                Set(clueUi.GetType(), "Instance", clueUi);

                Assert.That(sync.MoveNext(), Is.False);
                Assert.That(Call(clueSystem, "HasClue", id), Is.True);
                var duplicate = (IEnumerator)Call(pickup, "SafeSync", id, true);
                Assert.That(duplicate.MoveNext(), Is.False);
                Assert.That(Get(clueUi, "_unreadCount"), Is.EqualTo(1));

                var show = (IEnumerator)Call(pickup, "ShowSharedDisplaySafe", id);
                Assert.That(show.MoveNext(), Is.False);
                Assert.That(page.activeSelf, Is.True);
                Assert.That(Get(clueUi, "_unreadCount"), Is.Zero);
                Call(clueUi, "Hide", true);
                Assert.That(page.activeSelf, Is.False);
            }
            finally
            {
                Set(systemType, "Instance", oldSystem);
                Set(uiType, "Instance", oldUi);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator InventoryRebuildsRowsWhenShownAndClearsThemWhenHidden()
        {
            Component inventory = Component("InventorySystem");
            Component view = Component("InventoryUIManager");
            Component pickup = Component("PickupItem");
            GameObject content = Object("Inventory content");
            GameObject row = Object("Inventory row template");
            row.AddComponent<Text>();
            row.SetActive(false);
            Set(view, "contentParent", content.transform);
            Set(view, "itemPrefab", row);
            Type inventoryType = inventory.GetType();
            Type viewType = view.GetType();
            object previousInventory = Get(inventoryType, "Instance");
            object previousView = Get(viewType, "Instance");
            Set(inventoryType, "Instance", null);
            Set(viewType, "Instance", null);

            try
            {
                var queuedPickup = (IEnumerator)Call(pickup, "SafeSync", "Synthetic key", false);
                Assert.That(queuedPickup.MoveNext(), Is.True, "Pickup waits until the inventory is ready.");
                content.SetActive(false);
                Root.SetActive(true);
                Assert.That(queuedPickup.MoveNext(), Is.False);
                Call(pickup, "SyncItemPickup", "Synthetic card", false);
                Call(pickup, "SyncItemPickup", "Synthetic key", false);
                Assert.That(Call(inventory, "HasItem", "Synthetic key"), Is.True);
                Assert.That(Call(inventory, "HasItem", "Synthetic card"), Is.True);

                Call(view, "UpdateInventoryUI");
                Assert.That(content.transform.childCount, Is.Zero);

                content.SetActive(true);
                Call(view, "ToggleInventory");
                Assert.That(content.transform.childCount, Is.EqualTo(2));
                Assert.That(new[] { content.transform.GetChild(0).GetComponent<Text>().text,
                    content.transform.GetChild(1).GetComponent<Text>().text },
                    Is.EquivalentTo(new[] { "Synthetic key", "Synthetic card" }));

                content.SetActive(false);
                Call(view, "ToggleInventory");
                yield return null;
                Assert.That(content.transform.childCount, Is.Zero);
            }
            finally
            {
                Root.SetActive(false);
                Set(inventoryType, "Instance", previousInventory);
                Set(viewType, "Instance", previousView);
            }
        }

        [Test]
        public void CardPopupShowsTheRequestedSpriteAndCanBeClosed()
        {
            Component popup = Component("CardPopupManager");
            GameObject panel = Object("Card popup panel");
            Image display = panel.AddComponent<Image>();
            Set(popup, "popupPanel", panel);
            Set(popup, "cardImageDisplay", display);
            Type popupType = popup.GetType();
            object previous = Get(popupType, "Instance");
            var texture = new Texture2D(2, 2);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f);
            Set(popupType, "Instance", null);

            try
            {
                Root.SetActive(true);
                Assert.That(panel.activeSelf, Is.False);
                Call(popup, "ShowCard", sprite);
                Assert.That(panel.activeSelf, Is.True);
                Assert.That(display.sprite, Is.SameAs(sprite));
                Call(popup, "HidePopup");
                Assert.That(panel.activeSelf, Is.False);
            }
            finally
            {
                Root.SetActive(false);
                Set(popupType, "Instance", previous);
                UnityEngine.Object.Destroy(sprite);
                UnityEngine.Object.Destroy(texture);
            }
        }

        [UnityTest]
        public IEnumerator PopupQueueRunsInOrderWhileScaledTimeIsPaused()
        {
            Component popup = Component("CluePopupUI");
            CanvasGroup panel = Object("Popup").AddComponent<CanvasGroup>();
            TMP_Text message = Object("Message").AddComponent<TextMeshProUGUI>();
            Set(popup, "panel", panel); Set(popup, "message", message);
            Set(popup, "fadeInDuration", 0.01f); Set(popup, "holdDuration", 0.1f); Set(popup, "fadeOutDuration", 0.01f);
            object previous = Get(RuntimeType("CluePopupUI"), "Instance");
            Set(RuntimeType("CluePopupUI"), "Instance", null);
            try
            {
                Root.SetActive(true);
                Time.timeScale = 0f;
                Call(popup, "Show", "First synthetic message"); Call(popup, "Show", "Second synthetic message");
                yield return null;
                Assert.That(message.text, Is.EqualTo("First synthetic message"));
                float deadline = Time.realtimeSinceStartup + 3f;
                while (message.text != "Second synthetic message" && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(message.text, Is.EqualTo("Second synthetic message"));
                while ((bool)Get(popup, "isShowing") && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(Get(popup, "isShowing"), Is.False);
                Assert.That(panel.gameObject.activeSelf, Is.False);
            }
            finally
            {
                Root.SetActive(false);
                Set(RuntimeType("CluePopupUI"), "Instance", previous);
            }
        }

        [TestCase(2, 4, 600, 900)]
        [TestCase(4, 2, 900, 600)]
        public void CollectedClueUsesImageOrientationAndClearsUnreadBadge(
            int width, int height, int expectedWidth, int expectedHeight)
        {
            Component clue = Component("ClueUI");
            GameObject panel = Object("Clue detail");
            Image display = Object("Clue image").AddComponent<Image>();
            display.transform.SetParent(panel.transform, false);
            GameObject badge = Object("Unread badge");
            TMP_Text count = badge.AddComponent<TextMeshProUGUI>();
            Button close = Object("Close").AddComponent<Button>();
            panel.SetActive(false);
            badge.SetActive(false);
            close.gameObject.SetActive(false);
            Set(clue, "detailPanelRoot", panel);
            Set(clue, "detailImage", display);
            Set(clue, "unreadBadgeRoot", badge);
            Set(clue, "unreadText", count);
            Set(clue, "closeButton", close);
            Set(clue, "comics", Array.Empty<GameObject>());

            var texture = new Texture2D(width, height);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * 0.5f);
            try
            {
                Call(clue, "IncrementUnread");
                Call(clue, "IncrementUnread");
                Assert.That(badge.activeSelf, Is.True);
                Assert.That(count.text, Is.EqualTo("2"));

                Call(clue, "ShowImage", sprite);
                Assert.That(display.sprite, Is.SameAs(sprite));
                Assert.That(display.rectTransform.sizeDelta, Is.EqualTo(new Vector2(expectedWidth, expectedHeight)));
                Assert.That(panel.activeSelf, Is.True);
                Assert.That(close.gameObject.activeSelf && close.interactable, Is.True);
                Assert.That(badge.activeSelf, Is.False);
                Assert.That(count.text, Is.EqualTo("0"));
                Assert.That(Time.timeScale, Is.Zero);

                Call(clue, "HideImage");
                Assert.That(panel.activeSelf || display.gameObject.activeSelf, Is.False);
                Assert.That(Time.timeScale, Is.EqualTo(1f));
            }
            finally
            {
                UnityEngine.Object.Destroy(sprite);
                UnityEngine.Object.Destroy(texture);
            }
        }

        [UnityTest]
        public IEnumerator ClueCloseButtonShowsWaitingUntilActivePeerVotesInCurrentRound()
        {
            Component clue = Component("ClueUI");
            Button close = Object("Shared close button").AddComponent<Button>();
            TMP_Text label = Object("Close label").AddComponent<TextMeshProUGUI>();
            Set(clue, "closeButton", close);
            Set(clue, "_closeButtonLabel", label);
            Set(clue, "_currentPanel", Object("Clue page"));
            Call(clue, "EnsureCloseGateKeys", "synthetic");
            string roundKey = (string)Get(clue, "_clueCloseRoundPropertyKey");

            Type network = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Pun.PhotonNetwork")).First(type => type != null);
            Assert.That(Get(network, "IsConnected"), Is.False);
            var offlineMode = network.GetProperty("OfflineMode");
            offlineMode.SetValue(null, true);
            try
            {
                Assert.That(Call(network, "CreateRoom", "synthetic-clue-vote", null, null, null), Is.True);
                yield return null;
                object room = Get(network, "CurrentRoom");
                object local = Get(network, "LocalPlayer");
                int localActor = (int)Get(local, "ActorNumber");
                int remoteActor = localActor + 1;
                object remote = Activator.CreateInstance(local.GetType(), Members, null,
                    new object[] { "Synthetic peer", remoteActor, false }, null);
                var players = (IDictionary)Get(room, "Players");
                players.Add(remoteActor, remote);
                var properties = (IDictionary)Get(room, "CustomProperties");

                properties[roundKey] = 2;
                properties[(string)Call(clue, "BuildPlayerClosePropertyKey", localActor)] = 2;
                string remoteVote = (string)Call(clue, "BuildPlayerClosePropertyKey", remoteActor);
                properties[remoteVote] = 1;
                close.gameObject.SetActive(false);
                Call(clue, "RefreshCloseButtonState");
                Assert.That(close.gameObject.activeSelf, Is.True);
                Assert.That(close.interactable, Is.False);
                Assert.That(label.text, Is.EqualTo("Waiting for (1 players to close)"));
                Assert.That(Call(clue, "CalculateRemainingPlayersCountWithLocalVote", 2), Is.EqualTo(1));
                Assert.That(Call(clue, "CalculateRemainingPlayersCountWithLocalVote", 1), Is.EqualTo(2));

                string remainingKey = (string)Get(clue, "_clueRemainingPropertyKey");
                properties[remainingKey] = 9;
                Assert.That(Call(clue, "GetDisplayedRemainingPlayersCount"), Is.EqualTo(1));
                Set(remote, "<IsInactive>k__BackingField", true);
                Assert.That(Call(clue, "GetExpectedClosePlayerCount"), Is.EqualTo(1));
                Assert.That(Call(clue, "GetDisplayedRemainingPlayersCount"), Is.Zero);
                Set(remote, "<IsInactive>k__BackingField", false);

                properties[remoteVote] = 2;
                Call(clue, "RefreshCloseButtonState");
                Assert.That(close.gameObject.activeSelf, Is.True);
                Assert.That(label.text, Is.EqualTo("Closing..."));

                Component comic = Component("SlideshowUI");
                Set(comic, "closeButton", close);
                Set(comic, "closeButtonLabel", label);
                Type slideType = comic.GetType().GetField("slides", Members).FieldType.GetElementType();
                Set(comic, "slides", Array.CreateInstance(slideType, 2));
                Set(comic, "currentIndex", 1);
                Set(comic, "comicClosePropertyKey", "ComicClose_SyntheticFixture");
                Set(comic, "comicCloseRoundPropertyKey", "ComicClose_SyntheticFixture_Round");
                properties["ComicClose_SyntheticFixture_Round"] = 2;
                var peerProperties = (IDictionary)Get(remote, "CustomProperties");
                var localProperties = (IDictionary)Get(local, "CustomProperties");
                try
                {
                    Assert.That(Call(comic, "GetRemainingPlayersCount"), Is.EqualTo(2),
                        "Regular clue room votes must not count as comic votes.");
                    localProperties["ComicClose_SyntheticFixture"] = 2;
                    peerProperties["ComicClose_SyntheticFixture"] = 1;
                    Assert.That(Call(comic, "GetRemainingPlayersCount"), Is.EqualTo(1));
                    Call(comic, "RefreshCloseGateUI");
                    Assert.That(label.text, Is.EqualTo("Waiting for (1 players to close)"));
                    peerProperties["ComicClose_SyntheticFixture"] = 2;
                    Assert.That(Call(comic, "GetRemainingPlayersCount"), Is.Zero);
                    Call(comic, "RefreshCloseGateUI");
                    Assert.That(close.interactable, Is.False);
                    Assert.That(label.text, Is.EqualTo("Closing..."));
                }
                finally
                {
                    localProperties.Remove("ComicClose_SyntheticFixture");
                }
            }
            finally
            {
                if ((bool)Get(network, "InRoom")) Call(network, "LeaveRoom", false);
                offlineMode.SetValue(null, false);
            }
        }

        [UnityTest]
        public IEnumerator RegularClueTakesSharedCloseAfterSlideshowAndInvokesCallbackOnce()
        {
            Component clue = Component("ClueUI");
            GameObject main = Object("Clue");
            GameObject regular = Object("Regular clue"); regular.transform.SetParent(main.transform, false);
            Button close = Object("Close").AddComponent<Button>(); close.transform.SetParent(main.transform, false);
            Component slideshow = Component("SlideshowUI"); slideshow.transform.SetParent(main.transform, false);
            slideshow.gameObject.SetActive(false);
            Set(slideshow, "displayImage", Object("Comic image").AddComponent<Image>());
            Set(slideshow, "prevButton", Object("Previous").AddComponent<Button>());
            Set(slideshow, "nextButton", Object("Next").AddComponent<Button>());
            Set(slideshow, "closeButton", close);
            Set(slideshow, "requireAllPlayersToClickClose", false);
            Set(slideshow, "slides", Array.CreateInstance(RuntimeType("SlideshowUI+SlideData"), 2));
            Set(clue, "mainRoot", main); Set(clue, "closeButton", close);
            var panels = (IDictionary)Get(clue, "_panels"); panels.Add("synthetic-clue", regular);
            object previous = Get(RuntimeType("ClueUI"), "Instance");
            object previousSlide = Get(RuntimeType("SlideshowUI"), "activeInstance");
            Set(RuntimeType("ClueUI"), "Instance", null);
            int callbacks = 0;
            try
            {
                Root.SetActive(true);
                // Awake rebuilds the dictionary from serialized data.
                panels.Add("synthetic-clue", regular);
                main.SetActive(true); slideshow.gameObject.SetActive(true);
                yield return null;
                Assert.That(close.gameObject.activeSelf, Is.False, "Comic Close appears only on its last slide");
                Assert.That(Call(clue, "ShowById", "synthetic-clue", (Action)(() => callbacks++)), Is.True);
                Assert.That(slideshow.gameObject.activeSelf, Is.False);
                Assert.That(close.gameObject.activeSelf, Is.True);
                Assert.That(close.interactable, Is.True);
                Assert.That(Time.timeScale, Is.Zero);
                close.onClick.Invoke(); close.onClick.Invoke();
                Assert.That(callbacks, Is.EqualTo(1));
                Assert.That(main.activeSelf, Is.False);
                Assert.That(Time.timeScale, Is.EqualTo(1f));
            }
            finally
            {
                Root.SetActive(false);
                Set(RuntimeType("ClueUI"), "Instance", previous);
                Set(RuntimeType("SlideshowUI"), "activeInstance", previousSlide);
            }
        }

        [UnityTest]
        public IEnumerator PuzzleScoreTracksWrongAttemptsPerStageAndClearsOnlyScores()
        {
            Component tracker = Component("PuzzleScoreTracker");
            GameObject panel = Object("Score panel");
            TMP_Text summary = Object("Scores").AddComponent<TextMeshProUGUI>();
            panel.SetActive(false);
            Set(tracker, "endScreenPanel", panel);
            Set(tracker, "endStatsText", summary);
            Assert.That(Call(tracker, "BuildStatsSummary"), Is.EqualTo("No room."));

            Type network = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Pun.PhotonNetwork")).First(type => type != null);
            Assert.That(Get(network, "IsConnected"), Is.False);
            bool previousOfflineMode = (bool)Get(network, "OfflineMode");
            network.GetProperty("OfflineMode").SetValue(null, true);
            try
            {
                Assert.That(Call(network, "CreateRoom", "synthetic-score", null, null, null), Is.True);
                yield return null;
                object room = Get(network, "CurrentRoom");
                var properties = (IDictionary)Get(room, "CustomProperties");
                properties["SyntheticUnrelated"] = "keep";
                Assert.That(Call(tracker, "BuildStatsSummary"), Is.EqualTo("No wrong attempts recorded."));

                Type stage = RuntimeType("PuzzleStateManager+PuzzleStage");
                Call(tracker, "MarkWrong", Enum.ToObject(stage, 3));
                Call(tracker, "MarkWrong", Enum.ToObject(stage, 1));
                Call(tracker, "MarkWrong", Enum.ToObject(stage, 3));
                Call(tracker, "ShowEndScreen");

                Assert.That(panel.activeSelf, Is.True);
                Assert.That(summary.text, Does.Contain("Puzzle2: 1 wrong"));
                Assert.That(summary.text, Does.Contain("Puzzle4: 2 wrong"));
                Assert.That(summary.text, Does.Contain("× 2"));
                Assert.That(summary.text, Does.Not.Contain("SyntheticUnrelated"));

                Call(tracker, "ResetAllScores");
                Assert.That(Call(tracker, "BuildStatsSummary"), Is.EqualTo("No wrong attempts recorded."));
                Assert.That(properties["SyntheticUnrelated"], Is.EqualTo("keep"));
            }
            finally
            {
                if ((bool)Get(network, "InRoom")) Call(network, "LeaveRoom", false);
                network.GetProperty("OfflineMode").SetValue(null, previousOfflineMode);
            }
        }

        [UnityTest]
        public IEnumerator PhotonDeadlineCountdownContinuesWhileScaledTimeIsPaused()
        {
            Component timer = Component("GameTimerManager");
            TMP_Text text = Object("Time").AddComponent<TextMeshProUGUI>(); Set(timer, "timerText", text);
            // SyncTimer accepts an absolute Photon timestamp. Offline Photon.Time still advances.
            Type network = AppDomain.CurrentDomain.GetAssemblies()[0].GetType("Photon.Pun.PhotonNetwork");
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                network = network ?? assembly.GetType("Photon.Pun.PhotonNetwork");
            Assert.That(Get(network, "IsConnected"), Is.False, "Run in the isolated Unity test scene");
            bool savedOfflineMode = (bool)Get(network, "OfflineMode");
            network.GetProperty("OfflineMode").SetValue(null, true);
            try
            {
                // Disconnected Photon has no advancing server clock. Its explicit
                // offline mode provides a local timestamp without joining a room.
                yield return null;
                double now = (double)Get(network, "Time");
                Call(timer, "SyncTimer", (float)now + 1f);
                Time.timeScale = 0f;
                float timeout = Time.realtimeSinceStartup + 5f;
                while ((bool)Get(timer, "timerRunning") && Time.realtimeSinceStartup < timeout)
                {
                    yield return null;
                    Call(timer, "Update");
                }
                Assert.That(Get(timer, "timerRunning"), Is.False);
                Assert.That(text.text, Is.EqualTo("00:00"));
            }
            finally { network.GetProperty("OfflineMode").SetValue(null, savedOfflineMode); }
        }

        [UnityTest, Category("RegressionFixes")]
        public IEnumerator InsulinResetDuringDelayMustNotReopenPartTwo()
        {
            Component insulin = Component("InsulinPuzzleManager");
            GameObject first = Object("Part1"), second = Object("Part2"); second.SetActive(false);
            Set(insulin, "panel1", first); Set(insulin, "panel2", second); Set(insulin, "syringeDropdown", Dropdown(1));
            Root.SetActive(true);
            Call(insulin, "SubmitSyringeAnswer");
            Call(insulin, "ResetPuzzle");
            yield return new WaitForSecondsRealtime(2.2f);
            Assert.That(second.activeSelf, Is.False);
            Assert.That(first.activeSelf, Is.True);
        }
    }
}
