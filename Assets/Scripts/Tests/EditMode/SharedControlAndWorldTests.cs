using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SGH.Tests
{
    public class SharedControlAndWorldTests : GameTestFixture
    {
        [Test]
        public void QueueBoardReplicatesFormattedNumberAndFlashState()
        {
            Component sender = Component("QueueNumberDisplay");
            Component receiver = Component("QueueNumberDisplay");
            var label = Object("Queue board label").AddComponent<TextMeshProUGUI>();
            var renderer = receiver.gameObject.AddComponent<MeshRenderer>();
            Set(receiver, "label", label);
            Set(receiver, "cubeRenderer", renderer);
            Set(receiver, "alphaRange", new Vector2(0.4f, 0.4f));
            Set(receiver, "emissionRange", new Vector2(0.5f, 0.5f));
            Call(sender, "Awake");
            Call(receiver, "Awake");

            var photon = sender.GetType().GetField("pv", Members).FieldType.Assembly;
            Type streamType = photon.GetType("Photon.Pun.PhotonStream", true);
            object message = Activator.CreateInstance(photon.GetType("Photon.Pun.PhotonMessageInfo", true));
            object writer = Activator.CreateInstance(streamType, true, null);
            Call(writer, "SetWriteStream", new List<object>(), 0);
            Call(sender, "SetNumber", 7, 3, "Queue ", " → room");
            Call(sender, "SetFlash", true);
            Call(sender, "OnPhotonSerializeView", writer, message);
            object reader = Activator.CreateInstance(streamType, false, Call(writer, "ToArray"));
            Call(receiver, "OnPhotonSerializeView", reader, message);
            Call(receiver, "Update");

            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            Assert.That(label.text, Is.EqualTo("Queue 007 → room"));
            Assert.That(label.color.a, Is.EqualTo(0.4f).Within(0.01f));
            Assert.That(properties.GetColor("_EmissionColor").r, Is.EqualTo(0.5f).Within(0.01f));

            Call(receiver, "RPC_SetDisplayText", "Proceed");
            Call(receiver, "RPC_SetFlash", false);
            Call(receiver, "Update");
            renderer.GetPropertyBlock(properties);
            Assert.That(label.text, Is.EqualTo("Proceed"));
            Assert.That(label.color.a, Is.EqualTo(1f));
            Assert.That(properties.GetColor("_EmissionColor").r, Is.Zero);
        }

        [Test]
        public void InputReplicationRejectsDuplicateAndOutOfOrderSequencesPerActor()
        {
            TMP_InputField input = Input();
            Component sync = input.gameObject.AddComponent(RuntimeType("PhotonSyncedTMPInputField"));
            Call(sync, "Awake");
            Call(sync, "RPC_SetTextLWW", "new", 1, 2);
            Call(sync, "RPC_SetTextLWW", "old", 1, 1);
            Call(sync, "RPC_SetTextLWW", "duplicate", 1, 2);
            Assert.That(input.text, Is.EqualTo("new"));
            Call(sync, "RPC_SetTextLWW", "other actor", 2, 1);
            Assert.That(input.text, Is.EqualTo("other actor"));
            Assert.That(Get(sync, "suppressCallbacks"), Is.False);
            Assert.That(Get(sync, "localSeq"), Is.EqualTo(0), "Remote updates must not echo as local input");
        }

        [TestCase(-10, 0)] [TestCase(1, 1)] [TestCase(99, 2)]
        public void DropdownReplicationClampsAndSuppressesLocalCallbacks(int incoming, int expected)
        {
            TMP_Dropdown dropdown = Dropdown();
            Component sync = dropdown.gameObject.AddComponent(RuntimeType("PhotonSyncedTMPDropdown"));
            Call(sync, "Awake");
            Call(sync, "RPC_SetDropdownValue", incoming);
            Assert.That(dropdown.value, Is.EqualTo(expected));
            Assert.That(Get(sync, "suppressCallbacks"), Is.False);
        }

        [TestCase("DraggableCard")]
        [TestCase("PhotonSyncedTMPInputField")]
        [TestCase("PhotonSyncedTMPDropdown")]
        public void SharedColorsRoundTripAndRejectMalformedPayloads(string type)
        {
            Color color = new Color(0.1f, 0.2f, 0.3f, 0.4f);
            Type owner = RuntimeType(type);
            object encoded = Call(owner, "EncodeColor", color);
            object[] decode = { encoded, null };
            Assert.That(Call(owner, "TryDecodeColor", decode), Is.True);
            Assert.That(decode[1], Is.EqualTo(color));
            foreach (object bad in new object[] { null, "wrong", new float[] { 1f, 2f }, new int[] { 1, 2, 3, 4 } })
                Assert.That(Call(owner, "TryDecodeColor", new object[] { bad, null }), Is.False);
        }

        [TestCase(false)] [TestCase(true)]
        public void CardLayoutCoordinatesAcceptCurrentAndLegacyRoomValues(bool legacy)
        {
            Type card = RuntimeType("DraggableCard");
            var position = new Vector2(-12.5f, 42.75f);
            object saved = legacy ? (object)position : Call(card, "EncodeVector2", position);
            object[] arguments = { saved, null };

            Assert.That(Call(card, "TryDecodeVector2", arguments), Is.True);
            Assert.That(arguments[1], Is.EqualTo(position));
        }

        [Test]
        public void CardDragLabelPrefersPlayerTagAndFallsBackToNicknameOrActorNumber()
        {
            Component card = Component("DraggableCard");
            Type playerType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Realtime.Player")).Single(type => type != null);
            object player = Activator.CreateInstance(playerType, Members, null,
                new object[] { " Synthetic nickname ", 7, false }, null);
            var properties = (IDictionary)Get(player, "CustomProperties");

            Assert.That(Call(card, "GetPlayerDisplayName", new object[] { null }), Is.EqualTo("Player"));
            Assert.That(Call(card, "GetPlayerDisplayName", player), Is.EqualTo("Synthetic nickname"));
            properties["PlayerTag"] = " Synthetic teammate ";
            Assert.That(Call(card, "GetPlayerDisplayName", player), Is.EqualTo("Synthetic teammate"));
            properties["PlayerTag"] = " ";
            Assert.That(Call(card, "GetPlayerDisplayName", player), Is.EqualTo("Synthetic nickname"));

            object unnamed = Activator.CreateInstance(playerType, Members, null,
                new object[] { "", 8, false }, null);
            Assert.That(Call(card, "GetPlayerDisplayName", unnamed), Is.EqualTo("Player 8"));
        }

        [Test]
        public void CardLayoutCoordinatesRejectMalformedRoomValues()
        {
            Type card = RuntimeType("DraggableCard");
            foreach (object payload in new object[] { null, "12,42", new float[] { 12 }, new[] { 12, 42 } })
            {
                object[] arguments = { payload, Vector2.one };
                Assert.That(Call(card, "TryDecodeVector2", arguments), Is.False);
                Assert.That(arguments[1], Is.EqualTo(Vector2.zero));
            }
        }

        [Test]
        public void CardLayoutResolvesLegacyParentPathsAndRejectsInvalidSegments()
        {
            Component card = Component("DraggableCard");
            Transform container = Object("Layout root").transform;
            Transform panel = Object("Panel").transform;
            panel.SetParent(container, false);
            Transform slot = Object("Slot").transform;
            slot.SetParent(panel, false);
            Set(card, "pathRoot", container);

            Assert.That(Call(card, "FindByPath", ""), Is.SameAs(container));
            Assert.That(Call(card, "FindByPath", "Panel/Slot"), Is.SameAs(slot));
            foreach (string path in new[] { "Panel//Slot", "|0", "Panel|bad", "Panel|1/Slot|0" })
                Assert.That(Call(card, "FindByPath", path), Is.Null, path);
            Assert.That(Call(card, "GetPathFromRoot", card.transform), Is.EqualTo(""));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CardLayoutStreamPreservesLocalDragPreviewUntilOwnershipResolves(bool localPreview)
        {
            Type cardType = RuntimeType("DraggableCard");
            var photon = cardType.GetField("pv", Members).FieldType.Assembly;
            Type viewType = photon.GetType("Photon.Pun.PhotonView", true);
            Type streamType = photon.GetType("Photon.Pun.PhotonStream", true);
            object message = Activator.CreateInstance(photon.GetType("Photon.Pun.PhotonMessageInfo", true));

            Transform layout = Object("Card layout").transform;
            Transform home = Object("Home").transform;
            Transform slot = Object("Slot").transform;
            home.SetParent(layout, false);
            slot.SetParent(layout, false);

            GameObject ownerObject = Object("Source card");
            ownerObject.transform.SetParent(slot, false);
            ownerObject.AddComponent(viewType);
            Component owner = ownerObject.AddComponent(cardType);
            Call(owner, "Awake");
            Set(owner, "pathRoot", layout);
            var ownerRect = (RectTransform)owner.transform;
            ownerRect.anchoredPosition = new Vector2(-15f, 28f);
            ownerRect.localScale = new Vector3(0.6f, 0.8f, 1f);
            object writer = Activator.CreateInstance(streamType, true, null);
            Call(writer, "SetWriteStream", new List<object>(), 0);
            Call(owner, "OnPhotonSerializeView", writer, message);

            GameObject observerObject = Object("Observing card");
            observerObject.transform.SetParent(home, false);
            observerObject.AddComponent(viewType);
            Component observer = observerObject.AddComponent(cardType);
            Call(observer, "Awake");
            Set(observer, "pathRoot", layout);
            Set(observer, "isDraggingLocal", localPreview);
            var observerRect = (RectTransform)observer.transform;
            var previewPosition = new Vector2(7f, 9f);
            observerRect.anchoredPosition = previewPosition;

            object reader = Activator.CreateInstance(streamType, false, Call(writer, "ToArray"));
            Call(observer, "OnPhotonSerializeView", reader, message);

            Assert.That(Get(observer, "netParentPath"), Is.EqualTo("Slot|0"));
            Assert.That(observerRect.parent, Is.SameAs(localPreview ? home : slot));
            Assert.That(observerRect.anchoredPosition, Is.EqualTo(localPreview ? previewPosition : ownerRect.anchoredPosition));
            Assert.That((Vector2)observerRect.localScale, Is.EqualTo(localPreview ? Vector2.one : (Vector2)ownerRect.localScale));
        }

        [TestCase(false, 0)] [TestCase(true, 0)]
        [TestCase(false, 1)] [TestCase(true, 1)]
        [TestCase(false, 2)] [TestCase(true, 2)]
        public void WordSearchSelectionAndResultEncodeIndependently(bool selected, int result)
        {
            Type manager = RuntimeType("WordSearchManager");
            object state = Enum.ToObject(RuntimeType("LetterCell+ResultVisualState"), result);
            object encoded = Call(manager, "EncodeCellState", selected, state);
            object[] args = { encoded, null, null };
            Call(manager, "DecodeCellState", args);
            Assert.That(args[1], Is.EqualTo(selected)); Assert.That(Convert.ToInt32(args[2]), Is.EqualTo(result));
        }

        [TestCase("ClueUI", "ShouldExpectPlayerClose")]
        [TestCase("SlideshowUI", "ShouldExpectPlayerClose")]
        [TestCase("PuzzleStateManager", "ShouldExpectPlayerTurn")]
        public void InactivePlayersDoNotBlockCloseVotesOrTurns(string type, string method)
        {
            Type playerType = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Photon.Realtime.Player")).First(t => t != null);
            object player = Activator.CreateInstance(playerType, Members, null, new object[] { "Synthetic player", 12, false }, null);
            Component manager = Component(type);
            Assert.That(Call(manager, method, new object[] { null }), Is.False);
            Assert.That(Call(manager, method, player), Is.True);
            playerType.GetProperty("IsInactive").SetValue(player, true);
            Assert.That(Call(manager, method, player), Is.False);
        }

        [Test]
        public void DoorHardLockAndMissingKeyDenyUntilKeypadUnlock()
        {
            Component door = Component("DoorInteractable");
            Transform hinge = Object("Hinge").transform;
            Set(door, "hinge", hinge); Set(door, "closedRotLocal", Quaternion.identity);
            Set(door, "openRotLocal", Quaternion.Euler(0, 90, 0));
            Set(door, "isLocked", true); Set(door, "requiresKey", true);
            Call(door, "Interact"); Assert.That(Get(door, "HasBeenOpened"), Is.False);
            Set(door, "isLocked", false); Call(door, "Interact");
            Assert.That(Get(door, "HasBeenOpened"), Is.False);
            Call(door, "UnlockFromKeypad");
            Assert.That(Get(door, "isLocked"), Is.False); Assert.That(Get(door, "requiresKey"), Is.False);
            Assert.That(Get(door, "HasBeenOpened"), Is.True);
            Assert.That(Quaternion.Angle(hinge.localRotation, Quaternion.Euler(0, 90, 0)), Is.LessThan(0.01f));
            Call(door, "Interact"); Assert.That(Get(door, "isOpen"), Is.False);
            Assert.That(Get(door, "HasBeenOpened"), Is.True, "Chest entry uses historical opening, not current lid angle");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ComicTriggerRequiresPlayerAndActivatesOnlyOnce(bool hasLabel)
        {
            Component flow = Component("PuzzleStateManager");
            Type stage = RuntimeType("PuzzleStateManager+PuzzleStage");
            Component comic = Component("TriggerComic");
            Set(comic, "minimumStage", Enum.ToObject(stage, 3));
            GameObject target = Object("Comic target"); target.SetActive(false);
            Set(comic, "objectsToActivate", new[] { target });
            var label = hasLabel ? Object("Comic label").AddComponent<TextMeshProUGUI>() : null;
            if (hasLabel)
            {
                label.text = "Before entry";
                Set(comic, "textUI", label);
                Set(comic, "newText", "After entry");
            }
            BoxCollider other = Object("Other collider").AddComponent<BoxCollider>();
            Type flowType = flow.GetType();
            object previousFlow = Get(flowType, "Instance");
            Set(flowType, "Instance", flow);
            try
            {
                Call(comic, "OnTriggerEnter", other); Assert.That(target.activeSelf, Is.False);
                if (hasLabel)
                    Assert.That(label.text, Is.EqualTo("Before entry"));
                other.tag = "Player"; Call(comic, "OnTriggerEnter", other); Assert.That(target.activeSelf, Is.False);
                Set(flow, "CurrentStage", Enum.ToObject(stage, 3));
                Call(comic, "OnTriggerEnter", other); Assert.That(target.activeSelf, Is.True);
                if (hasLabel)
                {
                    Assert.That(label.text, Is.EqualTo("After entry"));
                    label.text = "Dismissed";
                }
                target.SetActive(false); Call(comic, "OnTriggerEnter", other); Assert.That(target.activeSelf, Is.False);
                if (hasLabel)
                    Assert.That(label.text, Is.EqualTo("Dismissed"));
            }
            finally
            {
                Set(flowType, "Instance", previousFlow);
            }
        }

        [TestCase(0)] [TestCase(1)] [TestCase(2)]
        public void CharacterSelectionHighlightsExactlyOneRole(int index)
        {
            Component selection = Component("CharacterSelection");
            Button[] buttons = Enumerable.Range(0, 3).Select(i => { GameObject go = Object("Role " + i); go.AddComponent<Image>(); return go.AddComponent<Button>(); }).ToArray();
            Set(selection, "characterButtons", buttons); Call(selection, "UpdateButtonColors", index);
            for (int i = 0; i < buttons.Length; i++)
                Assert.That(buttons[i].GetComponent<Image>().color, Is.EqualTo(i == index ? Color.green : Color.white));
        }

        [Test]
        public void PlayerCameraKeepsYawAndOnlyResetsPitchForItsLocalOwner()
        {
            Component player = Component("PlayerController");
            Type viewType = player.GetType().GetProperty("photonView").PropertyType;
            Component view = player.gameObject.AddComponent(viewType);
            Transform cameraRoot = Object("Camera pitch root").transform;
            cameraRoot.SetParent(player.transform, false);
            Set(player, "cameraRoot", cameraRoot);

            Call(player, "HandleCameraLook", new Vector2(30f, -200f));
            Assert.That(Get(player, "verticalRotation"), Is.EqualTo(85f));
            Assert.That(Quaternion.Angle(player.transform.rotation, Quaternion.Euler(0f, 30f, 0f)), Is.LessThan(0.1f));
            Call(player, "HandleCameraLook", new Vector2(0f, 200f));
            Assert.That(Get(player, "verticalRotation"), Is.EqualTo(-85f));

            Set(view, "<IsMine>k__BackingField", false);
            Call(player, "ResetCameraView");
            Assert.That(Get(player, "verticalRotation"), Is.EqualTo(-85f));
            Set(view, "<IsMine>k__BackingField", true);
            Call(player, "ResetCameraView");
            Assert.That(Get(player, "verticalRotation"), Is.EqualTo(0f));
            Assert.That(Quaternion.Angle(cameraRoot.localRotation, Quaternion.identity), Is.LessThan(0.1f));
            Assert.That(Quaternion.Angle(player.transform.rotation, Quaternion.Euler(0f, 30f, 0f)), Is.LessThan(0.1f));
        }

        [Test]
        public void TilePuzzleChecksEveryTileAndRestartsWithQuarterTurns()
        {
            Component manager = Component("PuzzleTileManager");
            Component first = Component("PuzzleTile", "First tile");
            Component second = Component("PuzzleTile", "Second tile");
            Array tiles = Array.CreateInstance(first.GetType(), 2);
            tiles.SetValue(first, 0);
            tiles.SetValue(second, 1);
            Set(manager, "tiles", tiles);
            Type managerType = manager.GetType();
            object previous = Get(managerType, "Instance");
            var randomState = UnityEngine.Random.state;

            try
            {
                Call(manager, "Awake");
                Call(first, "Awake");
                Call(second, "Awake");
                Assert.That(Get(managerType, "Instance"), Is.SameAs(manager));
                int initial = (int)Get(first, "currentRotation");
                Set(first, "correctRotation", (initial + 90) % 360);
                Set(second, "correctRotation", Get(second, "currentRotation"));
                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning,
                    "First tile is NOT correctly rotated. Current rotation is incorrect.");
                Assert.That(Call(manager, "CheckPuzzleSolved"), Is.False);
                Call(first, "RotateTile");
                Assert.That(first.transform.eulerAngles.z, Is.EqualTo((initial + 90) % 360).Within(0.01f));
                Assert.That(Call(manager, "CheckPuzzleSolved"), Is.True);

                first.transform.localRotation = Quaternion.Euler(0f, 0f, 17f);
                second.transform.localRotation = Quaternion.Euler(0f, 0f, 38f);
                Call(manager, "ResetPuzzle");
                foreach (Component tile in tiles)
                {
                    float rotation = tile.transform.localEulerAngles.z;
                    Assert.That(rotation / 90f, Is.EqualTo(Mathf.Round(rotation / 90f)).Within(0.001f));
                }
            }
            finally
            {
                Set(managerType, "Instance", previous);
                UnityEngine.Random.state = randomState;
            }
        }

        [Test]
        public void RemoteAvatarDisablesItsCameraWithoutTakingLocalControl()
        {
            Component remote = Component("PlayerController");
            Type type = remote.GetType();
            Type viewType = type.GetProperty("photonView").PropertyType;
            Component view = remote.gameObject.AddComponent(viewType);
            GameObject camera = Object("Remote avatar camera");
            camera.transform.SetParent(remote.transform, false);
            Set(remote, "cameraRoot", camera.transform);
            Set(remote, "playerCamera", camera.AddComponent<Camera>());
            Set(view, "<IsMine>k__BackingField", false);
            object previousLocal = Get(type, "Local");

            Call(remote, "Start");
            Call(remote, "Update");

            Assert.That(camera.activeSelf, Is.False);
            Assert.That(Get(type, "Local"), Is.SameAs(previousLocal));
        }

        [Test]
        public void LocalCrosshairFindsPromptInConfiguredPanelAndHidesItOnStartup()
        {
            Component crosshair = Component("CrosshairInteractor");
            Type viewType = crosshair.GetType().GetProperty("photonView").PropertyType;
            Component view = crosshair.gameObject.AddComponent(viewType);
            Camera camera = Object("Configured interaction camera").AddComponent<Camera>();
            camera.enabled = false;
            GameObject panel = Object("Prompt panel");
            var label = Object("Prompt text").AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(panel.transform, false);
            panel.SetActive(false);
            Set(crosshair, "playerCamera", camera);
            Set(crosshair, "interactionUIPanel", panel);
            Root.SetActive(true);

            Set(view, "<IsMine>k__BackingField", false);
            Call(crosshair, "Start");
            Assert.That(Get(crosshair, "interactionLabel"), Is.Null);

            Set(view, "<IsMine>k__BackingField", true);
            Call(crosshair, "Start");
            Assert.That(Get(crosshair, "interactionLabel"), Is.SameAs(label));
            Assert.That(panel.activeSelf, Is.False);

            panel.SetActive(true);
            Call(crosshair, "UpdateTarget", true);
            Assert.That(panel.activeSelf, Is.False, "Touch input without an assigned player clears the prompt.");
        }

        [Test]
        public void CrosshairRayShowsPickupPromptAndClearsItAfterLookingAway()
        {
            Component crosshair = Component("CrosshairInteractor");
            Type viewType = crosshair.GetType().GetProperty("photonView").PropertyType;
            Component view = crosshair.gameObject.AddComponent(viewType);
            Camera camera = Object("Interaction camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(1000f, 1000f, 1000f);
            camera.enabled = false;
            Component pickup = Component("PickupItem");
            pickup.transform.position = camera.transform.position + Vector3.forward * 2f;
            pickup.gameObject.AddComponent<BoxCollider>();
            var label = Object("Prompt").AddComponent<TextMeshProUGUI>();
            Set(crosshair, "playerCamera", camera);
            Set(crosshair, "interactionLabel", label);
            Set(crosshair, "interactableLayer", (LayerMask)(1 << 30));
            Root.SetActive(true);
            pickup.gameObject.layer = 30;
            Set(view, "<IsMine>k__BackingField", true);
            Physics.SyncTransforms();

            Call(crosshair, "UpdateTarget", false);
            Assert.That(label.gameObject.activeSelf, Is.True);
            Assert.That(label.text, Is.EqualTo(Call(pickup, "GetInteractionPrompt")));
            Assert.That(Get(crosshair, "currentTarget"), Is.SameAs(pickup));

            camera.transform.rotation = Quaternion.LookRotation(Vector3.right);
            Call(crosshair, "UpdateTarget", false);
            Assert.That(label.gameObject.activeSelf, Is.False);
            Assert.That(Get(crosshair, "currentTarget"), Is.Null);
        }

        [Test]
        public void CrosshairClearsPromptAndHighlightWhenLookedAtObjectIsDestroyed()
        {
            Component crosshair = Component("CrosshairInteractor");
            Component target = Component("PickupItem");
            var label = Object("Interaction prompt").AddComponent<TextMeshProUGUI>();
            Set(crosshair, "interactionLabel", label);
            label.gameObject.SetActive(false);

            Call(crosshair, "UpdateInteractionUIAndHighlight", target, target, "Pick up key");
            Assert.That(label.gameObject.activeSelf, Is.True);
            Assert.That(label.text, Is.EqualTo("Pick up key"));
            Assert.That(Get(crosshair, "currentHighlight"), Is.SameAs(target));

            UnityEngine.Object.DestroyImmediate(target.gameObject);
            Call(crosshair, "UpdateInteractionUIAndHighlight", target, target, "");
            Assert.That(label.gameObject.activeSelf, Is.False);
            Assert.That(Get(crosshair, "currentHighlight"), Is.Null);
            Call(crosshair, "ClearInteraction");
            Assert.That(Get(crosshair, "currentTarget"), Is.Null);
        }

        [Test]
        public void CrosshairChoosesNearestInteractableUnlessKeypadButtonsHavePriority()
        {
            Component crosshair = Component("CrosshairInteractor");
            Component pickup = Component("PickupItem");
            Component keypadButton = Component("NavKeypad.KeypadButton");
            GameObject pickupHitObject = Object("Pickup collider");
            pickupHitObject.transform.SetParent(pickup.transform, false);
            pickupHitObject.transform.position = new Vector3(10f, 20f, 3f);
            BoxCollider pickupCollider = pickupHitObject.AddComponent<BoxCollider>();
            GameObject keypadHitObject = Object("Keypad collider");
            keypadHitObject.transform.SetParent(keypadButton.transform, false);
            keypadHitObject.transform.position = new Vector3(10f, 20f, 6f);
            BoxCollider keypadCollider = keypadHitObject.AddComponent<BoxCollider>();
            Root.SetActive(true);
            Physics.SyncTransforms();

            var ray = new Ray(new Vector3(10f, 20f, 0f), Vector3.forward);
            Assert.That(pickupCollider.Raycast(ray, out RaycastHit pickupHit, 10f), Is.True);
            Assert.That(keypadCollider.Raycast(ray, out RaycastHit keypadHit, 10f), Is.True);
            var hits = new[] { pickupHit, keypadHit };

            object target = Call(crosshair, "ResolveBestTarget", hits, false);
            Assert.That(Get(target, "Item1"), Is.Null);
            Assert.That(Get(target, "Item2"), Is.SameAs(pickup));
            Assert.That(Get(target, "Item3"), Is.SameAs(pickup));
            Assert.That(Get(target, "Item4"), Is.SameAs(pickupCollider.transform));

            target = Call(crosshair, "ResolveBestTarget", hits, true);
            Assert.That(Get(target, "Item1"), Is.SameAs(keypadButton));
            Assert.That(Get(target, "Item2"), Is.Null);
            Assert.That(Get(target, "Item4"), Is.SameAs(keypadCollider.transform));
        }

        [Test]
        public void SharedCloseKeysKeepComicAndClueVotesDistinct()
        {
            Root.name = "Test fixture";
            Component comic = Component("SlideshowUI", "Ending comic");
            Component clue = Component("ClueUI");
            comic.transform.SetParent(Object("Comic panel").transform, false);
            Set(comic, "comicId", "");
            Assert.That(Call(comic, "BuildComicClosePropertyKey"),
                Is.EqualTo("ComicClose_Test_fixture_Comic_panel_Ending_comic"));

            Set(comic, "comicId", "  Ward / A-2  ");
            Assert.That(Call(comic, "BuildComicClosePropertyKey"), Is.EqualTo("ComicClose_Ward___A_2"));
            Set(clue, "clueCloseId", "  Ward / A-2  ");
            Call(clue, "EnsureCloseGateKeys", " First clue ");
            Assert.That(Get(clue, "_clueCloseRoundPropertyKey"), Is.EqualTo("ClueClose_Ward___A_2_First_clue_Round"));
            Assert.That(Call(clue, "BuildPlayerClosePropertyKey", 7), Is.EqualTo("ClueClose_Ward___A_2_First_clue_7"));
        }

        [Test]
        public void PuzzlePanelCloseTargetsTheRequestedStageAndLeavesOtherPanelsAlone()
        {
            Component flow = Component("PuzzleStateManager");
            Type stage = RuntimeType("PuzzleStateManager+PuzzleStage");
            object current = Enum.ToObject(stage, 4);
            object other = Enum.ToObject(stage, 5);
            var panels = (System.Collections.IDictionary)Get(flow, "stagePanels");
            GameObject currentPanel = Object("Current puzzle panel");
            GameObject otherPanel = Object("Other puzzle panel");
            currentPanel.SetActive(false);
            panels[current] = currentPanel;
            panels[other] = otherPanel;
            Set(flow, "CurrentStage", current);

            Call(flow, "OpenCurrentStagePanel", -1);
            Assert.That(currentPanel.activeSelf, Is.True);
            Assert.That(Get(flow, "currentPuzzlePanel"), Is.SameAs(currentPanel));

            Call(flow, "ClosePuzzle", 5);
            Assert.That(otherPanel.activeSelf, Is.False);
            Assert.That(currentPanel.activeSelf, Is.True);
            Call(flow, "CloseCurrentPuzzle");
            Assert.That(currentPanel.activeSelf, Is.False);
            Assert.DoesNotThrow(() => Call(flow, "CloseCurrentPuzzle"));
            Assert.DoesNotThrow(() => Call(flow, "ClosePuzzle", 6));
        }

        [Test]
        public void PuzzleTriggerShowsPromptOnlyForMatchingStageWhenRestricted()
        {
            Component trigger = Component("PuzzleTrigger");
            Component flow = Component("PuzzleStateManager");
            Type stage = RuntimeType("PuzzleStateManager+PuzzleStage");
            object required = Enum.ToObject(stage, 4);
            Set(trigger, "restrictToStage", true);
            Set(trigger, "requiredStage", required);
            Assert.That(Call(trigger, "GetInteractionPrompt"), Is.Empty);

            Set(trigger, "puzzleStateManager", flow);
            Set(flow, "CurrentStage", Enum.ToObject(stage, 3));
            Assert.That(Call(trigger, "GetInteractionPrompt"), Is.Empty);
            Call(trigger, "Interact");
            Assert.That(Get(flow, "CurrentStage"), Is.EqualTo(Enum.ToObject(stage, 3)));
            Assert.That(Get(trigger, "clueAlreadyViewed"), Is.False);

            Set(flow, "CurrentStage", required);
            Assert.That(Call(trigger, "GetInteractionPrompt"), Is.EqualTo("Press E to start puzzle"));
            Set(trigger, "restrictToStage", false);
            Set(flow, "CurrentStage", Enum.ToObject(stage, 3));
            Assert.That(Call(trigger, "GetInteractionPrompt"), Is.EqualTo("Press E to start puzzle"));
        }

        [Test]
        public void ConfiguredPuzzleClickOnlyTriggersForMatchingMouseButton()
        {
            Component button = Component("InputClickButton");
            EventSystem eventSystem = Object("Pointer event system").AddComponent<EventSystem>();
            var triggered = new UnityEvent();
            int calls = 0;
            triggered.AddListener(() => calls++);
            Set(button, "triggerButton", PointerEventData.InputButton.Right);
            Set(button, "onTriggered", triggered);
            var pointer = new PointerEventData(eventSystem);

            pointer.button = PointerEventData.InputButton.Left;
            Call(button, "OnPointerClick", pointer);
            pointer.button = PointerEventData.InputButton.Middle;
            Call(button, "OnPointerClick", pointer);
            Assert.That(calls, Is.Zero);

            pointer.button = PointerEventData.InputButton.Right;
            Call(button, "OnPointerClick", pointer);
            Assert.That(calls, Is.EqualTo(1));
        }

        [Test]
        public void DateFormatAttributeKeepsInspectorDefaultsAndHonorsOverrides()
        {
            Type attribute = RuntimeType("DateFormatAttribute");
            var constructor = attribute.GetConstructors().Single();
            object defaults = constructor.Invoke(constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray());
            var custom = Activator.CreateInstance(attribute, false, "Recorded at");
            Assert.That(Get(defaults, "showPreview"), Is.True);
            Assert.That(Get(defaults, "label"), Is.EqualTo("Date Format"));
            Assert.That(Get(custom, "showPreview"), Is.False);
            Assert.That(Get(custom, "label"), Is.EqualTo("Recorded at"));
        }

        [TestCase("dd MMM yyyy", 0)]
        [TestCase("dd/MM/yyyy", 1)]
        [TestCase("MM/dd/yyyy", 2)]
        [TestCase("yyyy-MM-dd", 3)]
        [TestCase("HH:mm", 4)]
        [TestCase("dd MMM yyyy HH:mm", 5)]
        [TestCase("yyyy 'week'", 6)]
        [TestCase("", 6)]
        public void DateFormatInspectorPreservesPresetAndCustomEntries(string format, int expectedIndex)
        {
            Type drawer = RuntimeType("DateFormatAttributeDrawer");
            Assert.That(Call(drawer, "FindFormatIndex", format), Is.EqualTo(expectedIndex));
            Assert.That(Call(drawer, "IsCustomFormat", format), Is.EqualTo(expectedIndex == 6));
        }

        [TestCase("yyyy-MM-dd", false)]
        [TestCase("yyyy-MM-dd", true)]
        [TestCase("yyyy 'week'", false)]
        [TestCase("yyyy 'week'", true)]
        public void DateFormatInspectorReservesSpaceForCustomValueAndPreview(string format, bool showPreview)
        {
            Component display = Component("DynamicDateText");
            using var serialized = new SerializedObject(display);
            SerializedProperty property = serialized.FindProperty("format");
            property.stringValue = format;
            var drawer = (PropertyDrawer)Activator.CreateInstance(RuntimeType("DateFormatAttributeDrawer"));
            object attribute = Activator.CreateInstance(RuntimeType("DateFormatAttribute"), showPreview, "Date format");
            typeof(PropertyDrawer).GetFields(Members)
                .Single(field => field.FieldType == typeof(UnityEngine.PropertyAttribute)).SetValue(drawer, attribute);

            float line = EditorGUIUtility.singleLineHeight;
            float expected = line;
            if (format != "yyyy-MM-dd")
                expected += 4 + line;
            if (showPreview)
                expected += 6 + line * 1.6f;

            Assert.That(drawer.GetPropertyHeight(property, new GUIContent("Date")), Is.EqualTo(expected).Within(0.001f));
        }

        [Test]
        public void DynamicDateDisplaysConfiguredOffsetWhenEnabled()
        {
            Component display = Component("DynamicDateText");
            var label = Object("Date label").AddComponent<TextMeshProUGUI>();
            Set(display, "dateText", label);
            Set(display, "daysBack", 1);
            const string format = "yyyy-MM-dd";
            Set(display, "format", format);

            DateTime before = DateTime.Today.AddDays(-1);
            Call(display, "OnEnable");
            DateTime after = DateTime.Today.AddDays(-1);

            Assert.That(label.text, Is.EqualTo(before.ToString(format)).Or.EqualTo(after.ToString(format)));
        }

        [Test]
        public void DynamicDateCanEnableWithoutAssignedLabel()
        {
            Component display = Component("DynamicDateText");
            Assert.DoesNotThrow(() => Call(display, "OnEnable"));
        }

        [TestCase(null, "")]
        [TestCase("No date supplied", "No date supplied")]
        [TestCase("{date} / {date+2} / {date-5}", "2024-02-28 / 2024-03-01 / 2024-02-23")]
        [TestCase("{date+1} / {date+1}", "2024-02-29 / 2024-02-29")]
        [TestCase("{date+invalid} / {date}", "{date+invalid} / 2024-02-28")]
        [TestCase("Incomplete {date+1", "Incomplete {date+1")]
        public void StorylineFormatsDateTokensAcrossMonthBoundaries(string template, string expected)
        {
            object formatted = Call(RuntimeType("StorylineDirector"), "ReplaceDateTokens", template,
                "yyyy-MM-dd", new DateTime(2024, 2, 28));
            Assert.That(formatted, Is.EqualTo(expected));
        }

        [TestCase(null, "")]
        [TestCase("No date supplied", "No date supplied")]
        [TestCase("Patient {date} / {date+2} / {date-5}", "Patient  /  / ")]
        [TestCase("{date:unknown} / {date}", "{date:unknown} / ")]
        [TestCase("Incomplete {date-2", "Incomplete {date-2")]
        public void StorylineOnlyRemovesRecognizedDateTokens(string template, string expected)
        {
            Assert.That(Call(RuntimeType("StorylineDirector"), "RemoveDateTokens", template), Is.EqualTo(expected));
        }

        [Test]
        public void LocalStorylineAppliesStageObjectsAndTextOnlyWhenStageChanges()
        {
            Component director = Component("StorylineDirector");
            Component flow = Component("PuzzleStateManager");
            Set(director, "puzzleStateManager", flow);
            Set(director, "masterControls", false);
            Type stageType = RuntimeType("PuzzleStateManager+PuzzleStage");
            object first = Enum.ToObject(stageType, 1);
            object second = Enum.ToObject(stageType, 2);
            var oldProp = Object("Previous stage object");
            var newProp = Object("Next stage object");
            oldProp.SetActive(false);
            newProp.SetActive(false);

            object firstDirective = Nested("StorylineDirector", "StageDirective");
            Set(firstDirective, "stage", first);
            ((IList)Get(firstDirective, "activateOnEnter")).Add(oldProp);
            ((IList)Get(firstDirective, "deactivateOnExit")).Add(oldProp);
            object secondDirective = Nested("StorylineDirector", "StageDirective");
            Set(secondDirective, "stage", second);
            ((IList)Get(secondDirective, "activateOnEnter")).Add(newProp);
            var queueLabel = Object("Queue number").AddComponent<TextMeshProUGUI>();
            object queueDirective = Nested("StorylineDirector", "QueueDisplayDirective");
            Set(queueDirective, "display", queueLabel);
            Set(queueDirective, "text", "Queue {n}");
            ((IList)Get(secondDirective, "queueDisplayDirectives")).Add(queueDirective);
            var statusLabel = Object("Stage status").AddComponent<TextMeshProUGUI>();
            object statusDirective = Nested("StorylineDirector", "StatusTextDirective");
            Set(statusDirective, "target", statusLabel);
            Set(statusDirective, "template", "Stage {n}");
            Set(statusDirective, "dateFormat", "'review day'");
            ((IList)Get(secondDirective, "statusTextDirectives")).Add(statusDirective);
            var onEnter = new UnityEvent();
            int entered = 0;
            onEnter.AddListener(() => entered++);
            Set(secondDirective, "onEnter", onEnter);
            var directives = (IList)Get(director, "directives");
            directives.Add(firstDirective);
            directives.Add(secondDirective);

            Set(flow, "CurrentStage", first);
            Call(director, "TryDetectAndApply", true);
            Assert.That(oldProp.activeSelf, Is.True);
            Assert.That(newProp.activeSelf, Is.False);
            Set(flow, "CurrentStage", second);
            Call(director, "TryDetectAndApply", false);
            Call(director, "TryDetectAndApply", false);
            Assert.That(oldProp.activeSelf, Is.False);
            Assert.That(newProp.activeSelf, Is.True);
            Assert.That(queueLabel.text, Is.EqualTo("Queue 2"));
            Assert.That(statusLabel.text, Is.EqualTo("Stage 2 review day"));
            Assert.That(entered, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StorylineDisablesCollidersByPathWhileKeepingRenderersAndExceptions(bool includeChildren)
        {
            Type director = RuntimeType("StorylineDirector");
            Root.name = Guid.NewGuid().ToString("N");
            GameObject prop = Object("Storyline prop");
            var collider = prop.AddComponent<BoxCollider>();
            var renderer = prop.AddComponent<MeshRenderer>();
            GameObject child = Object("Child prop");
            child.transform.SetParent(prop.transform, false);
            var retainedCollider = child.AddComponent<SphereCollider>();
            var childCollider = child.AddComponent<BoxCollider>();
            string propPath = (string)Call(director, "GetHierarchyPath", prop.transform);
            string exceptionPath = (string)Call(director, "MakeComponentPath", retainedCollider);
            Assert.That(collider.enabled && childCollider.enabled && retainedCollider.enabled, Is.True);

            Call(director, "DisableAllComponentsByPaths", new[] { propPath }, includeChildren,
                new[] { "", exceptionPath });

            Assert.That(collider.enabled, Is.False);
            Assert.That(childCollider.enabled, Is.EqualTo(!includeChildren));
            Assert.That(renderer.enabled && retainedCollider.enabled, Is.True);
        }

        [Test]
        public void SidebarSwitchesPanelsAndBlockerAndClosesAll()
        {
            Component sidebar = Component("SidebarMenuManager");
            GameObject a = Object("Inventory"), b = Object("Clues"), blocker = Object("Blocker");
            a.SetActive(false); b.SetActive(false); blocker.SetActive(false);
            Set(sidebar, "popupBlocker", blocker);
            Call(sidebar, "TogglePopup", a); Assert.That(a.activeSelf && blocker.activeSelf, Is.True);
            Call(sidebar, "TogglePopup", b); Assert.That(a.activeSelf, Is.False); Assert.That(b.activeSelf, Is.True);
            Call(sidebar, "TogglePopup", b); Assert.That(b.activeSelf || blocker.activeSelf, Is.False);
            Call(sidebar, "TogglePopup", a); Call(sidebar, "CloseAllPopups");
            Assert.That(a.activeSelf || b.activeSelf || blocker.activeSelf, Is.False);
        }
    }
}
