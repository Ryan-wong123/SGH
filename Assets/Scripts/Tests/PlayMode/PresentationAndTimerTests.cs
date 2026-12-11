using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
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
        public IEnumerator LoadingPanelShowsATipThenHidesAfterSceneLoad()
        {
            Component loading = Component("LoadingScreenManager");
            GameObject panel = Object("Loading panel");
            var progress = Object("Loading progress").AddComponent<Image>();
            progress.type = Image.Type.Filled;
            var tip = Object("Loading tip").AddComponent<TextMeshProUGUI>();
            Set(loading, "loadingPanel", panel);
            Set(loading, "progressBarFill", progress);
            Set(loading, "tipText", tip);
            Set(loading, "loadingTips", new[] { "Synthetic loading tip" });
            Set(loading, "fadeDuration", 0.02f);
            var handler = (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)Delegate.CreateDelegate(
                typeof(UnityEngine.Events.UnityAction<Scene, LoadSceneMode>), loading,
                loading.GetType().GetMethod("OnSceneLoaded", Members));

            try
            {
                Root.SetActive(true);
                yield return null;
                Assert.That(panel.activeSelf, Is.False);
                Call(loading, "StartFadeAndLoad", "GameScene");
                Assert.That(panel.activeSelf, Is.True);
                Assert.That(tip.text, Is.EqualTo("Synthetic loading tip"));
                yield return new WaitForSecondsRealtime(0.1f);
                handler(SceneManager.GetActiveScene(), LoadSceneMode.Single);
                Assert.That(panel.activeSelf, Is.True);
                yield return new WaitForSecondsRealtime(0.1f);
                Assert.That(panel.activeSelf, Is.False);
            }
            finally
            {
                SceneManager.sceneLoaded -= handler;
            }
        }

        [UnityTest]
        public IEnumerator TimerWarningUsesConfiguredTextAndColorThenHides()
        {
            Component timer = Component("GameTimerManager");
            GameObject panel = Object("Timer warning");
            var image = panel.AddComponent<Image>();
            var label = Object("Warning label").AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(panel.transform, false);
            Set(timer, "timeWarningPanel", panel);
            Set(timer, "warningText", label);
            Root.SetActive(true);
            Assert.That(panel.activeSelf, Is.False);

            Call(timer, "ShowTimeWarning", "Synthetic warning", 0.25f, 0.5f, 0.75f, 1f, 0.1f);
            Assert.That(panel.activeSelf, Is.True);
            Assert.That(label.text, Is.EqualTo("Synthetic warning"));
            Assert.That(image.color, Is.EqualTo(new Color(0.25f, 0.5f, 0.75f, 1f)));
            float deadline = Time.realtimeSinceStartup + 4f;
            while (panel.activeSelf && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(panel.activeSelf, Is.False);

            panel.SetActive(true);
            Call(timer, "HideTimeWarning");
            Assert.That(panel.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator StorylineQueuesExitBeforeEntryAndUsesTheNewStageAudio()
        {
            Component director = Component("StorylineDirector");
            ((Behaviour)director).enabled = false;
            Component popup = Component("CluePopupUI");
            var panel = Object("Stage popup panel").AddComponent<CanvasGroup>();
            var label = Object("Stage popup text").AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(panel.transform, false);
            Set(popup, "panel", panel);
            Set(popup, "message", label);
            Set(director, "cluePopupUI", popup);
            Set(director, "playEnterAudioOnInitialApply", false);
            Set(director, "showPopupMessagesOnInitialApply", false);
            Type stageType = RuntimeType("PuzzleStateManager+PuzzleStage");
            object first = Enum.ToObject(stageType, 1);
            object next = Enum.ToObject(stageType, 2);
            object firstDirective = Nested("StorylineDirector", "StageDirective");
            object nextDirective = Nested("StorylineDirector", "StageDirective");
            Set(firstDirective, "stage", first);
            Set(nextDirective, "stage", next);
            Set(Get(firstDirective, "popupOnEnter"), "message", "Initial notice");
            Set(Get(firstDirective, "popupOnExit"), "message", "Leaving first stage");
            Set(Get(nextDirective, "popupOnEnter"), "message", "Entering second stage");
            var directives = (IList)Get(director, "directives");
            directives.Add(firstDirective);
            directives.Add(nextDirective);
            AudioSource source = Object("Stage audio").AddComponent<AudioSource>();
            source.playOnAwake = false;
            AudioClip clip = AudioClip.Create("Synthetic stage audio", 4410, 1, 44100, false);
            Set(firstDirective, "enterAudioSource", source);
            Set(firstDirective, "enterAudioClip", clip);
            Set(firstDirective, "usePlayOneShot", false);
            Set(nextDirective, "enterAudioSource", source);
            Set(nextDirective, "enterAudioClip", clip);
            Set(nextDirective, "enterAudioVolume", 0.25f);
            Set(nextDirective, "usePlayOneShot", false);
            Type popupType = popup.GetType();
            object previous = Get(popupType, "Instance");
            Set(popupType, "Instance", null);

            try
            {
                Root.SetActive(true);
                Call(director, "ApplyForEveryone", null, first);
                Assert.That(panel.gameObject.activeSelf, Is.False);
                Assert.That(source.clip, Is.Null);

                Call(director, "ApplyForEveryone", first, next);
                Assert.That(label.text, Is.EqualTo("Leaving first stage"));
                Assert.That((IEnumerable)Get(popup, "queue"), Is.EqualTo(new[] { "Entering second stage" }));
                Assert.That(source.clip, Is.SameAs(clip));
                Assert.That(source.volume, Is.EqualTo(0.25f));
            }
            finally
            {
                Root.SetActive(false);
                Set(popupType, "Instance", previous);
                UnityEngine.Object.Destroy(clip);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator SceneStartupReusesTheSessionLoggerAndRejectsDuplicates()
        {
            Type type = RuntimeType("GameSessionCsvLogger");
            var logger = (Component)Get(type, "Instance");
            Assert.That(logger != null, Is.True);
            GameObject duplicate = Object("Duplicate session logger");
            duplicate.AddComponent(type);

            try
            {
                Set(type, "<Instance>k__BackingField", null);
                Call(type, "EnsureLoggerExists");
                Assert.That(Get(type, "Instance"), Is.SameAs(logger));

                duplicate.transform.SetParent(null, false);
                yield return null;
                Assert.That(duplicate == null, Is.True);
                Assert.That(Get(type, "Instance"), Is.SameAs(logger));
            }
            finally
            {
                Set(type, "<Instance>k__BackingField", logger);
                if (duplicate != null)
                    duplicate.transform.SetParent(Root.transform, false);
            }
        }

        [UnityTest]
        public IEnumerator ClueStartupKeepsFirstPanelForDuplicateIdAndClosesLocally()
        {
            Component clue = Component("ClueUI");
            Component duplicate = Component("ClueUI", "Duplicate clue UI");
            duplicate.gameObject.SetActive(false);
            GameObject first = Object("First clue panel");
            GameObject ignored = Object("Duplicate clue panel");
            GameObject next = Object("Next clue panel");
            var entries = (IList)Get(clue, "clues");
            foreach (GameObject panel in new[] { first, ignored, next })
            {
                object entry = Activator.CreateInstance(RuntimeType("ClueEntry"));
                Set(entry, "id", panel == next ? "second" : "first");
                Set(entry, "panelRoot", panel);
                entries.Add(entry);
            }

            Type type = clue.GetType();
            object previous = Get(type, "Instance");
            Set(type, "Instance", null);
            try
            {
                LogAssert.Expect(LogType.Warning, "Duplicate clue id 'first' in ClueUI.");
                Root.SetActive(true);
                duplicate.gameObject.SetActive(true);
                yield return null;
                Assert.That(duplicate == null, Is.True);
                Assert.That(Get(type, "Instance"), Is.SameAs(clue));
                Assert.That(Call(clue, "ShowById", "first", null), Is.True);
                Assert.That(first.activeSelf, Is.True);
                Assert.That(ignored.activeSelf, Is.False);
                Assert.That(Call(clue, "ShowById", "second", null), Is.True);
                Assert.That(first.activeSelf, Is.False);
                Assert.That(next.activeSelf, Is.True);
                Call(clue, "MarkClueClosedForEveryone");
                Assert.That(next.activeSelf, Is.False);
                Assert.That(Time.timeScale, Is.EqualTo(1f));
            }
            finally
            {
                Set(type, "Instance", previous);
            }
        }

        [UnityTest]
        public IEnumerator GuidanceKeepsOriginalPointerWhenDuplicateLoads()
        {
            Component original = Component("ObjectivePointer", "Original guidance");
            Component duplicate = Component("ObjectivePointer", "Duplicate guidance");
            Type pointerType = original.GetType();
            const string instanceField = "<Instance>k__BackingField";
            object previous = Get(pointerType, "Instance");
            Set(pointerType, instanceField, null);
            duplicate.gameObject.SetActive(false);

            try
            {
                Root.SetActive(true);
                duplicate.gameObject.SetActive(true);
                yield return null;
                Assert.That(duplicate == null, Is.True);
                Assert.That(Get(pointerType, "Instance"), Is.SameAs(original));
            }
            finally
            {
                Set(pointerType, instanceField, previous);
            }
        }

        [UnityTest]
        public IEnumerator PhysicalKeypadButtonSuppressesRepeatInputUntilItReturns()
        {
            Time.timeScale = 1f;
            Component keypad = Component("NavKeypad.Keypad");
            Component button = Component("NavKeypad.KeypadButton");
            Root.SetActive(true);
            Vector3 restingPosition = new Vector3(1f, 2f, 3f);
            button.transform.localPosition = restingPosition;
            Set(button, "value", "7");
            Set(button, "bttnspeed", 0.03f);
            Set(button, "buttonPressedTime", 0.1f);
            Set(button, "moveDist", 0.25f);

            LogAssert.Expect(LogType.Warning, $"{button.name}: Keypad reference missing.");
            Call(button, "PressButton");
            Assert.That(button.transform.localPosition, Is.EqualTo(restingPosition));
            Assert.That(Get(button, "moving"), Is.False);

            Set(button, "keypad", keypad);
            Call(button, "PressButton");
            Call(button, "PressButton");
            Assert.That(Get(keypad, "currentInput"), Is.EqualTo("7"));
            Assert.That(Get(button, "moving"), Is.True);

            yield return new WaitUntil(
                () => button.transform.localPosition.z >= restingPosition.z + 0.25f,
                TimeSpan.FromSeconds(3), () => Assert.Fail("Button did not reach its pressed position."));
            Assert.That(Get(button, "moving"), Is.True);

            yield return new WaitUntil(
                () => !(bool)Get(button, "moving"),
                TimeSpan.FromSeconds(3), () => Assert.Fail("Button did not finish releasing."));
            Assert.That(button.transform.localPosition, Is.EqualTo(restingPosition));

            Call(button, "PressButton");
            Assert.That(Get(keypad, "currentInput"), Is.EqualTo("77"));
        }

        [UnityTest]
        public IEnumerator KeypadEnterRejectsEmptyInputAndAllowsRetryAfterDenial()
        {
            Time.timeScale = 1f;
            Component keypad = Component("NavKeypad.Keypad");
            TMP_Text display = Object("Keypad display").AddComponent<TextMeshProUGUI>();
            Set(keypad, "keypadDisplayText", display);
            Set(keypad, "keypadCombo", 42);
            Set(keypad, "displayResultTime", 0.05f);
            Root.SetActive(true);

            LogAssert.Expect(LogType.Warning, "Couldn't process keypad input.");
            Call(keypad, "AddInput", "enter");
            Assert.That(display.text, Is.Empty);
            Assert.That(Get(keypad, "displayingResult"), Is.False);

            Call(keypad, "AddInput", "7");
            Assert.That(display.text, Is.EqualTo("7"));
            Call(keypad, "AddInput", "enter");
            Assert.That(display.text, Is.EqualTo("Denied"));
            Call(keypad, "AddInput", "4");
            Assert.That(display.text, Is.EqualTo("Denied"));

            yield return new WaitUntil(
                () => display.text.Length == 0,
                TimeSpan.FromSeconds(3), () => Assert.Fail("Denied keypad did not reset."));

            Call(keypad, "AddInput", "4");
            Call(keypad, "AddInput", "2");
            Call(keypad, "AddInput", "enter");
            Assert.That(display.text, Is.EqualTo("Granted"));
            Assert.That(Get(keypad, "accessWasGranted"), Is.True);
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
        public IEnumerator WordSearchTimeoutRebuildsTheSameBoardAndClearsSelectedCells()
        {
            Component manager = Component("WordSearchManager");
            Component flow = Component("PuzzleStateManager");
            object wordSearchStage = Enum.Parse(RuntimeType("PuzzleStateManager+PuzzleStage"), "Puzzle5");
            Set(flow, "CurrentStage", wordSearchStage);
            Set(flow, "wordSearchManager", manager);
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

            Call(flow, "OnTimerExpired");
            yield return null;

            var rebuilt = (Array)Get(manager, "grid");
            var replacement = (Component)rebuilt.GetValue(1, 1);
            Assert.That(chosen == null, Is.True);
            Assert.That(panel.transform.childCount, Is.EqualTo(16));
            Assert.That(Call(replacement, "GetLetter"), Is.EqualTo(originalLetter));
            Assert.That(Get(replacement, "IsSelected"), Is.False);
            Assert.That(Get(rebuilt.GetValue(0, 1), "IsPlayable"), Is.False);
            Assert.That(Get(manager, "isDragging"), Is.False);
            Assert.That(Get(flow, "CurrentStage"), Is.EqualTo(wordSearchStage));
        }

        [UnityTest]
        public IEnumerator CrosswordTimeoutClearsEnteredLettersAndRestoresPlayableCells()
        {
            Component flow = Component("PuzzleStateManager");
            Component manager = Component("CrosswordManager");
            object stage = Enum.Parse(RuntimeType("PuzzleStateManager+PuzzleStage"), "Puzzle9");
            Set(flow, "CurrentStage", stage);
            Set(flow, "crosswordManager", manager);

            GameObject panel = Object("Crossword grid");
            TMP_InputField template = Input();
            Component cell = template.gameObject.AddComponent(RuntimeType("CrosswordCell"));
            Set(cell, "inputField", template);
            Set(manager, "gridParent", panel.transform);
            Set(manager, "cellPrefab", template.gameObject);
            Call(manager, "GenerateGrid");

            var originalGrid = (Array)Get(manager, "grid");
            var original = (Component)originalGrid.GetValue(2, 2);
            Call(original, "SetLetter", 'x');
            Assert.That(Call(original, "GetLetter"), Is.EqualTo('x'));

            Call(flow, "OnTimerExpired");
            yield return null;

            var grid = (Array)Get(manager, "grid");
            var replacement = (Component)grid.GetValue(2, 2);
            Assert.That(original == null, Is.True);
            Assert.That(panel.transform.childCount, Is.EqualTo(grid.Length));
            Assert.That(Call(replacement, "GetLetter"), Is.EqualTo(' '));
            Assert.That(((TMP_InputField)Get(replacement, "inputField")).interactable, Is.True);
            Assert.That(((TMP_InputField)Get(grid.GetValue(0, 0), "inputField")).interactable, Is.False);
            Assert.That(Get(flow, "CurrentStage"), Is.EqualTo(stage));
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
            EventSystem previousEvents = EventSystem.current;
            EventSystem events = Object("Mobile touch event system").AddComponent<EventSystem>();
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
                var touch = new Touch { fingerId = 8 };
                Root.SetActive(true);
                EventSystem.current = events;
                yield return null;
                Canvas.ForceUpdateCanvases();
                touch.position = RectTransformUtility.WorldToScreenPoint(null, buttonRect.TransformPoint(buttonRect.rect.center));
                Assert.That(Call(controls, "StartsOverUi", touch), Is.True);
                touch.position = RectTransformUtility.WorldToScreenPoint(null, joystick.TransformPoint(joystick.rect.center));
                Assert.That(Call(controls, "StartsOverUi", touch), Is.False);

                void Frame(params Touch[] touches) =>
                    Call(controls, "ReadTouchFrame", true, touches.Length, (Func<int, Touch>)(index => touches[index]));

                var move = new Touch { fingerId = 1, phase = TouchPhase.Began, position = touch.position };
                var look = new Touch
                {
                    fingerId = 2, phase = TouchPhase.Began,
                    position = new Vector2(Screen.width * 0.75f, Screen.height * 0.75f)
                };
                Frame(move, look);
                move.phase = TouchPhase.Moved;
                move.position += Vector2.right * (200f * canvas.scaleFactor);
                look.phase = TouchPhase.Moved;
                look.deltaPosition = new Vector2(12f, -8f);
                Frame(move, look);
                Assert.That(((Vector2)Get(controls, "Movement")).x, Is.EqualTo(1f).Within(0.001f));
                Assert.That(Get(controls, "LookDelta"), Is.EqualTo(look.deltaPosition / Mathf.Min(Screen.width, Screen.height)));

                move.phase = TouchPhase.Ended;
                look.phase = TouchPhase.Canceled;
                Frame(move, look);
                Assert.That(Get(controls, "Movement"), Is.EqualTo(Vector2.zero));
                Assert.That(Get(controls, "LookDelta"), Is.EqualTo(Vector2.zero));

                look.phase = TouchPhase.Began;
                look.position = RectTransformUtility.WorldToScreenPoint(null, buttonRect.TransformPoint(buttonRect.rect.center));
                Frame(look);
                look.phase = TouchPhase.Moved;
                Frame(look);
                Assert.That(Get(controls, "LookDelta"), Is.EqualTo(Vector2.zero));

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
                if (previousEvents != null) EventSystem.current = previousEvents;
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
                Set(clueType, "Instance", null);
                Call(pickup, "ShowSharedDisplay", "  ");
                var open = (IEnumerator)Call(pickup, "ShowSharedDisplaySafe", "ward map");
                Assert.That(open.MoveNext(), Is.True, "Display waits for clue services.");
                Assert.That(panel.activeSelf, Is.False);

                Set(clueType, "Instance", clues);
                LogAssert.Expect(LogType.Warning, "[ClueSystem] ClueUI not present in scene.");
                Assert.That(Call(clues, "TryShowClueImageById", "ward map"), Is.False);
                Set(uiType, "Instance", ui);
                LogAssert.Expect(LogType.Warning, "ClueUI: No panel found for id 'ward map'.");
                Assert.That(open.MoveNext(), Is.False);
                Assert.That(panel.activeSelf, Is.True);
                Assert.That(image.sprite, Is.SameAs(sprite));
                Assert.That(Call(clues, "TryShowClueImageById", ""), Is.False);
                Assert.That(Call(clues, "TryShowClueImageById", "Unknown clue"), Is.False);
                Call(ui, "HideImage");
                Assert.That(panel.activeSelf, Is.False);

                LogAssert.Expect(LogType.Warning, "ClueUI: No panel found for id 'Unknown clue'.");
                LogAssert.Expect(LogType.Warning, "[PickupItem] No shared display found for id 'Unknown clue'.");
                var missing = (IEnumerator)Call(pickup, "ShowSharedDisplaySafe", "Unknown clue");
                Assert.That(missing.MoveNext(), Is.False);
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
        public IEnumerator ClueGridUnlocksTileOpensFullImageAndResetsToLocked()
        {
            Component clues = Component("ClueSystem");
            Component duplicate = Component("ClueSystem", "Duplicate clue manager");
            duplicate.gameObject.SetActive(false);
            Component ui = Component("ClueUI");
            GameObject grid = Object("Clue grid");
            GameObject template = Object("Bare clue tile");
            GameObject detail = Object("Clue detail");
            Image detailImage = Object("Full image").AddComponent<Image>();
            detailImage.transform.SetParent(detail.transform, false);
            Set(clues, "gridParent", grid.transform);
            Set(clues, "clueSlotPrefab", template);
            Set(ui, "detailPanelRoot", detail);
            Set(ui, "detailImage", detailImage);
            Set(ui, "comics", Array.Empty<GameObject>());
            detail.SetActive(false);
            var texture = new Texture2D(6, 2);
            Sprite locked = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f);
            Sprite revealed = Sprite.Create(texture, new Rect(2, 0, 2, 2), Vector2.one * 0.5f);
            Sprite full = Sprite.Create(texture, new Rect(4, 0, 2, 2), Vector2.one * 0.5f);
            object definition = Activator.CreateInstance(RuntimeType("ClueDef"));
            Set(definition, "id", "Ward map");
            Set(definition, "lockedSprite", locked);
            Set(definition, "revealedSprite", revealed);
            Set(definition, "fullImage", full);
            var definitions = (IList)Get(clues, "allClues");
            definitions.Add(definition);
            object withoutDetail = Activator.CreateInstance(RuntimeType("ClueDef"));
            Set(withoutDetail, "id", "Notes");
            Set(withoutDetail, "lockedSprite", locked);
            Set(withoutDetail, "revealedSprite", revealed);
            definitions.Add(withoutDetail);

            Type clueType = clues.GetType();
            Type uiType = ui.GetType();
            Type popupType = RuntimeType("CluePopupUI");
            object previousClues = Get(clueType, "Instance");
            object previousUI = Get(uiType, "Instance");
            object previousPopup = Get(popupType, "Instance");
            Set(clueType, "Instance", null);
            Set(uiType, "Instance", null);
            Set(popupType, "Instance", null);
            try
            {
                Root.SetActive(true);
                duplicate.gameObject.SetActive(true);
                yield return null;
                Assert.That(duplicate == null, Is.True);
                Assert.That(Get(clueType, "Instance"), Is.SameAs(clues));
                Assert.That(grid.transform.childCount, Is.EqualTo(2));
                Transform tile = grid.transform.GetChild(0);
                Image icon = tile.GetComponent<Image>();
                Button button = tile.GetComponent<Button>();
                Assert.That(icon.sprite, Is.SameAs(locked));
                Assert.That(button.interactable, Is.True);
                button.onClick.Invoke();
                Assert.That(detail.activeSelf, Is.False);

                Assert.That(Call(clues, "AddClue", "Ward map"), Is.True);
                Call(clues, "RefreshUI");
                Assert.That(icon.sprite, Is.SameAs(revealed));
                Set(uiType, "Instance", null);
                LogAssert.Expect(LogType.Warning, "[ClueSystem] ClueUI not present in scene.");
                button.onClick.Invoke();
                Assert.That(detail.activeSelf, Is.False);
                Set(uiType, "Instance", ui);
                button.onClick.Invoke();
                Assert.That(detail.activeSelf, Is.True);
                Assert.That(detailImage.sprite, Is.SameAs(full));

                Call(ui, "HideImage");
                Assert.That(Call(clues, "AddClue", "Notes"), Is.True);
                LogAssert.Expect(LogType.Warning, "[ClueSystem] No full image assigned for clue 'Notes'.");
                grid.transform.GetChild(1).GetComponent<Button>().onClick.Invoke();
                LogAssert.Expect(LogType.Warning, "[ClueSystem] Clue 'Notes' does not have a fullImage assigned.");
                Assert.That(Call(clues, "TryShowClueImageById", "Notes"), Is.False);
                Assert.That(detail.activeSelf, Is.False);

                Assert.That(Call(clues, "AddClue", "Stale clue"), Is.True);
                LogAssert.Expect(LogType.Warning, "[ClueSystem] Clicked unknown id 'Stale clue'.");
                Call(clues, "OnSlotClicked", "Stale clue");
                Assert.That(detail.activeSelf, Is.False);

                Call(clues, "ClearAllClues");
                Assert.That(icon.sprite, Is.SameAs(locked));
                button.onClick.Invoke();
                Assert.That(detail.activeSelf, Is.False);
            }
            finally
            {
                Root.SetActive(false);
                Set(clueType, "Instance", previousClues);
                Set(uiType, "Instance", previousUI);
                Set(popupType, "Instance", previousPopup);
                UnityEngine.Object.Destroy(locked);
                UnityEngine.Object.Destroy(revealed);
                UnityEngine.Object.Destroy(full);
                UnityEngine.Object.Destroy(texture);
            }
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
            Component duplicateView = Component("InventoryUIManager", "Duplicate inventory view");
            duplicateView.gameObject.SetActive(false);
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
                duplicateView.gameObject.SetActive(true);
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
                Assert.That(duplicateView == null, Is.True);
                Assert.That(Get(viewType, "Instance"), Is.SameAs(view));
                Assert.That(content.transform.childCount, Is.Zero);
            }
            finally
            {
                Root.SetActive(false);
                Set(inventoryType, "Instance", previousInventory);
                Set(viewType, "Instance", previousView);
            }
        }

        [TestCase("Activity1", false, false)]
        [TestCase("Activity1", true, true)]
        [TestCase("Activity2", true, false)]
        public void CardRightClickPreviewsTheVisibleSideAndCanBeClosed(
            string behavior, bool flipped, bool showsBack)
        {
            Component popup = Component("CardPopupManager");
            GameObject panel = Object("Card popup panel");
            Image display = panel.AddComponent<Image>();
            Set(popup, "popupPanel", panel);
            Set(popup, "cardImageDisplay", display);
            Type popupType = popup.GetType();
            object previous = Get(popupType, "Instance");
            var texture = new Texture2D(2, 2);
            Sprite front = Sprite.Create(texture, new Rect(0, 0, 1, 2), Vector2.one * 0.5f);
            Sprite back = Sprite.Create(texture, new Rect(1, 0, 1, 2), Vector2.one * 0.5f);
            GameObject cardObject = Object("Preview card");
            cardObject.AddComponent<Image>();
            cardObject.AddComponent<CanvasGroup>();
            Component card = cardObject.AddComponent(RuntimeType("DraggableCard"));
            Set(card, "frontSprite", front);
            Set(card, "backSprite", back);
            Set(card, "isFlipped", flipped);
            Set(card, "cardBehavior", Enum.Parse(Get(card, "cardBehavior").GetType(), behavior));
            var pointer = new PointerEventData(null) { button = PointerEventData.InputButton.Left };
            Set(popupType, "Instance", null);

            try
            {
                Root.SetActive(true);
                Assert.That(panel.activeSelf, Is.False);
                Call(card, "OnPointerClick", pointer);
                Assert.That(panel.activeSelf, Is.False);
                pointer.button = PointerEventData.InputButton.Right;
                Call(card, "OnPointerClick", pointer);
                Assert.That(panel.activeSelf, Is.True);
                Assert.That(display.sprite, Is.SameAs(showsBack ? back : front));
                Call(popup, "HidePopup");
                Assert.That(panel.activeSelf, Is.False);
            }
            finally
            {
                Root.SetActive(false);
                Set(popupType, "Instance", previous);
                UnityEngine.Object.Destroy(front);
                UnityEngine.Object.Destroy(back);
                UnityEngine.Object.Destroy(texture);
            }
        }

        [UnityTest]
        public IEnumerator PopupQueueRunsInOrderWhileScaledTimeIsPaused()
        {
            Component popup = Component("CluePopupUI");
            Component pickup = Component("PickupItem");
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
                Call(popup, "Show", "First synthetic message");
                Call(pickup, "ShowPickupPopupRemote", "Second synthetic message");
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
            GameObject comic = Object("Stale comic panel");
            panel.SetActive(false);
            badge.SetActive(false);
            close.gameObject.SetActive(false);
            Set(clue, "detailPanelRoot", panel);
            Set(clue, "detailImage", display);
            Set(clue, "unreadBadgeRoot", badge);
            Set(clue, "unreadText", count);
            Set(clue, "closeButton", close);
            Set(clue, "comics", new[] { comic });

            var texture = new Texture2D(width, height);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * 0.5f);
            try
            {
                Call(clue, "IncrementUnread");
                Call(clue, "IncrementUnread");
                Assert.That(badge.activeSelf, Is.True);
                Assert.That(count.text, Is.EqualTo("2"));

                float gameplayTimeScale = Time.timeScale;
                LogAssert.Expect(LogType.Warning, "[ClueUI] Missing detail image/panel or sprite.");
                Call(clue, "ShowImage", (object)null);
                Assert.That(panel.activeSelf, Is.False);
                Assert.That(close.gameObject.activeSelf, Is.False);
                Assert.That(count.text, Is.EqualTo("2"));
                Assert.That(Time.timeScale, Is.EqualTo(gameplayTimeScale));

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
                Assert.That(comic.activeSelf, Is.False);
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
                GameObject comicRoot = Object("Shared comic root");
                comic.transform.SetParent(comicRoot.transform, false);
                Set(comic, "closeButton", close);
                Set(comic, "closeButtonLabel", label);
                Type slideType = comic.GetType().GetField("slides", Members).FieldType.GetElementType();
                Set(comic, "slides", Array.CreateInstance(slideType, 2));
                Set(comic, "currentIndex", 1);
                Set(comic, "comicClosePropertyKey", "ComicClose_SyntheticFixture");
                Set(comic, "comicCloseRoundPropertyKey", "ComicClose_SyntheticFixture_Round");
                Set(comic, "comicClosedPropertyKey", "ComicClose_SyntheticFixture_Closed");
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

                    properties.Remove("ComicClose_SyntheticFixture_Round");
                    localProperties.Remove("ComicClose_SyntheticFixture");
                    Call(comic, "HandleCloseButtonClicked");
                    Assert.That(label.text, Is.EqualTo("Waiting for remaining players to close"));
                    Assert.That(close.interactable, Is.False);
                    Assert.That(localProperties.Contains("ComicClose_SyntheticFixture"), Is.False);

                    Call(comic, "BeginCloseGateRoundIfNeeded");
                    var changed = (IDictionary)Activator.CreateInstance(properties.GetType());
                    changed["ComicClose_SyntheticFixture_Round"] = properties["ComicClose_SyntheticFixture_Round"];
                    Call(comic, "OnRoomPropertiesUpdate", changed);
                    Assert.That(localProperties["ComicClose_SyntheticFixture"],
                        Is.EqualTo(properties["ComicClose_SyntheticFixture_Round"]));
                    Assert.That(label.text, Is.EqualTo("Waiting for (1 players to close)"));
                    Assert.That(properties["ComicClose_SyntheticFixture_Closed"], Is.False);

                    Set(remote, "<IsInactive>k__BackingField", true);
                    Call(comic, "OnPlayerLeftRoom", remote);
                    Assert.That(properties["ComicClose_SyntheticFixture_Closed"], Is.True);
                    changed.Clear();
                    changed["ComicClose_SyntheticFixture_Closed"] = true;
                    Call(comic, "OnRoomPropertiesUpdate", changed);
                    Assert.That(comic.gameObject.activeSelf, Is.False);
                    Assert.That(comicRoot.activeSelf, Is.False);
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
