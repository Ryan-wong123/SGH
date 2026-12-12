using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace SGH.Tests
{
    // Real Photon offline room/property APIs, without cloud traffic or email.
    // This verifies flow integration; it is not a two-process transport test.
    [Category("RegressionFixes")]
    public class InsulinRecoveryTests : GameTestFixture
    {
        private Type network;
        private object room;
        private Component flow;
        private Component insulin;
        private object savedFlow;
        private object savedLogger;
        private bool savedOffline;

        private object Snapshot(int revision, int part, double due)
        {
            return Call(RuntimeType("InsulinRoomState"), "Snapshot", revision, part, due);
        }

        private void Publish(object snapshot)
        {
            Call(room, "SetCustomProperties", snapshot, null, null);
        }

        private IEnumerator CreateOfflineRoom()
        {
            network = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Photon.Pun.PhotonNetwork")).First(t => t != null);
            Assert.That(Get(network, "IsConnected"), Is.False);
            savedFlow = Get(RuntimeType("PuzzleStateManager"), "Instance");
            savedLogger = Get(RuntimeType("GameSessionCsvLogger"), "Instance");
            Set(RuntimeType("GameSessionCsvLogger"), "<Instance>k__BackingField", null);
            savedOffline = (bool)Get(network, "OfflineMode");
            network.GetProperty("OfflineMode").SetValue(null, true);
            Assert.That(Call(network, "CreateRoom", "synthetic-insulin", null, null, null), Is.True);
            yield return null;
            room = Get(network, "CurrentRoom");
            insulin = Component("InsulinPuzzleManager");
            Set(insulin, "syringeDropdown", Dropdown(1));
            Set(insulin, "panel1", Object("Part1"));
            GameObject part2 = Object("Part2"); part2.SetActive(false); Set(insulin, "panel2", part2);
            flow = Component("PuzzleStateManager");
            Set(flow, "CurrentStage", Enum.ToObject(RuntimeType("PuzzleStateManager+PuzzleStage"), 10));
            Set(flow, "insulinPuzzleManager", insulin);
            Set(RuntimeType("PuzzleStateManager"), "Instance", flow);
            Call(flow, "EnsureRoomProps");
            IDictionary properties = (IDictionary)Get(room, "CustomProperties");
            properties["PuzzleLocked"] = true;
            properties["LockOwner"] = Get(Get(network, "LocalPlayer"), "ActorNumber");
        }

        [UnityTearDown]
        public IEnumerator LeaveOfflineRoom()
        {
            Set(RuntimeType("PuzzleStateManager"), "Instance", savedFlow);
            if ((bool)Get(network, "InRoom")) Call(network, "LeaveRoom", false);
            yield return null;
            network.GetProperty("OfflineMode").SetValue(null, savedOffline);
            Set(RuntimeType("GameSessionCsvLogger"), "<Instance>k__BackingField", savedLogger);
        }

        [UnityTest]
        public IEnumerator MasterLockRequestCannotReplaceAnotherPlayersActiveLock()
        {
            yield return CreateOfflineRoom();
            int localActor = (int)Get(Get(network, "LocalPlayer"), "ActorNumber");
            var properties = (IDictionary)Get(room, "CustomProperties");
            object stage = Enum.ToObject(RuntimeType("PuzzleStateManager+PuzzleStage"), 9);
            Set(flow, "CurrentStage", stage);
            Component trigger = Component("PuzzleTrigger");
            Set(trigger, "puzzleStateManager", flow);
            var player = Get(network, "LocalPlayer");
            properties["LockOwner"] = localActor + 1;

            Call(flow, "ApproveAttempt", trigger, player);
            Assert.That(properties["LockOwner"], Is.EqualTo(localActor + 1));
            Assert.That(properties.Contains("SGH_Puzzle_Grant"), Is.False);
        }

        [UnityTest]
        public IEnumerator AnalyticsKeepsParticipantRowsAndRecordsElapsedTimeOnPuzzleReset()
        {
            yield return CreateOfflineRoom();
            Component logger = Component("GameSessionCsvLogger");
            object local = Get(network, "LocalPlayer");
            int actor = LocalActor();
            int peerActor = actor + 1;
            object peer = Activator.CreateInstance(local.GetType(), Members, null,
                new object[] { "Synthetic analytics teammate", peerActor, false }, null);
            ((IDictionary)Get(room, "Players")).Add(peerActor, peer);
            object stage = Enum.ToObject(RuntimeType("PuzzleStateManager+PuzzleStage"), 3);
            Set(flow, "CurrentStage", stage);
            Call(logger, "RecordPuzzleEntered", stage, actor, "Synthetic local analytics player");
            var stats = (IDictionary)Get(logger, "statsByKey");
            object Row(int number) => stats.Values.Cast<object>().Single(row => (int)Get(row, "ActorNumber") == number);
            Assert.That(stats.Count, Is.EqualTo(2));
            Assert.That(Get(Row(peerActor), "PlayerName"), Is.EqualTo("Synthetic analytics teammate"));

            var attemptTimes = (IDictionary)Get(logger, "localAttemptStartTimes");
            string attemptKey = actor + "|3";
            double stamp = (double)Get(network, "Time");
            attemptTimes[attemptKey] = stamp - 12d;
            Call(logger, "RecordPuzzleReset", stage);
            Assert.That(Get(Row(actor), "TimeTakenSeconds"), Is.GreaterThanOrEqualTo(12d));
            Assert.That(Get(Row(peerActor), "TimeTakenSeconds"), Is.EqualTo(0d));
            Assert.That(attemptTimes[attemptKey], Is.GreaterThanOrEqualTo(stamp));

            Call(logger, "RecordLocalPlayerInput", "Picture", "selected");
            Call(logger, "RecordLocalPlayerInput", "Picture", "deselected");
            var inputs = (IDictionary)Get(Row(actor), "LatestInputsByControl");
            Assert.That(inputs.Count, Is.EqualTo(1));
            Assert.That(inputs["Picture"], Is.EqualTo("deselected"));
        }

        [UnityTest]
        public IEnumerator KeypadDoorFindsItsHingeAndSynchronizesSmoothOpeningAndClosing()
        {
            yield return CreateOfflineRoom();
            flow.gameObject.SetActive(false);
            insulin.gameObject.SetActive(false);
            Transform hinge = Object("Hinge").transform;
            Component door = Component("DoorInteractable");
            Component view = door.gameObject.AddComponent(network.Assembly.GetType("Photon.Pun.PhotonView"));
            Set(view, "ObservedComponents", new System.Collections.Generic.List<Component>());
            Set(door, "isLocked", true);
            Set(door, "openOnUnlock", true);
            Set(door, "smooth", true);
            Set(door, "smoothSpeed", 360f);
            Vector3 position = door.transform.position;
            Root.SetActive(true);
            Assert.That(door.transform.parent, Is.SameAs(hinge));
            Assert.That(door.transform.position, Is.EqualTo(position));
            Assert.That(Call(network, "AllocateViewID", Get(door, "pv")), Is.True);

            Call(door, "UnlockFromKeypad");
            Quaternion open = (Quaternion)Get(door, "openRotLocal");
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Quaternion.Angle(hinge.localRotation, open) > 0.1f && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(Quaternion.Angle(hinge.localRotation, open), Is.LessThanOrEqualTo(0.1f));
            Assert.That(Get(door, "isLocked"), Is.False);
            Assert.That(Call(door, "GetInteractionPrompt"), Is.EqualTo("Press E to close door"));

            Call(door, "Interact");
            Quaternion closed = (Quaternion)Get(door, "closedRotLocal");
            deadline = Time.realtimeSinceStartup + 3f;
            while (Quaternion.Angle(hinge.localRotation, closed) > 0.1f && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(Quaternion.Angle(hinge.localRotation, closed), Is.LessThanOrEqualTo(0.1f));
            Assert.That(Get(door, "HasBeenOpened"), Is.True);
            Assert.That(Call(door, "GetInteractionPrompt"), Is.EqualTo("Press E to open door"));
        }

        [UnityTest]
        public IEnumerator ReplacementMasterReleasesAnAbandonedPuzzleAndClosesItsPanel()
        {
            yield return CreateOfflineRoom();
            object local = Get(network, "LocalPlayer");
            int abandonedActor = LocalActor() + 1;
            object peer = Activator.CreateInstance(local.GetType(), Members, null,
                new object[] { "Synthetic departed owner", abandonedActor, false }, null);
            Set(peer, "<IsInactive>k__BackingField", true);
            ((IDictionary)Get(room, "Players")).Add(abandonedActor, peer);
            object stage = Enum.ToObject(RuntimeType("PuzzleStateManager+PuzzleStage"), 4);
            Set(flow, "CurrentStage", stage);
            GameObject panel = Object("Abandoned puzzle panel");
            ((IDictionary)Get(flow, "stagePanels"))[stage] = panel;
            Properties()["LockOwner"] = abandonedActor;
            Set(flow, "currentSubmitOwnerActorNumber", abandonedActor);
            Call(flow, "MarkLocalPuzzleReentryAccess", stage, abandonedActor);
            Component view = flow.gameObject.AddComponent(network.Assembly.GetType("Photon.Pun.PhotonView"));
            Assert.That(Call(network, "AllocateViewID", view), Is.True);

            try
            {
                Call(flow, "OnMasterClientSwitched", local);
                Assert.That(Properties()["PuzzleLocked"], Is.False);
                Assert.That(Properties()["LockOwner"], Is.EqualTo(-1));
                Assert.That(Get(flow, "currentSubmitOwnerActorNumber"), Is.EqualTo(-1));
                Assert.That(panel.activeSelf, Is.False);
                Assert.That(Call(flow, "HasLocalPuzzleReentryAccess", stage, abandonedActor), Is.False);
            }
            finally
            {
                view.GetType().GetProperty("ViewID").SetValue(view, 0);
            }
        }

        [UnityTest]
        public IEnumerator NewAttemptAcquiresRoomLockAndSpendsOnlyOneTurn()
        {
            yield return CreateOfflineRoom();
            object local = Get(network, "LocalPlayer");
            int actor = (int)Get(local, "ActorNumber");
            object peer = Activator.CreateInstance(local.GetType(), Members, null,
                new object[] { "Synthetic waiting peer", actor + 1, false }, null);
            ((IDictionary)Get(room, "Players")).Add(actor + 1, peer);
            var roomProperties = (IDictionary)Get(room, "CustomProperties");
            var localProperties = (IDictionary)Get(local, "CustomProperties");
            const string played = "PlayedRound";
            bool hadPlayed = localProperties.Contains(played);
            object previousPlayed = localProperties[played];
            try
            {
                Set(flow, "CurrentStage", Enum.ToObject(RuntimeType("PuzzleStateManager+PuzzleStage"), 4));
                roomProperties["Round"] = 4;
                roomProperties["PuzzleLocked"] = false;
                roomProperties["LockOwner"] = -1;
                localProperties[played] = false;
                object[] attempt = { Component("PuzzleTrigger"), null };

                Assert.That(Call(flow, "TryBeginAttempt", attempt), Is.True);
                Assert.That(roomProperties["PuzzleLocked"], Is.True);
                Assert.That(roomProperties["LockOwner"], Is.EqualTo(actor));
                Assert.That(localProperties[played], Is.True);

                Call(flow, "ClearLocalPuzzleAccess");
                roomProperties["PuzzleLocked"] = false;
                roomProperties["LockOwner"] = -1;
                Assert.That(Call(flow, "TryBeginAttempt", attempt), Is.False);
                Assert.That(attempt[1], Does.Contain("already taken your turn"));
                Assert.That(roomProperties["Round"], Is.EqualTo(4));
                Assert.That(roomProperties["PuzzleLocked"], Is.False);
            }
            finally
            {
                if (hadPlayed)
                    localProperties[played] = previousPlayed;
                else
                    localProperties.Remove(played);
            }
        }

        [UnityTest]
        public IEnumerator InactivePeerDoesNotBlockNextRoundOrInterruptTheActiveAttempt()
        {
            yield return CreateOfflineRoom();
            object local = Get(network, "LocalPlayer");
            int localActor = (int)Get(local, "ActorNumber");
            int peerActor = localActor + 1;
            object peer = Activator.CreateInstance(local.GetType(), Members, null,
                new object[] { "Synthetic inactive peer", peerActor, false }, null);
            ((IDictionary)Get(room, "Players")).Add(peerActor, peer);
            var roomProperties = (IDictionary)Get(room, "CustomProperties");
            var playerProperties = (IDictionary)Get(local, "CustomProperties");
            const string played = "PlayedRound";
            bool hadPlayed = playerProperties.Contains(played);
            object previousPlayed = playerProperties[played];
            try
            {
                roomProperties["Round"] = 4;
                playerProperties[played] = true;
                Call(flow, "MaybeAdvanceRoundIfEveryonePlayed");
                Assert.That(roomProperties["Round"], Is.EqualTo(4));

                Set(peer, "<IsInactive>k__BackingField", true);
                Call(flow, "OnPlayerLeftRoom", peer);
                Assert.That(roomProperties["Round"], Is.EqualTo(4));
                Assert.That(roomProperties["PuzzleLocked"], Is.True);
                Assert.That(roomProperties["LockOwner"], Is.EqualTo(localActor));

                roomProperties["PuzzleLocked"] = false;
                Call(flow, "ReconcilePuzzleLockAfterMembershipChange");
                Assert.That(roomProperties["Round"], Is.EqualTo(5));
                Assert.That(roomProperties["PuzzleLocked"], Is.False);
                Assert.That(roomProperties["LockOwner"], Is.EqualTo(-1));
            }
            finally
            {
                if (hadPlayed)
                    playerProperties[played] = previousPlayed;
                else
                    playerProperties.Remove(played);
            }
        }

        [UnityTest]
        public IEnumerator CardRestoresItsSavedRoomLayoutAndColorAfterLocalRebuild()
        {
            yield return CreateOfflineRoom();
            Transform layout = Object("Card layout").transform;
            Transform tray = Object("Card tray").transform;
            Transform slot = Object("Saved slot").transform;
            tray.SetParent(layout, false);
            slot.SetParent(layout, false);
            Component card = Component("DraggableCard");
            var rect = (RectTransform)card.transform;
            var image = card.gameObject.AddComponent<Image>();
            card.gameObject.AddComponent<CanvasGroup>();
            Type viewType = card.GetType().GetField("pv", Members).FieldType;
            Component view = card.gameObject.AddComponent(viewType);
            Call(card, "Awake");
            Set(card, "pathRoot", layout);
            Set(view, "viewIdField", 123);
            Set(view, "<IsMine>k__BackingField", true);
            try
            {
                var position = new Vector2(23f, -9f);
                var scale = new Vector2(0.6f, 0.7f);
                Call(card, "ApplyLayoutState", slot, position, scale);
                Call(card, "PersistColorState", Color.red);
                var properties = (IDictionary)Get(room, "CustomProperties");
                Assert.That(properties[(string)Call(card, "BuildCardParentPathKey")], Is.EqualTo("Saved slot|0"));

                Set(view, "<IsMine>k__BackingField", false);
                rect.SetParent(tray, false);
                rect.anchoredPosition = Vector2.zero;
                rect.localScale = Vector3.one;
                image.color = Color.white;
                Call(card, "ApplyPersistedRoomState");

                Assert.That(rect.parent, Is.SameAs(slot));
                Assert.That(rect.anchoredPosition, Is.EqualTo(position));
                Assert.That((Vector2)rect.localScale, Is.EqualTo(scale));
                Assert.That(image.color, Is.EqualTo(Color.red));

                properties[(string)Call(card, "BuildCardAnchoredPosKey")] = new float[] { 23f };
                rect.SetParent(tray, false);
                rect.anchoredPosition = Vector2.zero;
                image.color = Color.white;
                Call(card, "ApplyPersistedRoomState");
                Assert.That(rect.parent, Is.SameAs(tray));
                Assert.That(rect.anchoredPosition, Is.EqualTo(Vector2.zero));
                Assert.That(image.color, Is.EqualTo(Color.red));
            }
            finally
            {
                Set(view, "viewIdField", 0);
            }
        }

        [UnityTest]
        public IEnumerator SpawnSelectionUsesActorOrderAndFallsBackForUnavailableCharacter()
        {
            yield return CreateOfflineRoom();
            Component manager = Component("GameManager");
            Set(manager, "characterPrefabs", new[] { Object("Doctor"), Object("Nurse"), Object("Therapist") });
            object local = Get(network, "LocalPlayer");
            var localProperties = (IDictionary)Get(local, "CustomProperties");
            const string key = "CharacterIndex";
            bool hadCharacter = localProperties.Contains(key);
            object previousCharacter = localProperties[key];
            try
            {
                localProperties.Remove(key);
                Assert.That(Call(manager, "GetSelectedCharacterIndex"), Is.EqualTo(0));
                localProperties[key] = 2;
                Assert.That(Call(manager, "GetSelectedCharacterIndex"), Is.EqualTo(2));
                localProperties[key] = 12;
                Assert.That(Call(manager, "GetSelectedCharacterIndex"), Is.EqualTo(0));

                int localActor = (int)Get(local, "ActorNumber");
                var players = (IDictionary)Get(room, "Players");
                Type playerType = local.GetType();
                foreach (int actor in new[] { localActor + 9, localActor + 2 })
                {
                    players.Add(actor, Activator.CreateInstance(playerType, Members, null,
                        new object[] { "Synthetic player", actor, false }, null));
                }
                Assert.That(Call(manager, "GetPlayerIndex", local), Is.EqualTo(0));
                Assert.That(Call(manager, "GetPlayerIndex", players[localActor + 2]), Is.EqualTo(1));
                Assert.That(Call(manager, "GetPlayerIndex", players[localActor + 9]), Is.EqualTo(2));
                object absent = Activator.CreateInstance(playerType, Members, null,
                    new object[] { "Departed player", localActor + 10, false }, null);
                Assert.That(Call(manager, "GetPlayerIndex", absent), Is.EqualTo(0));
            }
            finally
            {
                if (hadCharacter)
                    localProperties[key] = previousCharacter;
                else
                    localProperties.Remove(key);
            }
        }

        [UnityTest]
        public IEnumerator LobbyShowsTheJoinedRoomAndTracksTeammateChanges()
        {
            yield return CreateOfflineRoom();
            Component join = Component("JoinRoomManager");
            Transform content = Object("Player list").transform;
            GameObject labelTemplate = Object("Player label");
            labelTemplate.AddComponent<Text>();
            Text count = Object("Player count").AddComponent<Text>();
            Set(join, "playerListContent", content);
            Set(join, "playerListItemPrefab", labelTemplate);
            Set(join, "playerCountText", count);
            Button toggle = Object("Room list toggle").AddComponent<Button>();
            Button start = Object("Start game").AddComponent<Button>();
            GameObject listPanel = Object("Room list panel");
            GameObject joinedPanel = Object("Joined room panel");
            joinedPanel.SetActive(false);
            start.gameObject.SetActive(false);
            Set(join, "toggleRoomListPanelButton", toggle);
            Set(join, "roomListPanel", listPanel);
            Set(join, "roomPanel", joinedPanel);
            Set(join, "startGameButton", start);
            Set(join, "isCreatingFallbackRoom", true);
            var passwordDisplay = Object("Room password label").AddComponent<TMPro.TextMeshProUGUI>();
            Set(join, "roomPasswordDisplayText", passwordDisplay);
            object local = Get(network, "LocalPlayer");
            int actor = (int)Get(local, "ActorNumber") + 1;
            object teammate = Activator.CreateInstance(local.GetType(), Members, null,
                new object[] { "Synthetic teammate", actor, false }, null);
            var players = (IDictionary)Get(room, "Players");
            string cacheKey = (string)Get(RuntimeType("Network"), "RejoinRoomPrefKey");
            bool hadCache = PlayerPrefs.HasKey(cacheKey);
            string previousRoom = PlayerPrefs.GetString(cacheKey);
            try
            {
                var properties = (IDictionary)Get(room, "CustomProperties");
                properties["RoomPassword"] = "synthetic-code";
                Call(join, "OnJoinedRoom");
                Assert.That(toggle.gameObject.activeSelf || listPanel.activeSelf, Is.False);
                Assert.That(joinedPanel.activeSelf && start.gameObject.activeSelf, Is.True);
                Assert.That(passwordDisplay.text, Is.EqualTo("Room Password: synthetic-code"));
                Assert.That(properties["SessionOrganizerActorNumber"], Is.EqualTo(Get(local, "ActorNumber")));
                Assert.That(Get(join, "isCreatingFallbackRoom"), Is.False);

                players.Add(actor, teammate);
                Call(join, "OnPlayerEnteredRoom", teammate);
                yield return null;
                Assert.That(content.GetComponentsInChildren<Text>(true).Select(label => label.text),
                    Is.EquivalentTo(new[] { (string)Get(local, "NickName"), "Synthetic teammate" }));
                Assert.That(count.text, Is.EqualTo($"2 / {Get(room, "MaxPlayers")} Players"));

                players.Remove(actor);
                Call(join, "OnPlayerLeftRoom", teammate);
                yield return null;

                Assert.That(content.GetComponentsInChildren<Text>(true).Select(label => label.text),
                    Is.EqualTo(new[] { (string)Get(local, "NickName") }));
                Assert.That(count.text, Is.EqualTo($"1 / {Get(room, "MaxPlayers")} Players"));
            }
            finally
            {
                players.Remove(actor);
                if (hadCache)
                    PlayerPrefs.SetString(cacheKey, previousRoom);
                else
                    PlayerPrefs.DeleteKey(cacheKey);
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator ClueCloseVoteCountsOnlyForTheCurrentRoomRound()
        {
            yield return CreateOfflineRoom();
            Component clue = Component("ClueUI");
            object player = Get(network, "LocalPlayer");
            Assert.That(Call(clue, "HasPlayerClickedClose", player), Is.False);
            Call(clue, "EnsureCloseGateKeys", "Synthetic clue");
            string roundKey = (string)Get(clue, "_clueCloseRoundPropertyKey");
            string voteKey = (string)Call(clue, "BuildPlayerClosePropertyKey", Get(player, "ActorNumber"));
            var properties = (IDictionary)Get(room, "CustomProperties");

            Assert.That(Call(clue, "HasPlayerClickedClose", player), Is.False);
            properties[roundKey] = 2;
            properties[voteKey] = 1;
            Assert.That(Call(clue, "HasPlayerClickedClose", player), Is.False);
            properties[voteKey] = 2;
            Assert.That(Call(clue, "HasPlayerClickedClose", player), Is.True);
            properties[roundKey] = 3;
            Assert.That(Call(clue, "HasPlayerClickedClose", player), Is.False);

            Set(clue, "_currentPanel", Object("Active clue"));
            Set(clue, "requireAllPlayersToClickClose", true);
            int actor = (int)Get(player, "ActorNumber") + 1;
            object peer = Activator.CreateInstance(player.GetType(), Members, null,
                new object[] { "Synthetic clue voter", actor, false }, null);
            var players = (IDictionary)Get(room, "Players");
            players.Add(actor, peer);
            try
            {
                Assert.That(Call(clue, "GetExpectedClosePlayerCount"), Is.EqualTo(2));
                Assert.That(Call(clue, "GetRemainingPlayersCount"), Is.EqualTo(2));
                Assert.That(Call(clue, "CalculateRemainingPlayersCountWithLocalVote", 2), Is.EqualTo(2));
                Assert.That(Call(clue, "CalculateRemainingPlayersCountWithLocalVote", 3), Is.EqualTo(1));
                string remainingKey = (string)Get(clue, "_clueRemainingPropertyKey");
                Call(clue, "OnPlayerEnteredRoom", peer);
                Assert.That(properties[remainingKey], Is.EqualTo(2));
                Set(peer, "<IsInactive>k__BackingField", true);
                Call(clue, "OnPlayerLeftRoom", peer);
                Assert.That(properties[remainingKey], Is.EqualTo(1));
                Set(peer, "<IsInactive>k__BackingField", false);
                properties[remainingKey] = 1;
                Assert.That(Call(clue, "GetDisplayedRemainingPlayersCount"), Is.EqualTo(1));
                Set(clue, "_broadcastRemainingPlayers", 5);
                Assert.That(Call(clue, "GetDisplayedRemainingPlayersCount"), Is.EqualTo(2));
                properties[voteKey] = 3;
                Assert.That(Call(clue, "GetRemainingPlayersCount"), Is.EqualTo(1));
                Set(peer, "<IsInactive>k__BackingField", true);
                Assert.That(Call(clue, "GetExpectedClosePlayerCount"), Is.EqualTo(1));
                Assert.That(Call(clue, "GetRemainingPlayersCount"), Is.Zero);
                Assert.That(Call(clue, "CalculateRemainingPlayersCountWithLocalVote", 3), Is.Zero);
                Assert.That(Call(clue, "GetDisplayedRemainingPlayersCount"), Is.Zero);

                var panel = (GameObject)Get(clue, "_currentPanel");
                GameObject main = Object("Clue root");
                panel.transform.SetParent(main.transform, false);
                Set(clue, "mainRoot", main);
                string closedKey = (string)Get(clue, "_clueClosedPropertyKey");
                int callbacks = 0;
                Set(clue, "_onClosed", (Action)(() => callbacks++));
                Set(peer, "<IsInactive>k__BackingField", false);
                var changed = (IDictionary)Activator.CreateInstance(properties.GetType());
                properties.Remove(roundKey);
                properties.Remove(voteKey);
                Button close = Object("Shared clue close").AddComponent<Button>();
                var closeLabel = Object("Shared close label").AddComponent<TextMeshProUGUI>();
                closeLabel.transform.SetParent(close.transform, false);
                Set(clue, "closeButton", close);
                Set(clue, "_closeButtonLabel", closeLabel);
                properties[roundKey] = 3;
                Call(clue, "RefreshCloseButtonState");
                Assert.That(close.interactable, Is.True);
                Assert.That(closeLabel.text, Is.EqualTo("Close"));
                changed["UnrelatedRoomProperty"] = 1;
                Call(clue, "OnRoomPropertiesUpdate", changed);
                Assert.That(close.interactable, Is.True);
                Assert.That(closeLabel.text, Is.EqualTo("Close"));
                Assert.That(properties.Contains(voteKey), Is.False);
                changed.Clear();
                Assert.That(Call(clue, "HasAnyPlayerClickedClose"), Is.False);
                string peerKey = (string)Call(clue, "BuildPlayerClosePropertyKey", actor);
                properties[peerKey] = 3;
                Assert.That(Call(clue, "HasAnyPlayerClickedClose"), Is.True);
                Set(peer, "<IsInactive>k__BackingField", true);
                Assert.That(Call(clue, "HasAnyPlayerClickedClose"), Is.False);
                Set(peer, "<IsInactive>k__BackingField", false);
                properties.Remove(peerKey);
                properties.Remove(roundKey);
                Call(clue, "RefreshCloseButtonState");
                Assert.That(close.interactable, Is.True);
                Call(clue, "Hide", true);
                Assert.That(Get(clue, "_pendingCloseClick"), Is.True);
                Assert.That(properties.Contains(voteKey), Is.False);
                Assert.That(panel.activeSelf, Is.True);
                Assert.That(close.gameObject.activeSelf, Is.True);
                Assert.That(close.interactable, Is.False);
                Assert.That(closeLabel.text, Is.EqualTo("Waiting for remaining players to close"));
                properties[roundKey] = 3;
                changed[roundKey] = 3;
                Call(clue, "OnRoomPropertiesUpdate", changed);
                Assert.That(properties[voteKey], Is.EqualTo(3));
                Assert.That(properties[remainingKey], Is.EqualTo(1));
                Assert.That(closeLabel.text, Is.EqualTo("Waiting for (1 players to close)"));

                properties[voteKey] = -1;
                Call(clue, "Hide", true);
                Assert.That(properties[voteKey], Is.EqualTo(3));
                Assert.That(properties[remainingKey], Is.EqualTo(1));
                Call(clue, "Hide", true);
                Assert.That(properties[voteKey], Is.EqualTo(3));
                Assert.That(properties.Contains(closedKey), Is.False);
                Assert.That(panel.activeSelf, Is.True);
                Assert.That(callbacks, Is.Zero);
                main.SetActive(false);
                panel.SetActive(false);
                Call(clue, "LateUpdate");
                Assert.That(main.activeSelf, Is.True);
                Assert.That(panel.activeSelf, Is.True);

                string peerVoteKey = (string)Call(clue, "BuildPlayerClosePropertyKey", actor);
                properties[peerVoteKey] = 3;
                Call(clue, "TryCompleteSharedCloseGate");
                Assert.That(properties[closedKey], Is.True);
                changed.Clear();
                changed[closedKey] = true;
                float previousTimeScale = Time.timeScale;
                CursorLockMode previousCursorLock = Cursor.lockState;
                bool previousCursorVisibility = Cursor.visible;
                try
                {
                    Call(clue, "OnRoomPropertiesUpdate", changed);
                    Call(clue, "OnRoomPropertiesUpdate", changed);
                    Assert.That(panel.activeSelf, Is.False);
                    Call(clue, "LateUpdate");
                    Assert.That(main.activeSelf, Is.False);
                    Assert.That(callbacks, Is.EqualTo(1));
                    Assert.That(Call(clue, "GetRemainingPlayersCount"), Is.Zero);
                    Assert.That(Call(clue, "GetExpectedClosePlayerCount"), Is.Zero);
                    Assert.That(Call(clue, "CalculateRemainingPlayersCountWithLocalVote", 3), Is.Zero);
                    Assert.That(Call(clue, "HasAnyPlayerClickedClose"), Is.False);
                    Call(clue, "ResetLocalCloseState");
                    Call(clue, "TryCompleteSharedCloseGate");
                    Call(clue, "SetLocalPlayerCloseClicked", false);
                    Call(clue, "OnPlayerLeftRoom", peer);
                    Assert.That(properties[voteKey], Is.EqualTo(3));
                    Assert.That(properties[closedKey], Is.True);
                    Assert.That(callbacks, Is.EqualTo(1));

                    ((IDictionary)Get(clue, "_panels")).Add("Synthetic clue", panel);
                    Assert.That(Call(clue, "ShowById", "Synthetic clue", null), Is.True);
                    Assert.That(main.activeSelf && panel.activeSelf, Is.True);
                    Assert.That(properties[roundKey], Is.EqualTo(4));
                    Assert.That(properties[closedKey], Is.False);
                    Assert.That(properties[remainingKey], Is.EqualTo(2));
                    Assert.That(Call(clue, "HasPlayerClickedClose", player), Is.False);
                    Assert.That(Call(clue, "HasPlayerClickedClose", peer), Is.False);

                    var receive = clue.GetType().GetMethod("OnEvent", Members);
                    Type eventType = receive.GetParameters()[0].ParameterType;
                    byte code = (byte)Get(RuntimeType("SghPhotonEvents"), "ClueCloseRemaining");
                    string closeKey = (string)Get(clue, "_clueClosePropertyKey");
                    void ReceiveRemaining(int round, int count)
                    {
                        object message = Activator.CreateInstance(eventType);
                        Set(message, "Code", code);
                        object parameters = Activator.CreateInstance(eventType.GetField("Parameters", Members).FieldType);
                        parameters.GetType().GetProperty("Item").SetValue(parameters,
                            new object[] { closeKey, round, count }, new object[] { (byte)245 });
                        Set(message, "Parameters", parameters);
                        Call(clue, "OnEvent", message);
                    }

                    Call(clue, "Hide", true);
                    Assert.That(Get(clue, "_pendingCloseClick"), Is.True);
                    ReceiveRemaining(3, 0);
                    Assert.That(Get(clue, "_pendingCloseClick"), Is.True);
                    Assert.That(Get(clue, "_broadcastRemainingPlayers"), Is.EqualTo(-1));
                    ReceiveRemaining(4, 1);
                    Assert.That(Get(clue, "_pendingCloseClick"), Is.False);
                    Assert.That(Get(clue, "_broadcastRemainingPlayers"), Is.EqualTo(1));
                    Assert.That(panel.activeSelf, Is.True);

                    changed.Clear();
                    changed["UnrelatedProperty"] = true;
                    Set(clue, "_pendingCloseClick", true);
                    Call(clue, "OnPlayerPropertiesUpdate", player, changed);
                    Assert.That(Get(clue, "_pendingCloseClick"), Is.True);
                    changed[closeKey] = 4;
                    Call(clue, "OnPlayerPropertiesUpdate", player, changed);
                    Assert.That(Get(clue, "_pendingCloseClick"), Is.False);

                    properties[remainingKey] = 1;
                    Set(clue, "_broadcastRemainingPlayers", -1);
                    changed.Clear();
                    changed[remainingKey] = 1;
                    Call(clue, "OnRoomPropertiesUpdate", changed);
                    Assert.That(Get(clue, "_broadcastRemainingPlayers"), Is.EqualTo(1));
                    Assert.That(panel.activeSelf, Is.True);
                }
                finally
                {
                    Time.timeScale = previousTimeScale;
                    Cursor.lockState = previousCursorLock;
                    Cursor.visible = previousCursorVisibility;
                }
            }
            finally
            {
                players.Remove(actor);
            }
        }

        [UnityTest]
        public IEnumerator WordSearchReopeningRestoresRoomSelectionAndResetClearsIt()
        {
            yield return CreateOfflineRoom();
            flow.gameObject.SetActive(false);
            insulin.gameObject.SetActive(false);
            Component manager = Component("WordSearchManager");
            GameObject panel = Object("Word search grid");
            GameObject staleTile = Object("Stale tile from scene");
            staleTile.transform.SetParent(panel.transform, false);
            GameObject template = Object("Letter cell template");
            Component cell = template.AddComponent(RuntimeType("LetterCell"));
            Set(cell, "backgroundImage", template.AddComponent<Image>());
            var letter = Object("Letter text").AddComponent<TextMeshProUGUI>();
            letter.transform.SetParent(template.transform, false);
            Set(cell, "letterText", letter);
            Set(manager, "gridPanel", panel);
            Set(manager, "cellPrefab", template);
            Set(manager, "gridSize", 4);
            Type managerType = manager.GetType();
            object previous = Get(managerType, "_activeInstance");
            Set(managerType, "_activeInstance", null);
            try
            {
                Root.SetActive(true);
                yield return null;
                yield return null;
                Assert.That(staleTile == null, Is.True);
                Assert.That(panel.transform.childCount, Is.EqualTo(16));
                var grid = (Array)Get(manager, "grid");
                Component chosen = (Component)grid.GetValue(1, 1);
                Assert.That(Get(chosen, "IsSelected"), Is.False);
                manager.gameObject.SetActive(false);
                string key = (string)Call(managerType, "BuildCellStateKey", 1, 1);
                var properties = (IDictionary)Get(room, "CustomProperties");
                var update = (IDictionary)Activator.CreateInstance(properties.GetType());
                Type result = RuntimeType("LetterCell+ResultVisualState");
                update[key] = Call(managerType, "EncodeCellState", true, Enum.Parse(result, "Wrong"));
                Publish(update);
                Assert.That(Get(chosen, "IsSelected"), Is.False);

                manager.gameObject.SetActive(true);
                Assert.That(Get(chosen, "IsSelected"), Is.True);
                Assert.That(Get(chosen, "CurrentResultState").ToString(), Is.EqualTo("Wrong"));
                Call(manager, "ResetPuzzle");
                yield return null;

                var replacement = (Array)Get(manager, "grid");
                Assert.That(chosen == null, Is.True);
                Assert.That(Get(replacement.GetValue(1, 1), "IsSelected"), Is.False);
                Assert.That(Get(replacement.GetValue(1, 1), "CurrentResultState").ToString(), Is.EqualTo("None"));
                Assert.That(properties[key], Is.EqualTo(0));
            }
            finally
            {
                Root.SetActive(false);
                Set(managerType, "_activeInstance", previous);
            }
        }

        [UnityTest]
        public IEnumerator CrosswordResetClearsSavedLettersAndResultsForPlayableCells()
        {
            yield return CreateOfflineRoom();
            Component crossword = Component("CrosswordManager");
            GameObject panel = Object("Crossword grid");
            TMP_InputField template = Input();
            Component templateCell = template.gameObject.AddComponent(RuntimeType("CrosswordCell"));
            Set(templateCell, "inputField", template);
            Set(crossword, "gridParent", panel.transform);
            Set(crossword, "cellPrefab", template.gameObject);
            Call(crossword, "GenerateGrid");

            Type crosswordType = crossword.GetType();
            string textKey = (string)Call(crosswordType, "BuildCellPropertyKey", 2, 2);
            string resultKey = (string)Call(crosswordType, "BuildCellResultPropertyKey", 2, 2);
            string blockedKey = (string)Call(crosswordType, "BuildCellPropertyKey", 0, 0);
            var properties = (IDictionary)Get(room, "CustomProperties");
            var grid = (Array)Get(crossword, "grid");
            var field = (TMP_InputField)Get(grid.GetValue(2, 2), "inputField");
            char expected = ((char[,])Get(crossword, "solution"))[2, 2];
            field.text = expected.ToString();
            Assert.That(properties[textKey], Is.EqualTo(expected.ToString()));
            Assert.That(Call(crossword, "CheckPuzzle"), Is.False);
            Assert.That(properties[resultKey], Is.EqualTo(1));

            field.SetTextWithoutNotify(string.Empty);
            Call(crossword, "ApplyRoomSyncedTexts");
            Assert.That(field.text, Is.EqualTo(expected.ToString()));
            Call(crossword, "ResetPuzzle");
            yield return null;

            var replacement = (Array)Get(crossword, "grid");
            var replacementField = (TMP_InputField)Get(replacement.GetValue(2, 2), "inputField");
            Assert.That(field == null, Is.True);
            Assert.That(replacementField.text, Is.Empty);
            Assert.That(replacementField.interactable, Is.True);
            Assert.That(properties[textKey], Is.EqualTo(string.Empty));
            Assert.That(properties[resultKey], Is.EqualTo(0));
            Assert.That(properties.Contains(blockedKey), Is.False);
        }

        [UnityTest]
        public IEnumerator PuzzleTriggerBlocksUnavailablePuzzleAndReopensWithoutRepeatingClue()
        {
            yield return CreateOfflineRoom();
            flow.gameObject.SetActive(false);
            insulin.gameObject.SetActive(false);
            Component trigger = Component("PuzzleTrigger");
            Component clue = Component("ClueUI");
            Component view = trigger.gameObject.AddComponent(network.Assembly.GetType("Photon.Pun.PhotonView"));
            Component highlight = trigger.gameObject.AddComponent(RuntimeType("HighlightEffect"));
            GameObject puzzle = Object("Puzzle panel");
            GameObject warning = Object("Blocked puzzle warning");
            var message = Object("Blocked puzzle text").AddComponent<TextMeshProUGUI>();
            message.transform.SetParent(warning.transform, false);
            puzzle.SetActive(false);
            Type stageType = RuntimeType("PuzzleStateManager+PuzzleStage");
            object stage = Enum.ToObject(stageType, 4);
            ((IDictionary)Get(flow, "stagePanels"))[stage] = puzzle;
            Set(trigger, "clueUI", clue);
            Set(trigger, "restrictToStage", true);
            Set(trigger, "requiredStage", stage);
            Set(trigger, "clueId", "missing-test-clue");
            Set(trigger, "alreadyPlayedImage", warning);
            Set(trigger, "warningMessage", message);
            Type clueType = clue.GetType();
            object previousClue = Get(clueType, "Instance");
            CursorLockMode previousLock = Cursor.lockState;
            bool previousVisibility = Cursor.visible;
            float previousTimeScale = Time.timeScale;
            Set(clueType, "Instance", null);

            try
            {
                Root.SetActive(true);
                Assert.That(Call(network, "AllocateViewID", view), Is.True);
                LogAssert.Expect(LogType.Warning, "PuzzleTrigger: PuzzleStateManager is not assigned.");
                Call(trigger, "Interact");
                Set(trigger, "puzzleStateManager", flow);
                Assert.That(Call(trigger, "GetInteractionPrompt"), Is.Empty);
                Call(trigger, "Highlight");
                Assert.That(Get(highlight, "scaleCoroutine"), Is.Null);
                Call(trigger, "Interact");
                Assert.That(warning.activeSelf, Is.False);
                Assert.That(puzzle.activeSelf, Is.False);

                Set(trigger, "restrictToStage", false);
                Call(trigger, "Interact");
                Assert.That(warning.activeSelf, Is.True);
                Assert.That(message.text, Is.EqualTo("Open the chestbox before starting the syringe puzzle."));
                Assert.That(puzzle.activeSelf, Is.False);

                Set(flow, "CurrentStage", stage);
                Set(trigger, "restrictToStage", true);
                Call(trigger, "Highlight");
                object grow = Get(highlight, "scaleCoroutine");
                Assert.That(grow, Is.Not.Null);
                Call(trigger, "Unhighlight");
                Assert.That(Get(highlight, "scaleCoroutine"), Is.Not.SameAs(grow));
                LogAssert.Expect(LogType.Warning, "[PuzzleTrigger] ClueUI missing or clue id not found: 'missing-test-clue'");
                Call(trigger, "Interact");
                Assert.That(puzzle.activeSelf, Is.True);
                Assert.That(Get(trigger, "clueAlreadyViewed"), Is.True);

                puzzle.SetActive(false);
                Call(trigger, "Interact");
                Assert.That(puzzle.activeSelf, Is.True);

                puzzle.SetActive(false);
                Set(trigger, "startWithClue", false);
                Call(trigger, "Interact");
                Assert.That(puzzle.activeSelf, Is.True);

                puzzle.SetActive(false);
                object player = Get(network, "LocalPlayer");
                Call(trigger, "Interact");
                Assert.That(puzzle.activeSelf, Is.True);
                Assert.That(Get(flow, "currentSubmitOwnerActorNumber"), Is.EqualTo(Get(player, "ActorNumber")));

                // A second interaction must not run the presentation path again.
                Cursor.visible = false;
                Call(trigger, "Interact");
                Assert.That(Cursor.visible, Is.False);
                Call(flow, "CloseCurrentPuzzle");
                Call(trigger, "Interact");
                Assert.That(puzzle.activeSelf, Is.True);
                Assert.That(Cursor.visible, Is.True);

                Time.timeScale = 0f;
                Call(trigger, "ClosePuzzle");
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                Assert.That(Cursor.visible, Is.False);
            }
            finally
            {
                Root.SetActive(false);
                Set(clueType, "Instance", previousClue);
                Cursor.lockState = previousLock;
                Cursor.visible = previousVisibility;
                Time.timeScale = previousTimeScale;
            }
        }

        [UnityTest]
        public IEnumerator WorldPickupAddsInventoryItemOpensClueAndRemovesObject()
        {
            yield return CreateOfflineRoom();
            flow.gameObject.SetActive(false);
            insulin.gameObject.SetActive(false);
            Component pickup = Component("PickupItem");
            Component plainPickup = Component("PickupItem", "Supply without a clue");
            Set(plainPickup, "itemName", "Synthetic spare supply");
            Set(plainPickup, "sharedDisplayId", "  ");
            Component inventory = Component("InventorySystem");
            Component inventoryUI = Component("InventoryUIManager");
            Component popup = Component("CluePopupUI");
            Component clueUI = Component("ClueUI");
            GameObject clueRoot = Object("Shared clue root");
            GameObject cluePanel = Object("Shared clue panel");
            cluePanel.transform.SetParent(clueRoot.transform, false);
            Set(clueUI, "mainRoot", clueRoot);
            Set(clueUI, "requireAllPlayersToClickClose", false);
            GameObject content = Object("Closed inventory");
            content.SetActive(false);
            Set(inventoryUI, "contentParent", content.transform);
            var panel = Object("Pickup notice panel").AddComponent<CanvasGroup>();
            var message = Object("Pickup notice text").AddComponent<TextMeshProUGUI>();
            message.transform.SetParent(panel.transform, false);
            Set(popup, "panel", panel);
            Set(popup, "message", message);
            Set(pickup, "itemName", "Synthetic supply");
            Set(pickup, "sharedDisplayId", "  supply-clue  ");

            Type inventoryType = inventory.GetType();
            Type inventoryUIType = inventoryUI.GetType();
            Type popupType = popup.GetType();
            Type clueType = clueUI.GetType();
            object oldInventory = Get(inventoryType, "Instance");
            object oldInventoryUI = Get(inventoryUIType, "Instance");
            object oldPopup = Get(popupType, "Instance");
            object oldClue = Get(clueType, "Instance");
            float oldTimeScale = Time.timeScale;
            CursorLockMode oldCursorLock = Cursor.lockState;
            bool oldCursorVisible = Cursor.visible;
            Set(inventoryType, "Instance", null);
            Set(inventoryUIType, "Instance", null);
            Set(popupType, "Instance", null);
            Set(clueType, "Instance", null);

            try
            {
                Root.SetActive(true);
                ((IDictionary)Get(clueUI, "_panels")).Add("supply-clue", cluePanel);
                Assert.That(clueRoot.activeSelf, Is.False);
                Component view = (Component)Get(pickup, "photonView");
                Assert.That(Call(network, "AllocateViewID", view), Is.True);
                Assert.That(Call(pickup, "GetInteractionPrompt"), Is.EqualTo("Press E to pick up Synthetic supply"));
                Assert.That(Call(inventory, "HasItem", "Synthetic supply"), Is.False);

                Call(pickup, "Interact");
                yield return null;
                Assert.That(Call(inventory, "HasItem", "Synthetic supply"), Is.True);
                Assert.That(message.text, Is.EqualTo("Picked up: Synthetic supply"));
                Assert.That(cluePanel.activeInHierarchy, Is.True);
                Assert.That(pickup == null, Is.True);

                Call(clueUI, "Hide", true);
                Assert.That(clueRoot.activeSelf, Is.False);
                Component plainView = (Component)Get(plainPickup, "photonView");
                Assert.That(Call(network, "AllocateViewID", plainView), Is.True);
                Call(plainPickup, "Interact");
                yield return null;
                Assert.That(Call(inventory, "HasItem", "Synthetic spare supply"), Is.True);
                Assert.That(clueRoot.activeSelf, Is.False);
                Assert.That(plainPickup == null, Is.True);
            }
            finally
            {
                Root.SetActive(false);
                Set(inventoryType, "Instance", oldInventory);
                Set(inventoryUIType, "Instance", oldInventoryUI);
                Set(popupType, "Instance", oldPopup);
                Set(clueType, "Instance", oldClue);
                Time.timeScale = oldTimeScale;
                Cursor.lockState = oldCursorLock;
                Cursor.visible = oldCursorVisible;
            }
        }

        [UnityTest]
        public IEnumerator QueueBoardOwnerAppliesTextAndFlashThroughPhoton()
        {
            yield return CreateOfflineRoom();
            flow.gameObject.SetActive(false);
            insulin.gameObject.SetActive(false);
            Component board = Component("QueueNumberDisplay");
            Type photonViewType = network.Assembly.GetType("Photon.Pun.PhotonView");
            Component photonView = board.gameObject.AddComponent(photonViewType);
            var label = Object("Queue board label").AddComponent<TextMeshProUGUI>();
            Set(board, "label", label);
            Set(board, "alphaRange", new Vector2(0.5f, 0.5f));

            Root.SetActive(true);
            Assert.That(Call(network, "AllocateViewID", photonView), Is.True);
            Assert.That(Get(photonView, "IsMine"), Is.True);

            Call(board, "SetDisplayText", "Queue 007");
            Call(board, "SetFlash", true);
            yield return null;
            yield return null;
            Assert.That(label.text, Is.EqualTo("Queue 007"));
            Assert.That(label.color.a, Is.EqualTo(0.5f).Within(0.01f));

            Call(board, "SetDisplayText", (object)null);
            Call(board, "SetFlash", false);
            Assert.That(label.text, Is.Empty);
            Assert.That(label.color.a, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator CorrectKeypadCodeAddsConfiguredRewardToInventory()
        {
            yield return CreateOfflineRoom();
            flow.gameObject.SetActive(false);
            insulin.gameObject.SetActive(false);
            Component keypad = Component("NavKeypad.Keypad");
            Type photonViewType = network.Assembly.GetType("Photon.Pun.PhotonView");
            Component photonView = keypad.gameObject.AddComponent(photonViewType);
            Component inventory = Component("InventorySystem");
            Component inventoryUI = Component("InventoryUIManager");
            GameObject content = Object("Inventory content");
            GameObject row = Object("Inventory row template");
            row.AddComponent<Text>();
            row.SetActive(false);
            inventoryUI.gameObject.SetActive(false);
            Set(inventoryUI, "contentParent", content.transform);
            Set(inventoryUI, "itemPrefab", row);
            Set(keypad, "keyName", "Synthetic keypad reward");
            Set(keypad, "keypadCombo", 7);

            Type inventoryType = inventory.GetType();
            Type inventoryUIType = inventoryUI.GetType();
            object oldInventory = Get(inventoryType, "Instance");
            object oldInventoryUI = Get(inventoryUIType, "Instance");
            Set(inventoryType, "Instance", null);
            Set(inventoryUIType, "Instance", null);
            try
            {
                Root.SetActive(true);
                Assert.That(Call(network, "AllocateViewID", photonView), Is.True);
                Assert.That(Call(inventory, "HasItem", "Synthetic keypad reward"), Is.False);

                Call(keypad, "AddInput", "7");
                Call(keypad, "AddInput", "enter");
                yield return null;
                Assert.That(Get(keypad, "accessWasGranted"), Is.True);
                Assert.That(Call(inventory, "HasItem", "Synthetic keypad reward"), Is.False);
                Assert.That(content.transform.childCount, Is.Zero);

                inventoryUI.gameObject.SetActive(true);
                yield return new WaitUntil(
                    () => content.transform.childCount == 1,
                    TimeSpan.FromSeconds(3), () => Assert.Fail("Keypad reward did not appear."));

                Assert.That(Call(inventory, "HasItem", "Synthetic keypad reward"), Is.True);
                Assert.That(content.transform.GetChild(0).GetComponent<Text>().text,
                    Is.EqualTo("Synthetic keypad reward"));
            }
            finally
            {
                Root.SetActive(false);
                Set(inventoryType, "Instance", oldInventory);
                Set(inventoryUIType, "Instance", oldInventoryUI);
            }
        }

        [UnityTest]
        public IEnumerator CreateRoomRecordsOrganizerAndRetryReusesTheRequest()
        {
            yield return CreateOfflineRoom();
            Call(network, "LeaveRoom", false);
            flow.gameObject.SetActive(false);
            insulin.gameObject.SetActive(false);
            Component manager = Component("CreateRoomManager");
            TMP_InputField name = Input("Synthetic creation room");
            var capacity = Object("Room capacity").AddComponent<Dropdown>();
            capacity.options.Add(new Dropdown.OptionData("4"));
            Button create = Object("Create room").AddComponent<Button>();
            Button toggle = Object("Room form toggle").AddComponent<Button>();
            GameObject panel = Object("Room form");
            Set(manager, "roomNameInput", name);
            Set(manager, "maxPlayersDropdown", capacity);
            Set(manager, "createRoomButton", create);
            Set(manager, "togglecreateRoomPanelButton", toggle);
            Set(manager, "createRoomPanel", panel);
            string cacheKey = (string)Get(RuntimeType("Network"), "RejoinRoomPrefKey");
            bool hadCache = PlayerPrefs.HasKey(cacheKey);
            string oldCache = PlayerPrefs.GetString(cacheKey);
            float oldTimeScale = Time.timeScale;
            var oldRandom = UnityEngine.Random.state;
            try
            {
                Time.timeScale = 1f;
                Root.SetActive(true);
                yield return null;
                create.onClick.Invoke();
                object created = Get(network, "CurrentRoom");
                Assert.That(Get(created, "Name"), Is.EqualTo("Synthetic creation room"));
                Assert.That(panel.activeSelf, Is.False);
                Assert.That(Get(manager, "isCreatingRoom"), Is.False);
                var properties = (IDictionary)Get(created, "CustomProperties");
                int organizer = (int)Get(Get(network, "LocalPlayer"), "ActorNumber");
                Assert.That(properties["SessionOrganizerActorNumber"], Is.EqualTo(organizer));
                int otherOrganizer = organizer + 1;
                properties["SessionOrganizerActorNumber"] = otherOrganizer;
                Call(manager, "OnJoinedRoom");
                Assert.That(properties["SessionOrganizerActorNumber"], Is.EqualTo(otherOrganizer));
                string password = (string)Get(manager, "cachedRoomPassword");
                Assert.That(password, Does.Match("^[A-HJ-NP-Z2-9]{6}$"));

                Call(network, "LeaveRoom", false);
                panel.SetActive(true);
                name.text = "Edited after original request";
                LogAssert.Expect(LogType.Error, "Failed to create room: Synthetic failure trying to create room again....");
                Call(manager, "OnCreateRoomFailed", (short)1, "Synthetic failure");
                yield return new WaitUntil(() => (bool)Get(network, "InRoom"),
                    TimeSpan.FromSeconds(5), () => Assert.Fail("Room creation did not retry."));
                Assert.That(Get(Get(network, "CurrentRoom"), "Name"), Is.EqualTo("Synthetic creation room"));
                Assert.That(Get(manager, "cachedRoomPassword"), Is.EqualTo(password));
                Assert.That(panel.activeSelf, Is.False);
            }
            finally
            {
                Root.SetActive(false);
                Time.timeScale = oldTimeScale;
                UnityEngine.Random.state = oldRandom;
                if (hadCache) PlayerPrefs.SetString(cacheKey, oldCache);
                else PlayerPrefs.DeleteKey(cacheKey);
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator ChatRefreshesRoomChannelEvenWhenSceneControlsAreMissing()
        {
            yield return CreateOfflineRoom();
            Component chat = Component("ChatManager");
            Set(chat, "chatAppId", string.Empty);
            var channel = Object("Channel").AddComponent<TMP_Dropdown>();
            Set(chat, "channelDropdown", channel);
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            Assert.That(scene.name, Is.Not.EqualTo("Lobby"));

            LogAssert.Expect(LogType.Warning,
                "ChatManager is missing scene UI references. Assign the manual chat box UI in the inspector.");
            Call(chat, "OnActiveSceneChanged", scene, scene);
            Assert.That(channel.options.Single().text, Is.EqualTo(Get(room, "Name")));
            Call(chat, "OnJoinedRoom");
            Assert.That(channel.options.Single().text, Is.EqualTo(Get(room, "Name")));

            Call(network, "LeaveRoom", false);
            Call(chat, "OnLeftRoom");
            Assert.That(channel.options.Single().text, Is.EqualTo(Get(chat.GetType(), "GlobalChannel")));
            var subscriptions = Get(chat, "subscribedChannels");
            Call(subscriptions, "Add", "Synthetic previous subscription");
            Type cause = network.Assembly.GetType("Photon.Pun.MonoBehaviourPunCallbacks")
                .GetMethods().Single(method => method.Name == "OnDisconnected").GetParameters()[0].ParameterType;
            Call(chat, "OnDisconnected", Enum.ToObject(cause, 0));
            Assert.That(Get(subscriptions, "Count"), Is.Zero);
        }

        [UnityTest]
        public IEnumerator ValidHomeFormPublishesPlayerTagAndShowsRoomList()
        {
            yield return CreateOfflineRoom();
            Component lobby = Component("Network");
            Component join = Component("JoinRoomManager");
            TMP_InputField input = Input();
            GameObject home = Object("Home panel");
            GameObject roomList = Object("Room list");
            Button toggle = Object("Room list toggle").AddComponent<Button>();
            roomList.SetActive(false);
            toggle.gameObject.SetActive(false);
            Set(lobby, "usernameInput", input);
            Set(lobby, "goToRoomListButton", Object("Continue").AddComponent<Button>());
            Set(lobby, "homePanel", home);
            Set(lobby, "joinRoomManager", join);
            Set(join, "roomListPanel", roomList);
            Set(join, "toggleRoomListPanelButton", toggle);

            var nickname = network.GetProperty("NickName");
            object previousName = nickname.GetValue(null);
            Type credentials = RuntimeType("SessionSmtpCredentials");
            string[] credentialFields = { "senderEmail", "appPassword", "recipientEmail" };
            object[] previousCredentials = credentialFields.Select(field => Get(credentials, field)).ToArray();
            try
            {
                Call(credentials, "Clear");
                foreach (string value in new[]
                {
                    "Synthetic organizer", "sender@example.invalid", "synthetic password", "receiver@example.invalid"
                })
                {
                    input.text = value;
                    Call(lobby, "HandleHomePanelContinue");
                }
                Assert.That(home.activeSelf, Is.False);
                Assert.That(roomList.activeSelf, Is.True);
                Assert.That(toggle.gameObject.activeSelf, Is.True);
                var tags = (IDictionary)Get(Get(network, "LocalPlayer"), "CustomProperties");
                Assert.That(tags["PlayerTag"], Is.EqualTo("Synthetic organizer"));
            }
            finally
            {
                nickname.SetValue(null, previousName);
                for (int i = 0; i < credentialFields.Length; i++)
                    Set(credentials, credentialFields[i], previousCredentials[i]);
            }
        }

        [UnityTest]
        public IEnumerator LobbyJoinGuardsLeaveDisconnectedAndOfflineClientsOutOfLobby()
        {
            Type lobbyType = RuntimeType("Network");
            Assert.That(Call(lobbyType, "TryJoinLobby"), Is.False);
            yield return CreateOfflineRoom();
            Component lobby = Component("Network");
            Call(network, "LeaveRoom", false);
            Call(lobby, "EnsureLobbyJoined");
            Assert.That(Get(network, "OfflineMode"), Is.True);
            Assert.That(Get(network, "InLobby"), Is.False);
            Assert.That(Get(network, "InRoom"), Is.False);
        }

        [UnityTest]
        public IEnumerator LobbyPublishesRenamedPlayerTagAndIgnoresBlankNickname()
        {
            yield return CreateOfflineRoom();
            Type lobbyNetwork = RuntimeType("Network");
            var nickname = network.GetProperty("NickName");
            object oldNickname = nickname.GetValue(null);
            var properties = (IDictionary)Get(Get(network, "LocalPlayer"), "CustomProperties");
            string tagKey = (string)Get(lobbyNetwork, "PlayerTagPropertyKey");
            bool hadTag = properties.Contains(tagKey);
            object oldTag = properties[tagKey];
            try
            {
                nickname.SetValue(null, "Synthetic display name");
                Call(lobbyNetwork, "ApplyLocalPlayerTag");
                Assert.That(properties[tagKey], Is.EqualTo("Synthetic display name"));

                nickname.SetValue(null, "Synthetic renamed player");
                Call(lobbyNetwork, "ApplyLocalPlayerTag");
                Assert.That(properties[tagKey], Is.EqualTo("Synthetic renamed player"));

                nickname.SetValue(null, " ");
                Call(lobbyNetwork, "ApplyLocalPlayerTag");
                Assert.That(properties[tagKey], Is.EqualTo("Synthetic renamed player"));
            }
            finally
            {
                nickname.SetValue(null, oldNickname);
                if (hadTag) properties[tagKey] = oldTag;
                else properties.Remove(tagKey);
            }
        }

        [UnityTest]
        public IEnumerator GameplayMembershipChangesRefreshRoomCacheAndCleanUpInactivePeers()
        {
            yield return CreateOfflineRoom();
            Component manager = Component("GameManager");
            object local = Get(network, "LocalPlayer");
            int actor = (int)Get(local, "ActorNumber") + 1;
            object teammate = Activator.CreateInstance(local.GetType(), Members, null,
                new object[] { "Synthetic teammate", actor, false }, null);
            Type networkType = RuntimeType("Network");
            string cacheKey = (string)Get(networkType, "RejoinRoomPrefKey");
            bool hadCache = PlayerPrefs.HasKey(cacheKey);
            string oldCache = PlayerPrefs.GetString(cacheKey);
            try
            {
                PlayerPrefs.SetString(cacheKey, "Stale room");
                Call(manager, "OnPlayerEnteredRoom", teammate);
                Assert.That(Call(networkType, "GetCachedRoomName"), Is.EqualTo(Get(room, "Name")));

                PlayerPrefs.SetString(cacheKey, "Stale room");
                Call(manager, "OnPlayerLeftRoom", teammate);
                Assert.That(Call(networkType, "GetCachedRoomName"), Is.EqualTo(Get(room, "Name")));

                Set(teammate, "<IsInactive>k__BackingField", true);
                LogAssert.Expect(LogType.Log, $"Destroyed player model for inactive actor {actor}.");
                Call(manager, "OnPlayerLeftRoom", teammate);
            }
            finally
            {
                if (hadCache) PlayerPrefs.SetString(cacheKey, oldCache);
                else PlayerPrefs.DeleteKey(cacheKey);
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator LobbyPublishesOneShuffleSeedAndIgnoresUnrelatedAcknowledgements()
        {
            yield return CreateOfflineRoom();
            Component join = Component("JoinRoomManager");
            string seedKey = (string)Get(RuntimeType("DraggableCardShuffler"), "RoomSeedKey");
            var properties = Properties();

            Call(join, "StartGame");
            int seed = (int)Get(join, "pendingShuffleSeed");
            Assert.That(properties[seedKey], Is.EqualTo(seed));
            Assert.That(Get(join, "roomWaitingForShuffleSeed"), Is.SameAs(room));
            Assert.That(properties.Contains("GameStarted"), Is.False);

            Call(join, "StartGame");
            Assert.That(properties[seedKey], Is.EqualTo(seed));
            var changed = (IDictionary)Activator.CreateInstance(properties.GetType());
            changed["UnrelatedProperty"] = seed;
            Call(join, "OnRoomPropertiesUpdate", changed);
            changed[seedKey] = seed ^ 1;
            Call(join, "OnRoomPropertiesUpdate", changed);
            Assert.That(Get(join, "roomWaitingForShuffleSeed"), Is.SameAs(room));
            Assert.That(properties.Contains("GameStarted"), Is.False);

            // Simulate the game already having started before the seed callback arrived.
            properties["GameStarted"] = true;
            changed[seedKey] = seed;
            Call(join, "OnRoomPropertiesUpdate", changed);
            Assert.That(Get(join, "roomWaitingForShuffleSeed"), Is.Null);
            Assert.That(properties["GameStarted"], Is.True);
            Call(join, "StartGame");
            Assert.That(properties[seedKey], Is.EqualTo(seed));
        }

        [UnityTest]
        public IEnumerator MissingExitDestinationLeavesGameplayRoomIntact()
        {
            yield return CreateOfflineRoom();
            Type managerType = RuntimeType("GameManager");
            object previousDestination = Get(managerType, "pendingSceneAfterLeavingRoom");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();

            LogAssert.Expect(LogType.Warning, "Cannot leave room because no target scene was provided.");
            Call(managerType, "LeaveRoomAndLoadScene", " ");
            Assert.That(Get(network, "InRoom"), Is.True);
            Assert.That(Get(network, "CurrentRoom"), Is.SameAs(room));
            Assert.That(Get(managerType, "pendingSceneAfterLeavingRoom"), Is.EqualTo(previousDestination));
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), Is.EqualTo(scene));
        }

        [UnityTest]
        public IEnumerator ExistingLocalAvatarPreventsASecondSpawn()
        {
            yield return CreateOfflineRoom();
            Component manager = Component("GameManager");
            Type lobbyNetwork = RuntimeType("Network");
            string cacheKey = (string)Get(lobbyNetwork, "RejoinRoomPrefKey");
            bool hadCache = PlayerPrefs.HasKey(cacheKey);
            string previousCache = PlayerPrefs.GetString(cacheKey);
            string userKey = (string)Get(lobbyNetwork, "PhotonUserIdPrefKey");
            bool hadUserId = PlayerPrefs.HasKey(userKey);
            string previousUserId = PlayerPrefs.GetString(userKey);
            var authProperty = network.GetProperty("AuthValues");
            object previousAuth = authProperty.GetValue(null);
            var syncProperty = network.GetProperty("AutomaticallySyncScene");
            object previousSync = syncProperty.GetValue(null);
            Component avatar = Component("PlayerController", "Existing avatar");
            Type viewType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Photon.Pun.PhotonView"))
                .Single(type => type != null);
            Component view = avatar.gameObject.AddComponent(viewType);
            avatar.transform.SetParent(null, false);
            try
            {
                Set(view, "<IsMine>k__BackingField", false);
                Assert.That(Call(manager, "HasLocalPlayerModel"), Is.False);
                Set(view, "<IsMine>k__BackingField", true);
                Assert.That(Call(manager, "HasLocalPlayerModel"), Is.True);

                PlayerPrefs.SetString(userKey, "synthetic-gameplay-user");
                authProperty.SetValue(null, null);
                syncProperty.SetValue(null, false);
                Call(manager, "Start");
                Assert.That(Get(authProperty.GetValue(null), "UserId"), Is.EqualTo("synthetic-gameplay-user"));
                Assert.That(syncProperty.GetValue(null), Is.True);
                Assert.That(Call(lobbyNetwork, "GetCachedRoomName"), Is.EqualTo(Get(room, "Name")));
                Assert.That(Get(manager, "hasSpawned"), Is.True);
                Assert.That(Get(manager, "spawnRoutine"), Is.Null);

                var pending = (IEnumerator)Call(manager, "SpawnWhenSceneReady");
                Assert.That(pending.MoveNext(), Is.True);
                Assert.That(pending.MoveNext(), Is.False);
                Assert.That(Get(manager, "hasSpawned"), Is.True);

                Set(manager, "isAttemptingGameplayRejoin", true);
                Set(manager, "isReconnectingToGameplayRoom", true);
                Call(manager, "OnJoinedRoom");
                Assert.That(Get(manager, "isAttemptingGameplayRejoin"), Is.False);
                Assert.That(Get(manager, "isReconnectingToGameplayRoom"), Is.False);
                Assert.That(Get(manager, "hasSpawned"), Is.True);
                Assert.That(Get(manager, "spawnRoutine"), Is.Null);
                Assert.That(Call(lobbyNetwork, "GetCachedRoomName"), Is.EqualTo(Get(room, "Name")));

                Type causeType = manager.GetType().GetMethod("OnDisconnected").GetParameters()[0].ParameterType;
                Call(manager, "OnDisconnected", Enum.Parse(causeType, "DisconnectByClientLogic"));
                Assert.That(Get(manager, "hasSpawned"), Is.False);
                Assert.That(Get(manager, "spawnRoutine"), Is.Null);
                Assert.That(Get(manager, "isReconnectingToGameplayRoom"), Is.False);
                Set(manager, "isReconnectingToGameplayRoom", true);
                Call(manager, "OnConnectedToMaster");
                Assert.That(Get(manager, "isReconnectingToGameplayRoom"), Is.False);
                Assert.That(Get(network, "CurrentRoom"), Is.SameAs(room));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(avatar.gameObject);
                if (hadCache)
                    PlayerPrefs.SetString(cacheKey, previousCache);
                else
                    PlayerPrefs.DeleteKey(cacheKey);
                if (hadUserId)
                    PlayerPrefs.SetString(userKey, previousUserId);
                else
                    PlayerPrefs.DeleteKey(userKey);
                authProperty.SetValue(null, previousAuth);
                syncProperty.SetValue(null, previousSync);
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator PendingSpawnStopsWhenTheGameManagerIsDisabled()
        {
            yield return CreateOfflineRoom();
            Component manager = Component("GameManager");
            Set(manager, "hasSpawned", true);
            var pending = (IEnumerator)Call(manager, "SpawnWhenSceneReady");

            Assert.That(pending.MoveNext(), Is.True);
            Assert.That(pending.Current, Is.TypeOf<WaitForSeconds>());
            Assert.That(pending.MoveNext(), Is.False);
            Assert.That(Get(manager, "spawnRoutine"), Is.Null);
            Assert.That(Get(manager, "hasSpawned"), Is.False);
        }

        [UnityTest]
        public IEnumerator SubmitAuthorityFollowsActiveRoomLockAndReentryClearsWithAttempt()
        {
            yield return CreateOfflineRoom();
            object local = Get(network, "LocalPlayer");
            int localActor = (int)Get(local, "ActorNumber");
            int remoteActor = localActor + 1;
            object peer = Activator.CreateInstance(local.GetType(), Members, null,
                new object[] { "Synthetic puzzle peer", remoteActor, false }, null);
            ((IDictionary)Get(room, "Players")).Add(remoteActor, peer);
            var properties = (IDictionary)Get(room, "CustomProperties");

            object stage = Enum.ToObject(RuntimeType("PuzzleStateManager+PuzzleStage"), 4);
            Set(flow, "CurrentStage", stage);
            Component trigger = Component("PuzzleTrigger");
            Set(flow, "currentSubmitOwnerActorNumber", remoteActor);
            properties["LockOwner"] = remoteActor;
            Assert.That(Call(flow, "CanLocalPlayerSubmitCurrentAttempt"), Is.False);
            object[] attempt = { trigger, null };
            Assert.That(Call(flow, "TryBeginAttempt", attempt), Is.False);
            Assert.That(attempt[1], Is.EqualTo("A teammate is using this puzzle. Try again when they finish."));
            Call(flow, "MarkLocalPuzzleReentryAccess", stage, remoteActor);
            Assert.That(Call(flow, "TryBeginAttempt", attempt), Is.True);
            Assert.That(Call(flow, "CanLocalPlayerSubmitCurrentAttempt"), Is.False);
            Call(flow, "ClearLocalPuzzleAccess");

            Assert.That(Call(flow, "GetRandomActiveActorNumber", localActor), Is.EqualTo(remoteActor));
            Set(peer, "<IsInactive>k__BackingField", true);
            Assert.That(Call(flow, "GetRandomActiveActorNumber", localActor), Is.EqualTo(-1));
            Assert.That(Call(flow, "CanLocalPlayerSubmitCurrentAttempt"), Is.False,
                "A stale room lock should not grant local submit authority");
            properties["LockOwner"] = localActor;
            Assert.That(Call(flow, "CanLocalPlayerSubmitCurrentAttempt"), Is.True);
            Assert.That(Get(flow, "currentSubmitOwnerActorNumber"), Is.EqualTo(localActor));

            Assert.That(Call(flow, "TryBeginAttempt", attempt), Is.True);
            Assert.That(Get(flow, "localPlayerHasActivePuzzleLock"), Is.True);
            properties["PuzzleLocked"] = false;
            properties["LockOwner"] = -1;
            Assert.That(Call(flow, "TryBeginAttempt", attempt), Is.True,
                "The active local attempt can reopen after its room lock is released.");
            Assert.That(properties["PuzzleLocked"], Is.True);
            Assert.That(properties["LockOwner"], Is.EqualTo(localActor));
            Call(flow, "MarkLocalPuzzleReentryAccess", stage, localActor);
            Assert.That(Call(flow, "HasLocalPuzzleReentryAccess", stage, localActor), Is.True);
            Assert.That(Call(flow, "HasLocalPuzzleReentryAccess", stage, remoteActor), Is.False);

            Call(flow, "ClearLocalPuzzleAccess");
            Assert.That(Get(flow, "localPlayerHasActivePuzzleLock"), Is.False);
            Assert.That(Call(flow, "HasLocalPuzzleReentryAccess", stage, localActor), Is.False);
        }

        [UnityTest]
        public IEnumerator DisablingGameManagerCancelsSpawnBeforeItsSceneTransformsAreDestroyed()
        {
            yield return CreateOfflineRoom();
            var go = new GameObject("Synthetic scene manager");
            try
            {
                var manager = go.AddComponent(RuntimeType("GameManager"));
                var spawn = Object("Synthetic spawn").transform;
                Set(manager, "spawnPoints", new[] { spawn });
                Call(manager, "TrySpawnLocalPlayer");
                Assert.That(Get(manager, "spawnRoutine"), Is.Not.Null);
                go.SetActive(false);
                Assert.That(Get(manager, "spawnRoutine"), Is.Null);
                UnityEngine.Object.DestroyImmediate(spawn.gameObject);
                yield return new WaitForSecondsRealtime(.6f);
                Assert.That(Get(manager, "hasSpawned"), Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [UnityTest]
        public IEnumerator DropdownReopensWithRoomSelectionAndFeedbackAndPublishesReset()
        {
            yield return CreateOfflineRoom();
            flow.gameObject.SetActive(false);
            insulin.gameObject.SetActive(false);
            TMP_Dropdown dropdown = Dropdown();
            Component sync = dropdown.gameObject.AddComponent(RuntimeType("PhotonSyncedTMPDropdown"));
            Type photonView = network.Assembly.GetType("Photon.Pun.PhotonView");
            Assert.That(Call(network, "AllocateViewID", dropdown.GetComponent(photonView)), Is.True);
            Root.SetActive(true);
            yield return null;

            string valueKey = (string)Call(sync, "BuildValueKey");
            string colorKey = (string)Call(sync, "BuildColorKey");
            var properties = Properties();
            Call(sync, "SetValueAndSync", 99);
            Call(sync, "SetBackgroundColorAndSync", Color.red);
            Assert.That(dropdown.value, Is.EqualTo(dropdown.options.Count - 1));
            Assert.That(properties[valueKey], Is.EqualTo(dropdown.value));
            Assert.That(properties[colorKey], Is.EqualTo(new[] { 1f, 0f, 0f, 1f }));

            dropdown.gameObject.SetActive(false);
            dropdown.SetValueWithoutNotify(0);
            dropdown.targetGraphic.color = Color.white;
            properties[colorKey] = Color.green;
            dropdown.gameObject.SetActive(true);
            Assert.That(dropdown.value, Is.EqualTo(dropdown.options.Count - 1));
            Assert.That(dropdown.targetGraphic.color, Is.EqualTo(Color.green));
            Call(sync, "RPC_SetBackgroundColor", 0f, 0f, 1f, 1f);
            Assert.That(dropdown.targetGraphic.color, Is.EqualTo(Color.blue));
            Assert.That(properties[colorKey], Is.EqualTo(Color.green));

            var reset = (IDictionary)Activator.CreateInstance(properties.GetType());
            Call(sync, "AddResetProperties", reset);
            Publish(reset);
            Call(sync, "ApplyPersistedRoomState");
            Assert.That(dropdown.value, Is.Zero);
            Assert.That(dropdown.targetGraphic.color, Is.EqualTo(Color.white));
        }

        [UnityTest]
        public IEnumerator UnregisteredGeneratedInputDoesNotShareViewZeroRoomKeysOrSendRpc()
        {
            yield return CreateOfflineRoom();
            var field = Input();
            var sync = field.gameObject.AddComponent(RuntimeType("PhotonSyncedTMPInputField"));
            Call(sync, "Awake");
            field.text = "synthetic";
            Call(sync, "SetBackgroundColorAndSync", Color.green);
            var properties = (IDictionary)Get(room, "CustomProperties");
            Assert.That(properties.Contains("TMPInputText_0"), Is.False);
            Assert.That(properties.Contains("TMPInputColor_0"), Is.False);
            Assert.That(field.text, Is.EqualTo("synthetic"));
        }

        private static readonly bool[] CellRegistrationStates = { false, true };

        [UnityTest]
        public IEnumerator WordSearchCellAppliesFeedbackWithOrWithoutARegisteredView(
            [ValueSource(nameof(CellRegistrationStates))] bool registered)
        {
            yield return CreateOfflineRoom();
            var cell = Component("LetterCell");
            var background = Object("Background").AddComponent<Image>();
            var letter = Object("Letter").AddComponent<TextMeshProUGUI>();
            Set(cell, "backgroundImage", background);
            Set(cell, "letterText", letter);
            var view = cell.GetComponent(network.Assembly.GetType("Photon.Pun.PhotonView"));
            if (registered)
                Assert.That(Call(network, "AllocateViewID", view), Is.True);
            Call(cell, "Awake");
            Assert.That(Get(cell, "pv"), Is.SameAs(view));
            try
            {
                Call(cell, "SetTextColor", Color.blue);
                Assert.That(letter.color, Is.EqualTo(Color.blue));
                Call(cell, "SetSelectedVisual", true);
                Color selectedColor = background.color;
                Assert.That(selectedColor, Is.Not.EqualTo(Color.white));
                Call(cell, "SetResultCorrect");
                Assert.That(background.color, Is.EqualTo(Color.green));
                Call(cell, "SetResultWrong");
                Assert.That(background.color, Is.EqualTo(Color.red));
                Call(cell, "ClearResult");
                Assert.That(background.color, Is.EqualTo(selectedColor));
                Call(cell, "DisableCellUI");
                Assert.That(background.enabled, Is.False);
                Assert.That(background.raycastTarget, Is.False);
            }
            finally
            {
                if (registered)
                    view.GetType().GetProperty("ViewID").SetValue(view, 0);
            }
        }

        [UnityTest]
        public IEnumerator CorrectSubmissionCreatesDeadlineAndDuplicateDoesNotExtendIt()
        {
            yield return CreateOfflineRoom();
            Call(insulin, "SubmitSyringeAnswer");
            object properties = Get(room, "CustomProperties");
            double due = (double)((IDictionary)properties)["SGH_Insulin_AdvanceAt"];
            Assert.That(due, Is.GreaterThan((double)Get(network, "Time")));
            Call(insulin, "SubmitSyringeAnswer");
            Assert.That(((IDictionary)Get(room, "CustomProperties"))["SGH_Insulin_AdvanceAt"], Is.EqualTo(due));
            Assert.That(Get(insulin, "CurrentPart"), Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ResetRejectsOldSubmissionAndExpiredDeadlineCannotReopenPage()
        {
            yield return CreateOfflineRoom();
            Call(insulin, "SubmitSyringeAnswer");
            Call(insulin, "ResetPuzzle");
            int actor = (int)Get(Get(network, "LocalPlayer"), "ActorNumber");
            Call(flow, "ScheduleInsulinAdvance", 1, 0, actor);
            Call(flow, "ProcessPendingInsulinAdvance");
            Call(flow, "RefreshInsulinRoomState");
            IDictionary properties = (IDictionary)Get(room, "CustomProperties");
            Assert.That(properties["SGH_Insulin_Revision"], Is.EqualTo(1));
            Assert.That(properties["SGH_Insulin_AdvanceAt"], Is.EqualTo(0d));
            Assert.That(Get(insulin, "CurrentPart"), Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReplacementMasterCompletesExpiredInsulinSnapshotAndRestoresPartTwo()
        {
            yield return CreateOfflineRoom();
            while ((double)Get(network, "Time") <= 0.01d) yield return null;
            double now = (double)Get(network, "Time");
            Publish(Snapshot(4, 1, now / 2d));
            Call(flow, "ClearInsulinLocalState"); // Simulate loss of local cached transition state.
            Call(flow, "OnMasterClientSwitched", Get(network, "LocalPlayer"));
            Assert.That(Properties()["SGH_Insulin_Revision"], Is.EqualTo(4));
            Assert.That(Properties()["SGH_Insulin_Part"], Is.EqualTo(2));
            Assert.That(Properties()["SGH_Insulin_AdvanceAt"], Is.EqualTo(0d));
            Assert.That(Properties()["LockOwner"], Is.EqualTo(LocalActor()));
            Assert.That(Get(insulin, "CurrentPart"), Is.EqualTo(2));
            Call(insulin, "ApplyRoomPart", 1, false); // Simulate freshly restored UI.
            Call(flow, "ClearInsulinLocalState");
            Call(flow, "RefreshInsulinRoomState");
            Assert.That(Get(insulin, "CurrentPart"), Is.EqualTo(2));
            yield return null;
        }

        [UnityTest]
        public IEnumerator IncorrectSyringeShowsFeedbackWithoutSchedulingAndAllowsRetry()
        {
            yield return CreateOfflineRoom();
            var dropdown = (TMP_Dropdown)Get(insulin, "syringeDropdown");
            Graphic feedback = dropdown.targetGraphic;
            Set(insulin, "wrongColor", Color.red);
            Set(insulin, "correctColor", Color.green);
            int correct = (int)Get(insulin, "correctSyringeIndex");

            Call(flow, "RequestInsulinPart2Transition", 0);
            Assert.That(feedback.color, Is.EqualTo(Color.red));
            Assert.That(Properties()["SGH_Insulin_AdvanceAt"], Is.EqualTo(0d));
            Assert.That(Get(insulin, "CurrentPart"), Is.EqualTo(1));

            Call(flow, "RequestInsulinPart2Transition", correct);
            Assert.That(feedback.color, Is.EqualTo(Color.green));
            Assert.That(Properties()["SGH_Insulin_AdvanceAt"],
                Is.GreaterThan((double)Get(network, "Time")));
        }

        [UnityTest]
        public IEnumerator WrongOwnerAndWrongSelectionCannotSchedule()
        {
            yield return CreateOfflineRoom();
            int actor = (int)Get(Get(network, "LocalPlayer"), "ActorNumber");
            Call(flow, "ScheduleInsulinAdvance", 0, 0, actor);
            Call(flow, "ScheduleInsulinAdvance", 1, 0, actor + 100);
            Assert.That(((IDictionary)Get(room, "CustomProperties"))["SGH_Insulin_AdvanceAt"], Is.EqualTo(0d));
            yield return null;
        }

        private IDictionary Properties() { return (IDictionary)Get(room, "CustomProperties"); }
        private int LocalActor() { return (int)Get(Get(network, "LocalPlayer"), "ActorNumber"); }

        private void ReleaseLock()
        {
            IDictionary properties = Properties();
            properties["PuzzleLocked"] = false;
            properties["LockOwner"] = -1;
        }

        // The lock request and the syringe request are separate messages. If the syringe request is handled
        // first, the master must not drop it: it takes the free lock for the sender and schedules the deadline.
        [UnityTest]
        public IEnumerator RequestOnAFreeLockIsAcceptedAndTakesTheLockForTheSender()
        {
            yield return CreateOfflineRoom();
            ReleaseLock();
            int actor = LocalActor();
            IDictionary properties = Properties();
            Type messageType = network.Assembly.GetType("Photon.Pun.PhotonMessageInfo", true);
            LogAssert.Expect(LogType.Warning, "[Insulin] master request rejected: the RPC carried no sender");
            Call(flow, "RPC_RequestInsulinAdvance", 1, 0, Activator.CreateInstance(messageType));
            Assert.That(properties["PuzzleLocked"], Is.False);
            Assert.That(properties["SGH_Insulin_AdvanceAt"], Is.EqualTo(0d));

            object message = Activator.CreateInstance(messageType, Get(network, "LocalPlayer"), 0, null);
            Call(flow, "RPC_RequestInsulinAdvance", 1, 0, message);
            Assert.That((double)properties["SGH_Insulin_AdvanceAt"], Is.GreaterThan((double)Get(network, "Time")));
            Assert.That(properties["PuzzleLocked"], Is.EqualTo(true));
            Assert.That(properties["LockOwner"], Is.EqualTo(actor));
            yield return null;
        }

        [UnityTest]
        public IEnumerator InsulinRequestRetryStopsWhenThisClientBecomesMaster()
        {
            yield return CreateOfflineRoom();
            var retry = (IEnumerator)Call(flow, "ResendInsulinAdvanceUntilAcknowledged", 1, 0);
            Assert.That(retry.MoveNext(), Is.True);
            Assert.That(retry.Current, Is.TypeOf<WaitForSecondsRealtime>());
            Assert.That(Get(network, "IsMasterClient"), Is.True);
            Assert.That(retry.MoveNext(), Is.False);
            Assert.That(Properties()["SGH_Insulin_AdvanceAt"], Is.EqualTo(0d));
        }

        [UnityTest]
        public IEnumerator SubmitFromTheUiOnAFreeLockSchedulesTheDeadline()
        {
            yield return CreateOfflineRoom();
            ReleaseLock();
            Call(insulin, "SubmitSyringeAnswer");
            IDictionary properties = Properties();
            Assert.That((double)properties["SGH_Insulin_AdvanceAt"], Is.GreaterThan((double)Get(network, "Time")));
            Assert.That(properties["LockOwner"], Is.EqualTo(LocalActor()));
            Assert.That(Get(insulin, "CurrentPart"), Is.EqualTo(1), "Part 2 only appears after the deadline");
            yield return null;
        }

        [UnityTest]
        public IEnumerator RepeatedRequestsOnAFreeLockScheduleExactlyOneDeadline()
        {
            yield return CreateOfflineRoom();
            ReleaseLock();
            int actor = LocalActor();
            Call(flow, "ScheduleInsulinAdvance", 1, 0, actor);
            double due = (double)Properties()["SGH_Insulin_AdvanceAt"];
            for (int i = 0; i < 10; i++) Call(flow, "ScheduleInsulinAdvance", 1, 0, actor);
            Assert.That((double)Properties()["SGH_Insulin_AdvanceAt"], Is.EqualTo(due), "Repeats must not extend the deadline");
            Assert.That(Properties()["LockOwner"], Is.EqualTo(actor));
            yield return null;
        }

        // Taking a free lock must never become taking over someone else's attempt.
        [UnityTest]
        public IEnumerator RequestWhileAnotherPlayerHoldsTheLockIsRejectedAndLeavesTheLockAlone()
        {
            yield return CreateOfflineRoom();
            int actor = LocalActor();
            IDictionary properties = Properties();
            properties["PuzzleLocked"] = true;
            properties["LockOwner"] = actor + 100;
            Call(flow, "ScheduleInsulinAdvance", 1, 0, actor);
            Assert.That(properties["SGH_Insulin_AdvanceAt"], Is.EqualTo(0d));
            Assert.That(properties["PuzzleLocked"], Is.EqualTo(true));
            Assert.That(properties["LockOwner"], Is.EqualTo(actor + 100));
            yield return null;
        }

        [UnityTest]
        public IEnumerator WrongSelectionOnAFreeLockDoesNotTakeTheLock()
        {
            yield return CreateOfflineRoom();
            ReleaseLock();
            Call(flow, "ScheduleInsulinAdvance", 0, 0, LocalActor());
            IDictionary properties = Properties();
            Assert.That(properties["SGH_Insulin_AdvanceAt"], Is.EqualTo(0d));
            Assert.That(properties["PuzzleLocked"], Is.EqualTo(false));
            Assert.That(properties["LockOwner"], Is.EqualTo(-1));
            yield return null;
        }
    }
}
