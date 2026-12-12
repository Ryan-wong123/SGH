using System;
using System.Collections;
using System.Linq;
using System.Text;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace SGH.Tests
{
    public class SessionAndAnalyticsTests : GameTestFixture
    {
        [Test]
        public void PhotonIdentityIsGeneratedOnceAndRestoredAfterAuthStateIsCleared()
        {
            Type network = RuntimeType("Network");
            Type photon = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Pun.PhotonNetwork")).First(type => type != null);
            var authProperty = photon.GetProperty("AuthValues");
            object previousAuth = authProperty.GetValue(null);
            string key = (string)Get(network, "PhotonUserIdPrefKey");
            bool hadId = PlayerPrefs.HasKey(key);
            string previousId = PlayerPrefs.GetString(key);
            try
            {
                authProperty.SetValue(null, null);
                PlayerPrefs.DeleteKey(key);
                Call(network, "EnsurePersistentUserId");
                string generated = PlayerPrefs.GetString(key);
                Assert.That(Guid.TryParseExact(generated, "N", out _), Is.True);
                Assert.That(Get(authProperty.GetValue(null), "UserId"), Is.EqualTo(generated));

                authProperty.SetValue(null, null);
                Call(network, "EnsurePersistentUserId");
                Assert.That(PlayerPrefs.GetString(key), Is.EqualTo(generated));
                Assert.That(Get(authProperty.GetValue(null), "UserId"), Is.EqualTo(generated));
            }
            finally
            {
                authProperty.SetValue(null, previousAuth);
                if (hadId) PlayerPrefs.SetString(key, previousId);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void CreateRoomButtonRejectsEmptyAndAlreadyListedNames()
        {
            Component manager = Component("CreateRoomManager");
            TMP_InputField name = Input();
            var placeholder = Object("Room name hint").AddComponent<TextMeshProUGUI>();
            name.placeholder = placeholder;
            var capacity = Object("Room capacity").AddComponent<Dropdown>();
            capacity.options.Add(new Dropdown.OptionData("4"));
            Button create = Object("Create room").AddComponent<Button>();
            Button toggle = Object("Show room form").AddComponent<Button>();
            GameObject panel = Object("Room form");
            panel.SetActive(false);
            Set(manager, "roomNameInput", name);
            Set(manager, "maxPlayersDropdown", capacity);
            Set(manager, "createRoomButton", create);
            Set(manager, "togglecreateRoomPanelButton", toggle);
            Set(manager, "createRoomPanel", panel);
            Call(manager, "Start");
            toggle.onClick.Invoke();
            Assert.That(panel.activeSelf, Is.True);
            create.onClick.Invoke();
            Assert.That(placeholder.text, Is.EqualTo("Room name required"));

            var cache = (IDictionary)Get(manager, "cachedRoomList");
            Type roomType = cache.GetType().GetGenericArguments()[1];
            var update = (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(roomType));
            object room = Activator.CreateInstance(roomType, Members, null,
                new object[] { "Synthetic room", null }, null);
            update.Add(room);
            Call(manager, "OnRoomListUpdate", update);
            Assert.That(cache.Contains("Synthetic room"), Is.True);
            name.text = "Synthetic room";
            create.onClick.Invoke();
            Assert.That(name.text, Is.Empty);
            Assert.That(placeholder.text, Is.EqualTo("Room name exists"));
            Assert.That(Get(manager, "isCreatingRoom"), Is.False);

            Set(room, "isOpen", false);
            Call(manager, "OnRoomListUpdate", update);
            Assert.That(cache.Contains("Synthetic room"), Is.False);
            toggle.onClick.Invoke();
            Assert.That(panel.activeSelf, Is.False);
        }

        [TestCase(null)]
        [TestCase("7")]
        [TestCase("unknown|4")]
        [TestCase("7|unknown")]
        public void CsvSkipsAttemptKeysThatCannotIdentifyAPlayerAndPuzzle(string key)
        {
            Type logger = RuntimeType("GameSessionCsvLogger");
            Type stage = RuntimeType("PuzzleStateManager+PuzzleStage");
            object[] args = { key, 0, Enum.ToObject(stage, 0) };
            Assert.That(Call(logger, "TryParseAttemptKey", args), Is.False);

            args[0] = "7|4";
            Assert.That(Call(logger, "TryParseAttemptKey", args), Is.True);
            Assert.That(args[1], Is.EqualTo(7));
            Assert.That(args[2], Is.EqualTo(Enum.ToObject(stage, 4)));
        }

        [Test]
        public void CsvFileNameUsesOfflineFallbackAndReplacesInvalidCharacters()
        {
            Type logger = RuntimeType("GameSessionCsvLogger");
            char separator = System.IO.Path.DirectorySeparatorChar;
            Assert.That(Call(logger, "SanitizeFileName", "  "), Is.EqualTo("Offline"));
            Assert.That(Call(logger, "SanitizeFileName", $"  Team{separator}Room  "), Is.EqualTo("Team_Room"));
        }

        [TestCase("  Cabinet opened  ", "ward_map", "Cabinet opened")]
        [TestCase(" ", " ward_map ", "Clue picked up: ward map")]
        [TestCase(null, null, "Clue picked up: New clue")]
        public void ClueRewardPopupUsesAuthoredMessageOrReadableFallback(
            string message, string clueId, string expected)
        {
            Component flow = Component("PuzzleStateManager");
            object reward = Nested("PuzzleStateManager", "PuzzleClueReward");
            Set(reward, "popupMessage", message);
            Set(reward, "clueId", clueId);

            Assert.That(Call(flow, "BuildCluePopupText", reward), Is.EqualTo(expected));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RoomExitClearsLocalRewardAndInsulinState(bool disconnected)
        {
            Component flow = Component("PuzzleStateManager");
            object rewards = Get(flow, "locallyGrantedClueRewards");
            Type stage = RuntimeType("PuzzleStateManager+PuzzleStage");
            Call(rewards, "Add", Enum.Parse(stage, "Puzzle9"));
            Set(flow, "minimumInsulinRevision", 8);
            Set(flow, "appliedInsulinRevision", 8);
            Set(flow, "appliedInsulinPart", 2);

            if (disconnected)
            {
                Type cause = flow.GetType().GetMethod("OnDisconnected", Members).GetParameters()[0].ParameterType;
                Call(flow, "OnDisconnected", Enum.ToObject(cause, 0));
            }
            else
            {
                Call(flow, "OnLeftRoom");
            }

            Assert.That(Get(rewards, "Count"), Is.Zero);
            Assert.That(Get(flow, "minimumInsulinRevision"), Is.Zero);
            Assert.That(Get(flow, "appliedInsulinRevision"), Is.EqualTo(-1));
            Assert.That(Get(flow, "appliedInsulinPart"), Is.EqualTo(-1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PuzzleCompletionRespectsPersistentTriggersOutsideARoom(bool persistent)
        {
            Component flow = Component("PuzzleStateManager");
            Component trigger = Component("PuzzleTrigger", "Puzzle fixture");
            Set(trigger, "dontDestroyOnCompletion", persistent);

            Call(flow, "HidePuzzleTriggerOnCompletion", trigger.gameObject);

            Assert.That(trigger.gameObject.activeSelf, Is.EqualTo(persistent));
            Assert.That(trigger != null, Is.True);
        }

        [SetUp]
        public void ClearSyntheticCredentials() { Call(RuntimeType("SessionSmtpCredentials"), "Clear"); }

        [TearDown]
        public void RemoveSyntheticCredentials() { Call(RuntimeType("SessionSmtpCredentials"), "Clear"); }

        [Test]
        public void HomeEntryValidatesEachFieldAndMasksSyntheticPassword()
        {
            Component network = Component("Network");
            TMP_InputField input = Input();
            var placeholder = Object("Entry prompt").AddComponent<TextMeshProUGUI>();
            input.placeholder = placeholder;
            Button button = Object("Continue").AddComponent<Button>();
            var label = Object("Button label").AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(button.transform, false);
            Set(network, "usernameInput", input);
            Set(network, "goToRoomListButton", button);

            Call(network, "HandleHomePanelContinue");
            Assert.That(placeholder.text, Is.EqualTo("username is required"));
            input.text = " Synthetic player ";
            Call(network, "HandleHomePanelContinue");
            Assert.That(Get(network, "pendingUsername"), Is.EqualTo("Synthetic player"));
            Assert.That(placeholder.text, Is.EqualTo("Sender Gmail address"));
            Assert.That(input.contentType, Is.EqualTo(TMP_InputField.ContentType.EmailAddress));
            Assert.That(label.text, Is.EqualTo("Continue"));

            input.text = "invalid-sender";
            Call(network, "HandleHomePanelContinue");
            Assert.That(Get(network, "homeEntryStep").ToString(), Is.EqualTo("SenderEmail"));
            Assert.That(input.text, Is.Empty);
            input.text = "sender@example.invalid";
            Call(network, "HandleHomePanelContinue");
            Assert.That(placeholder.text, Is.EqualTo("Gmail app password"));
            Assert.That(input.contentType, Is.EqualTo(TMP_InputField.ContentType.Password));

            Call(network, "HandleHomePanelContinue");
            Assert.That(Get(network, "homeEntryStep").ToString(), Is.EqualTo("GmailAppPassword"));
            input.text = "synthetic test password";
            Call(network, "HandleHomePanelContinue");
            Assert.That(input.text, Is.Empty);
            Assert.That(input.contentType, Is.EqualTo(TMP_InputField.ContentType.EmailAddress));
            Assert.That(placeholder.text, Is.EqualTo("Recipient email (for the CSV)"));

            input.text = "invalid-recipient";
            Call(network, "HandleHomePanelContinue");
            Assert.That(Get(network, "homeEntryStep").ToString(), Is.EqualTo("RecipientEmail"));
            Assert.That(input.text, Is.Empty);

            Type photon = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Pun.PhotonNetwork")).First(type => type != null);
            var nickname = photon.GetProperty("NickName");
            object previousNickname = nickname.GetValue(null);
            string legacyKey = (string)Get(network.GetType(), "LegacyPhotonNicknamePrefKey");
            bool hadLegacyName = PlayerPrefs.HasKey(legacyKey);
            string previousLegacyName = PlayerPrefs.GetString(legacyKey);
            Set(network, "initialInputPlaceholder", "Enter username");
            Set(network, "initialContinueButtonLabel", "Start");
            try
            {
                PlayerPrefs.SetString(legacyKey, "Synthetic old nickname");
                nickname.SetValue(null, "Synthetic current nickname");
                Call(network, "ClearLegacySavedNickname");
                Assert.That(PlayerPrefs.HasKey(legacyKey), Is.False);
                Assert.That(nickname.GetValue(null), Is.Empty);
                Assert.That(Get(network, "homeEntryStep").ToString(), Is.EqualTo("Username"));
                Assert.That(Get(network, "pendingUsername"), Is.Empty);
                Assert.That(input.contentType, Is.EqualTo(TMP_InputField.ContentType.Standard));
                Assert.That(placeholder.text, Is.EqualTo("Enter username"));
                Assert.That(label.text, Is.EqualTo("Start"));
            }
            finally
            {
                nickname.SetValue(null, previousNickname);
                if (hadLegacyName) PlayerPrefs.SetString(legacyKey, previousLegacyName);
                else PlayerPrefs.DeleteKey(legacyKey);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void RoomControlsInitializeAndRouteClicksWithoutAConnection()
        {
            Type photon = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Pun.PhotonNetwork")).First(type => type != null);
            Assert.That(Get(photon, "IsConnected"), Is.False);
            var autoSync = photon.GetProperty("AutomaticallySyncScene");
            object previousAutoSync = autoSync.GetValue(null);
            Component join = Component("JoinRoomManager");
            Button refresh = Object("Refresh rooms").AddComponent<Button>();
            Button start = Object("Start game").AddComponent<Button>();
            Button confirm = Object("Confirm join").AddComponent<Button>();
            Button toggle = Object("Toggle rooms").AddComponent<Button>();
            GameObject panel = Object("Room list");
            var selected = Object("Selected room").AddComponent<TextMeshProUGUI>();
            var feedback = Object("Join feedback").AddComponent<TextMeshProUGUI>();
            TMP_InputField password = Input("old room code");
            Set(join, "refreshButton", refresh);
            Set(join, "startGameButton", start);
            Set(join, "confirmJoinRoomButton", confirm);
            Set(join, "toggleRoomListPanelButton", toggle);
            Set(join, "roomListPanel", panel);
            Set(join, "selectedRoomLabelText", selected);
            Set(join, "joinRoomFeedbackText", feedback);
            Set(join, "roomPasswordInputField", password);

            try
            {
                Call(join, "Start");
                Assert.That(autoSync.GetValue(null), Is.True);
                Assert.That(selected.text, Is.EqualTo("Selected Room: None"));
                Assert.That(password.text, Is.Empty);
                toggle.onClick.Invoke();
                Assert.That(panel.activeSelf, Is.False);
                toggle.onClick.Invoke();
                Assert.That(panel.activeSelf, Is.True);
                confirm.onClick.Invoke();
                Assert.That(feedback.text, Is.EqualTo("Select a room first."));
                feedback.text = string.Empty;
                password.onSubmit.Invoke("unused");
                Assert.That(feedback.text, Is.EqualTo("Select a room first."));
                LogAssert.Expect(LogType.Log, "Refreshing room list");
                refresh.onClick.Invoke();
                start.onClick.Invoke();
                Assert.That(Get(photon, "CurrentRoom"), Is.Null);
            }
            finally
            {
                autoSync.SetValue(null, previousAutoSync);
            }
        }

        [Test]
        public void ConnectionCallbacksClearRetryStateAndDoNotReconnectWithoutARoom()
        {
            Component lobby = Component("Network");
            Type type = lobby.GetType();
            Type photon = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Pun.PhotonNetwork")).First(candidate => candidate != null);
            Type cause = lobby.GetType().GetMethod("OnDisconnected").GetParameters()[0].ParameterType;
            string cacheKey = (string)Get(type, "RejoinRoomPrefKey");
            bool hadCache = PlayerPrefs.HasKey(cacheKey);
            string previousCache = PlayerPrefs.GetString(cacheKey);
            object previousAttempt = Get(type, "isAttemptingStoredRoomRejoin");
            object previousReconnect = Get(type, "isReconnectingToMaster");
            object previousLeave = Get(type, "leavingRejectedStoredRoomRejoin");

            try
            {
                Assert.That(Get(photon, "IsConnected"), Is.False);
                PlayerPrefs.DeleteKey(cacheKey);
                Set(type, "isReconnectingToMaster", true);
                Call(lobby, "OnConnectedToMaster");
                Assert.That(Get(type, "isReconnectingToMaster"), Is.False);

                object reason = Enum.Parse(cause, "DisconnectByClientLogic");
                LogAssert.Expect(LogType.Error, "Disconnected from Photon: DisconnectByClientLogic");
                Call(lobby, "OnDisconnected", reason);
                Assert.That(Get(type, "isReconnectingToMaster"), Is.False);
                Assert.That(Get(photon, "IsConnected"), Is.False);

                PlayerPrefs.SetString(cacheKey, "Synthetic room");
                Set(type, "isAttemptingStoredRoomRejoin", true);
                Set(type, "leavingRejectedStoredRoomRejoin", false);
                Call(lobby, "OnLeftRoom");
                Assert.That(PlayerPrefs.GetString(cacheKey), Is.EqualTo("Synthetic room"));
                Call(Component("GameManager"), "OnLeftRoom");
                Assert.That(PlayerPrefs.GetString(cacheKey), Is.EqualTo("Synthetic room"));
                Set(type, "leavingRejectedStoredRoomRejoin", true);
                Call(lobby, "OnLeftRoom");
                Assert.That(PlayerPrefs.HasKey(cacheKey), Is.False);
                Assert.That(Get(type, "isAttemptingStoredRoomRejoin"), Is.False);
                Assert.That(Get(type, "leavingRejectedStoredRoomRejoin"), Is.False);
            }
            finally
            {
                Set(type, "isAttemptingStoredRoomRejoin", previousAttempt);
                Set(type, "isReconnectingToMaster", previousReconnect);
                Set(type, "leavingRejectedStoredRoomRejoin", previousLeave);
                if (hadCache)
                    PlayerPrefs.SetString(cacheKey, previousCache);
                else
                    PlayerPrefs.DeleteKey(cacheKey);
                PlayerPrefs.Save();
            }
        }

        [TestCase("None", "Select a room first.", true)]
        [TestCase("Removed", "Select a room to enter its password.", true)]
        [TestCase("Waiting", "Incorrect password.", false)]
        [TestCase("Started", "This game is already in progress.", false)]
        [TestCase("Cached", "Could not start rejoining. Try again after reconnecting.", false)]
        public void RoomJoinRejectsInvalidSelections(string selection, string message, bool cleared)
        {
            Component join = Component("JoinRoomManager");
            TMP_Text feedback = Object("Join feedback").AddComponent<TextMeshProUGUI>();
            TMP_Text selected = Object("Selected room").AddComponent<TextMeshProUGUI>();
            TMP_InputField password = Input();
            Set(join, "joinRoomFeedbackText", feedback);
            Set(join, "selectedRoomLabelText", selected);
            Set(join, "roomPasswordInputField", password);

            if (selection != "None")
            {
                string roomName = "Test room " + Guid.NewGuid().ToString("N");
                var rooms = (IDictionary)Get(join, "cachedRoomList");
                if (selection != "Removed")
                {
                    var constructor = rooms.GetType().GetGenericArguments()[1].GetConstructors(Members).Single();
                    var properties = (IDictionary)Activator.CreateInstance(constructor.GetParameters()[1].ParameterType);
                    properties["RoomPassword"] = "test-room-code";
                    properties["GameStarted"] = selection == "Started" || selection == "Cached";
                    rooms.Add(roomName, constructor.Invoke(new object[] { roomName, properties }));
                }
                Call(join, "SelectRoom", roomName);
                password.text = "wrong-code";
            }

            if (selection == "Cached")
            {
                Type photon = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(assembly => assembly.GetType("Photon.Pun.PhotonNetwork"))
                    .Single(type => type != null);
                Assert.That(Get(photon, "IsConnected"), Is.False);
                string cacheKey = (string)Get(RuntimeType("Network"), "RejoinRoomPrefKey");
                bool hadCache = PlayerPrefs.HasKey(cacheKey);
                string previousRoom = PlayerPrefs.GetString(cacheKey);
                try
                {
                    PlayerPrefs.SetString(cacheKey, (string)Get(join, "selectedRoomName"));
                    LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("^RejoinRoom failed"));
                    Call(join, "JoinSelectedRoom");
                    Assert.That(Get(join, "isAttemptingListedGameRejoin"), Is.False);
                }
                finally
                {
                    if (hadCache)
                        PlayerPrefs.SetString(cacheKey, previousRoom);
                    else
                        PlayerPrefs.DeleteKey(cacheKey);
                }
            }
            else
            {
                Call(join, "JoinSelectedRoom");
            }

            Assert.That(feedback.text, Is.EqualTo(message));
            Assert.That(string.IsNullOrEmpty((string)Get(join, "selectedRoomName")), Is.EqualTo(cleared));
            if (selection == "Removed")
            {
                Assert.That(selected.text, Is.EqualTo("Selected Room: None"));
                Assert.That(password.text, Is.Empty);
            }
        }

        [Test]
        public void DisconnectedRoomListRefreshClearsStaleLobbyLeaveRequest()
        {
            Component join = Component("JoinRoomManager");
            Set(join, "refreshLobbyAfterLeave", true);

            Call(join, "RefreshRoomList");

            Assert.That(Get(join, "refreshLobbyAfterLeave"), Is.False);
            Call(join, "OnLeftLobby");
            Assert.That(Get(join, "refreshLobbyAfterLeave"), Is.False);
        }

        [TestCase(null, null, false)]
        [TestCase("Synthetic room", "Lobby", false)]
        [TestCase("Synthetic room", null, true)]
        public void GameplayDisconnectResetsSpawnWithoutStartingUnneededReconnect(
            string cachedRoom, string targetScene, bool alreadyReconnecting)
        {
            Component game = Component("GameManager");
            Set(game, "hasSpawned", true);
            Set(game, "targetSceneName", targetScene);
            Set(game, "isReconnectingToGameplayRoom", alreadyReconnecting);
            Type cause = game.GetType().GetMethods(Members)
                .Single(method => method.Name == "OnDisconnected").GetParameters()[0].ParameterType;
            string cacheKey = (string)Get(RuntimeType("Network"), "RejoinRoomPrefKey");
            bool hadCache = PlayerPrefs.HasKey(cacheKey);
            string previousRoom = PlayerPrefs.GetString(cacheKey);
            try
            {
                if (cachedRoom == null)
                    PlayerPrefs.DeleteKey(cacheKey);
                else
                    PlayerPrefs.SetString(cacheKey, cachedRoom);

                Call(game, "OnDisconnected", Enum.ToObject(cause, 0));

                Assert.That(Get(game, "hasSpawned"), Is.False);
                Assert.That(Get(game, "isAttemptingGameplayRejoin"), Is.False);
                Assert.That(Get(game, "isReconnectingToGameplayRoom"), Is.EqualTo(alreadyReconnecting));
                Assert.That(PlayerPrefs.GetString(cacheKey), Is.EqualTo(cachedRoom ?? string.Empty));
            }
            finally
            {
                if (hadCache)
                    PlayerPrefs.SetString(cacheKey, previousRoom);
                else
                    PlayerPrefs.DeleteKey(cacheKey);
            }
        }

        [TestCase("JoinFailedFoundActiveJoiner", true)]
        [TestCase("JoinFailedWithRejoinerNotFound", false)]
        public void FailedStoredRejoinKeepsTheRoomOnlyWhileTheOldActorIsActive(string codeName, bool keepsRoom)
        {
            Component network = Component("Network");
            Type networkType = network.GetType();
            Type errorCode = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Realtime.ErrorCode")).Single(type => type != null);
            string cacheKey = (string)Get(networkType, "RejoinRoomPrefKey");
            bool hadCache = PlayerPrefs.HasKey(cacheKey);
            string previousRoom = PlayerPrefs.GetString(cacheKey);
            object previousAttempt = Get(networkType, "isAttemptingStoredRoomRejoin");
            object previousReconnect = Get(networkType, "isReconnectingToMaster");
            object previousLeave = Get(networkType, "leavingRejectedStoredRoomRejoin");
            try
            {
                var home = Object("Home");
                home.SetActive(false);
                var join = Component("JoinRoomManager");
                var waiting = Object("Waiting room");
                var list = Object("Room list");
                Set(network, "homePanel", home);
                Set(network, "joinRoomManager", join);
                Set(join, "roomPanel", waiting);
                Set(join, "roomListPanel", list);
                PlayerPrefs.SetString(cacheKey, "Synthetic cached room");
                Set(networkType, "isAttemptingStoredRoomRejoin", true);

                Call(network, "OnJoinRoomFailed", Convert.ToInt16(Get(errorCode, codeName)), "Synthetic result");

                Assert.That(home.activeSelf, Is.True);
                Assert.That(waiting.activeSelf, Is.False);
                Assert.That(list.activeSelf, Is.False);
                Assert.That(PlayerPrefs.HasKey(cacheKey), Is.EqualTo(keepsRoom));
                Assert.That(Get(networkType, "isAttemptingStoredRoomRejoin"), Is.False);
            }
            finally
            {
                Set(networkType, "isAttemptingStoredRoomRejoin", previousAttempt);
                Set(networkType, "isReconnectingToMaster", previousReconnect);
                Set(networkType, "leavingRejectedStoredRoomRejoin", previousLeave);
                if (hadCache)
                    PlayerPrefs.SetString(cacheKey, previousRoom);
                else
                    PlayerPrefs.DeleteKey(cacheKey);
                PlayerPrefs.Save();
            }
        }

        [TestCase("JoinFailedFoundActiveJoiner", "Your old connection is still active. Wait a moment, then retry.")]
        [TestCase("JoinFailedWithRejoinerNotFound", "Rejoin failed. Your previous player slot may have expired.")]
        public void ListedRejoinFailureExplainsRetryOrExpiredSlot(string codeName, string expected)
        {
            Component join = Component("JoinRoomManager");
            var feedback = Object("Rejoin feedback").AddComponent<TextMeshProUGUI>();
            Set(join, "joinRoomFeedbackText", feedback);
            Set(join, "isAttemptingListedGameRejoin", true);
            Type errorCode = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Realtime.ErrorCode")).Single(type => type != null);

            Call(join, "OnJoinRoomFailed", Convert.ToInt16(Get(errorCode, codeName)), "Synthetic result");

            Assert.That(feedback.text, Is.EqualTo(expected));
            Assert.That(Get(join, "isAttemptingListedGameRejoin"), Is.False);
        }

        [Test]
        public void PictureGridSnapshotReportsWrongImageNamesAndOmitsSubmitControls()
        {
            Component flow = Component("PuzzleStateManager");
            Component manager = Component("PictureGridManager");
            Set(flow, "CurrentStage", Enum.Parse(RuntimeType("PuzzleStateManager+PuzzleStage"), "Puzzle3"));
            Set(flow, "pictureGridManager", manager);
            GameObject panel = Object("Picture grid");
            Set(flow, "currentPuzzlePanel", panel);
            var buttons = new System.Collections.Generic.List<Button>();
            var texture = new Texture2D(2, 2);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f);
            try
            {
                sprite.name = "Wrong image";
                foreach (string name in new[] { "Correct choice", "Wrong choice", "Submit" })
                {
                    GameObject choice = Object(name);
                    choice.transform.SetParent(panel.transform, false);
                    Image image = choice.AddComponent<Image>();
                    Button button = choice.AddComponent<Button>();
                    Component state = choice.AddComponent(RuntimeType("PhotonSyncedUIButtonColor"));
                    Set(state, "isSelected", true);
                    if (name == "Wrong choice")
                        image.sprite = sprite;
                    if (name != "Submit")
                        buttons.Add(button);
                }
                Set(manager, "pictureButtons", buttons);
                Set(manager, "correctIndexes", new System.Collections.Generic.List<int> { 0 });

                Assert.That(Call(flow, "BuildCurrentAnswerSnapshot", false), Is.EqualTo("SelectedButton=Wrong image"));
                Assert.That(Call(flow, "BuildCurrentAnswerSnapshot", true),
                    Is.EqualTo("SelectedButton=Correct choice; SelectedButton=Wrong image"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [TestCase(5, "wordSearchManager", "WordSearchManager", "Fluoroquinolones")]
        [TestCase(9, "crosswordManager", "CrosswordManager", "Across clue 2=lispro")]
        public void SolvedGridAnalyticsUsesTheAuthoredAnswerReference(
            int stage, string managerField, string managerType, string expectedEntry)
        {
            Component flow = Component("PuzzleStateManager");
            Component manager = Component(managerType);
            Set(flow, managerField, manager);
            Set(flow, "CurrentStage", Enum.ToObject(RuntimeType("PuzzleStateManager+PuzzleStage"), stage));

            string snapshot = (string)Call(flow, "BuildCurrentAnswerSnapshot", true);

            Assert.That(snapshot, Does.Contain(expectedEntry));
            Assert.That(snapshot, Is.EqualTo(Call(manager, "GetCorrectAnswerSnapshot")));
        }

        [Test]
        public void SurvivalCardSnapshotsReportOnlyWrongAnswersForTheActivePart()
        {
            Component flow = Component("PuzzleStateManager");
            Component manager = Component("Activity2PuzzleManager");
            Set(flow, "CurrentStage", Enum.Parse(RuntimeType("PuzzleStateManager+PuzzleStage"), "Puzzle4"));
            Set(flow, "activity2PuzzleManager", manager);
            GameObject cards = Object("Survival cards");
            GameObject numbers = Object("Survival numbers");
            numbers.SetActive(false);
            Set(manager, "panel1", cards);
            Set(manager, "panel2", numbers);

            for (int i = 1; i <= 2; i++)
            {
                Component slot = Component("Activity2DropSlot", $"Card {i}");
                slot.transform.SetParent(cards.transform, false);
                Set(slot, "stepName", "Expected step");
                Component card = Component("DraggableCard", $"Selected card {i}");
                card.transform.SetParent(slot.transform, false);
                Set(card, "stepName", i == 1 ? "Expected step" : "Different step");
            }

            TMP_InputField first = Input("15", "Input First");
            TMP_InputField second = Input(" 5 ", "Input Second");
            first.transform.SetParent(numbers.transform, false);
            second.transform.SetParent(numbers.transform, false);
            Set(manager, "input1", first);
            Set(manager, "input2", second);

            Type stateType = flow.GetType();
            object previous = Get(stateType, "Instance");
            Set(stateType, "Instance", flow);
            try
            {
                Assert.That(Call(flow, "BuildCurrentAnswerSnapshot", false), Is.EqualTo("Slot_2=[Different step]"));
                Assert.That(Call(flow, "BuildCurrentAnswerSnapshot", true),
                    Is.EqualTo("Slot_1=[Expected step]; Slot_2=[Different step]"));

                cards.SetActive(false);
                numbers.SetActive(true);
                Assert.That(Call(flow, "BuildCurrentAnswerSnapshot", false), Is.EqualTo("Second = 5"));
                Assert.That(Call(flow, "BuildCurrentAnswerSnapshot", true),
                    Is.EqualTo("Input First = 15; Input Second =  5"));
            }
            finally
            {
                Set(stateType, "Instance", previous);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DeathLapsesSnapshotsPairSecondPageAnswersWithTheirFirstPageClues(bool useImageNames)
        {
            Component flow = Component("PuzzleStateManager");
            Component manager = Component("DeathLapsesManager");
            Set(flow, "CurrentStage", Enum.Parse(RuntimeType("PuzzleStateManager+PuzzleStage"), "Puzzle11"));
            Set(flow, "deathLapsesManager", manager);
            Set(manager, "stage1Completed", true);

            GameObject panel = Object("Lapses panel");
            Set(flow, "currentPuzzlePanel", panel);
            Component clue = Component("Activity9DropSlot", "First page clue");
            clue.transform.SetParent(panel.transform, false);
            clue.tag = "Stage1Slot";
            Set(clue, "stage1Answer", "expected answer");
            Component firstCard = Component("DraggableCard");
            firstCard.transform.SetParent(clue.transform, false);
            Set(firstCard, "lapsesAnswer", "first page card");

            Component match = Component("Activity9DropSlot", "Second page slot");
            match.transform.SetParent(panel.transform, false);
            match.tag = "Stage2Slot";
            Set(match, "linkedStage1Slot", clue);
            Component secondCard = Component("DraggableCard");
            secondCard.transform.SetParent(match.transform, false);
            Set(secondCard, "lapsesAnswer", "different answer");

            var texture = new Texture2D(2, 2);
            Sprite clueImage = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f);
            Sprite answerImage = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f);
            try
            {
                clueImage.name = "Clue image";
                answerImage.name = "Answer image";
                if (useImageNames)
                {
                    Set(firstCard, "frontSprite", clueImage);
                    Set(secondCard, "frontSprite", answerImage);
                }

                Assert.That(Call(flow, "BuildCurrentAnswerSnapshot", false), Is.EqualTo(
                    useImageNames ? "Clue image = Answer image" : "expected answer = different answer"));

                Set(secondCard, "lapsesAnswer", "expected answer");
                Assert.That(Call(flow, "BuildCurrentAnswerSnapshot", false), Is.EqualTo("No answer selected"));
                Assert.That(Call(flow, "BuildCurrentAnswerSnapshot", true), Is.EqualTo(
                    useImageNames ? "Clue image = Answer image" : "expected answer = expected answer"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clueImage);
                UnityEngine.Object.DestroyImmediate(answerImage);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [TestCase(4, "activity2PuzzleManager", "Activity2PuzzleManager", 2)]
        [TestCase(6, "diaryPuzzleManager", "DiaryPuzzleManager", 3)]
        [TestCase(10, "insulinPuzzleManager", "InsulinPuzzleManager", 2)]
        [TestCase(11, "deathLapsesManager", "DeathLapsesManager", 2)]
        public void AnalyticsUsesCurrentMultipartSectionOnlyForTheActivePuzzle(
            int stage, string managerField, string managerType, int part)
        {
            Component flow = Component("PuzzleStateManager");
            Component manager = Component(managerType);
            Type stageType = RuntimeType("PuzzleStateManager+PuzzleStage");
            Set(flow, "CurrentStage", Enum.ToObject(stageType, stage));
            Assert.That(Call(flow, "GetCurrentPuzzleAnalyticsPart"), Is.EqualTo(0));
            Set(flow, managerField, manager);
            Assert.That(Call(flow, "GetCurrentPuzzleAnalyticsPart"), Is.EqualTo(1));

            switch (stage)
            {
                case 6:
                    Set(manager, "currentStage", part);
                    break;
                case 11:
                    Set(manager, "stage1Completed", true);
                    break;
                default:
                    Set(manager, "panel2", Object("Second puzzle part"));
                    break;
            }
            Assert.That(Call(flow, "GetCurrentPuzzleAnalyticsPart"), Is.EqualTo(part));
            Set(flow, "CurrentStage", Enum.ToObject(stageType, 3));
            Assert.That(Call(flow, "GetCurrentPuzzleAnalyticsPart"), Is.EqualTo(0));
        }

        [TestCase(null, false)]
        [TestCase("", false)]
        [TestCase("   ", false)]
        [TestCase("not-an-email", false)]
        [TestCase("Test Person <sender@example.invalid>", false)]
        [TestCase(" sender@example.invalid ", true)]
        public void EmailValidationRejectsInvalidAndDisplayNameForms(string value, bool expected)
        {
            foreach (string method in new[] { "TrySetSenderEmail", "TrySetRecipientEmail" })
            {
                object[] args = { value, null };
                Assert.That(Call(RuntimeType("SessionSmtpCredentials"), method, args), Is.EqualTo(expected));
                Assert.That(args[1] == null, Is.EqualTo(expected));
            }
        }

        [Test]
        public void CredentialsRequireAllThreeValuesNormalizePasswordAndClear()
        {
            Type type = RuntimeType("SessionSmtpCredentials");
            Assert.That(Call(type, "TryGetCredentials", new object[] { null, null, null }), Is.False);
            Call(type, "TrySetSenderEmail", new object[] { " sender@example.invalid ", null });
            Call(type, "TrySetAppPassword", new object[] { " synthetic test password ", null });
            Assert.That(Call(type, "TryGetCredentials", new object[] { null, null, null }), Is.False);
            Call(type, "TrySetRecipientEmail", new object[] { "recipient@example.invalid", null });
            object[] result = { null, null, null };
            Assert.That(Call(type, "TryGetCredentials", result), Is.True);
            Assert.That(result, Is.EqualTo(new[] { "sender@example.invalid", "synthetictestpassword", "recipient@example.invalid" }));
            Call(type, "Clear");
            Assert.That(Call(type, "TryGetCredentials", result), Is.False);
            Assert.That(result, Is.All.Null);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void EmptyAppPasswordIsRejected(string password)
        {
            Assert.That(Call(RuntimeType("SessionSmtpCredentials"), "TrySetAppPassword", new object[] { password, null }), Is.False);
        }

        [TestCase("https://example.invalid/api/gameplay-csv", true, true)]
        [TestCase("http://localhost:5177/api/gameplay-csv", true, true)]
        [TestCase("http://127.0.0.1:5177/api/gameplay-csv", true, true)]
        [TestCase("http://example.invalid/api/gameplay-csv", true, false)]
        [TestCase("ftp://example.invalid/data", true, false)]
        [TestCase("relative/path", true, false)]
        [TestCase("", true, false)]
        [TestCase("https://example.invalid/api/gameplay-csv", false, false)]
        public void BackendSettingsRequireHttpsExceptEditorLoopback(string url, bool enabled, bool expected)
        {
            var settings = ScriptableObject.CreateInstance(RuntimeType("SmtpEmailSettings"));
            try
            {
                Set(settings, "emailApiUrl", url); Set(settings, "enableSending", enabled);
                object[] args = { null };
                Assert.That(Call(settings, "IsConfigured", args), Is.EqualTo(expected));
                Assert.That(args[0] == null, Is.EqualTo(expected));
            }
            finally { UnityEngine.Object.DestroyImmediate(settings); }
        }

        [TestCase(1, 0, false)]
        [TestCase(3, 0, false)]
        [TestCase(4, 1, false)]
        [TestCase(4, 2, true)]
        [TestCase(5, 0, true)]
        [TestCase(6, 1, true)]
        [TestCase(6, 2, true)]
        [TestCase(6, 3, true)]
        [TestCase(7, 0, false)]
        [TestCase(8, 0, true)]
        [TestCase(9, 0, true)]
        [TestCase(10, 1, false)]
        [TestCase(10, 2, false)]
        [TestCase(11, 1, false)]
        [TestCase(11, 2, false)]
        public void IndividualAnalyticsExclusionsArePreserved(int stage, int part, bool suppressed)
        {
            Assert.That(Call(RuntimeType("GameSessionCsvLogger"), "ShouldSuppressIndividualSubmissionInputs", stage, part), Is.EqualTo(suppressed));
        }

        [TestCase(null, "")]
        [TestCase("plain", "plain")]
        [TestCase("a,b", "\"a,b\"")]
        [TestCase("a\"b", "\"a\"\"b\"")]
        [TestCase("a\nb", "\"a\nb\"")]
        [TestCase("a\rb", "\"a\rb\"")]
        public void CsvEscapesSyntheticCells(string value, string expected)
        {
            var builder = new StringBuilder();
            Call(RuntimeType("CsvStringBuilderExtensions"), "AppendCsv", builder, value);
            Assert.That(builder.ToString(), Is.EqualTo(expected));
        }

        [TestCase(-10d, "'00:00")]
        [TestCase(0d, "'00:00")]
        [TestCase(59d, "'00:59")]
        [TestCase(60d, "'01:00")]
        [TestCase(900d, "'15:00")]
        [TestCase(3600d, "'60:00")]
        public void CsvDurationIsNonnegativeSpreadsheetText(double seconds, string expected)
        {
            Assert.That(Call(RuntimeType("GameSessionCsvLogger"), "FormatMinutesAndSeconds", seconds), Is.EqualTo(expected));
        }

        [TestCase(4)] [TestCase(6)] [TestCase(10)] [TestCase(11)]
        public void AnalyticsDropsUntaggedMultipartEvents(int stage)
        {
            var logger = Component("GameSessionCsvLogger");
            Call(logger, "ApplyEvent", 1, "synthetic-room", 1, "Synthetic A", stage, false, 1d, "wrong");
            Assert.That(((IDictionary)Get(logger, "teamStatsByKey")).Count, Is.Zero);
            Assert.That(((IDictionary)Get(logger, "statsByKey")).Count, Is.Zero);
        }

        [Test]
        public void AnalyticsExcludesPaletteAndKeepsFirstSuccessfulSnapshot()
        {
            var logger = Component("GameSessionCsvLogger");
            Call(logger, "ApplyEvent", 1, "synthetic-room", 1, "Synthetic A", 2, true, 1d, "ignored");
            Assert.That(((IDictionary)Get(logger, "teamStatsByKey")).Count, Is.Zero);
            foreach (string snapshot in new[] { "28", "changed" })
                Call(logger, "ApplyEvent", 1, "synthetic-room", 1, "Synthetic A", 8, true, 1d, snapshot);
            IDictionary rows = (IDictionary)Get(logger, "teamStatsByKey");
            Assert.That(rows.Count, Is.EqualTo(1));
            foreach (object row in rows.Values)
            {
                Assert.That(Get(row, "CorrectAnswers"), Is.EqualTo(2));
                Assert.That(Get(row, "ExpectedCorrectAnswers"), Is.EqualTo("28"));
            }
        }

        [Test]
        public void AnalyticsSeparatesSubmittersAndPartsAndClampsNegativeTime()
        {
            var logger = Component("GameSessionCsvLogger");
            foreach (int actor in new[] { 1, 2 })
                foreach (int part in new[] { 1, 2 })
                    Call(logger, "ApplyEvent", 1, "synthetic-room", actor, "Synthetic " + actor, 10, false, -2d,
                        "__PUZZLE_PART=" + part + "__|wrong");
            IDictionary rows = (IDictionary)Get(logger, "teamStatsByKey");
            Assert.That(rows.Count, Is.EqualTo(4));
            foreach (object row in rows.Values)
            {
                Assert.That(Get(row, "WrongAnswers"), Is.EqualTo(1));
                Assert.That(Get(row, "TimeTakenSeconds"), Is.EqualTo(0d));
            }
        }

        [Test]
        public void CreatedRoomsKeepRejoinLifetimeAndLobbyMetadataWithoutCredentials()
        {
            object options = Call(RuntimeType("CreateRoomManager"), "BuildRoomOptions", (byte)4, "ABC234");
            Assert.That(Get(options, "MaxPlayers"), Is.EqualTo(4));
            Assert.That(Get(options, "PlayerTtl"), Is.EqualTo(600000));
            Assert.That(Get(options, "EmptyRoomTtl"), Is.Zero);
            Assert.That(Get(options, "PublishUserId"), Is.True);
            var properties = (IDictionary)Get(options, "CustomRoomProperties");
            Assert.That(properties.Count, Is.EqualTo(2));
            Assert.That(properties["RoomPassword"], Is.EqualTo("ABC234"));
            Assert.That(properties["GameStarted"], Is.False);
        }

        [Test]
        public void GeneratedRoomPasswordsUseConfiguredAlphabetAndLength()
        {
            UnityEngine.Random.State saved = UnityEngine.Random.state;
            try
            {
                Type type = RuntimeType("CreateRoomManager");
                string alphabet = (string)Get(type, "PasswordCharacters");
                for (int i = 0; i < 100; i++)
                {
                    string password = (string)Call(type, "GenerateRoomPassword");
                    Assert.That(password.Length, Is.EqualTo(6));
                    foreach (char c in password) Assert.That(alphabet.Contains(c.ToString()), Is.True);
                }
            }
            finally { UnityEngine.Random.state = saved; }
        }
    }
}
