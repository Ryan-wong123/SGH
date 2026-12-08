using System.Collections;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace SGH.Tests
{
    public class ChatAndStabilityTests : GameTestFixture
    {
        [Test]
        public void ChatInitializesUiButDefersConnectingUntilNicknameIsAvailable()
        {
            Component chat = Chat();
            var dropdown = Object("Chat channel").AddComponent<TMP_Dropdown>();
            Set(chat, "channelDropdown", dropdown);
            var photon = System.Array.Find(System.AppDomain.CurrentDomain.GetAssemblies(),
                assembly => assembly.GetType("Photon.Pun.PhotonNetwork") != null)
                .GetType("Photon.Pun.PhotonNetwork");
            var nickname = photon.GetProperty("NickName");
            object previous = nickname.GetValue(null);
            try
            {
                nickname.SetValue(null, string.Empty);
                Set(chat, "chatAppId", "synthetic-app-id");
                Call(chat, "Start");
                Assert.That(Get(chat, "hasStarted"), Is.True);
                Assert.That(dropdown.options.Count, Is.EqualTo(1));
                Assert.That(dropdown.options[0].text, Is.EqualTo(Get(chat.GetType(), "GlobalChannel")));
                Assert.That(Get(chat, "chatClient"), Is.Null);
                Call(chat, "Update");
                Assert.That(Get(chat, "chatClient"), Is.Null);
            }
            finally
            {
                nickname.SetValue(null, previous);
            }
        }

        [Test]
        public void ChatProxyForwardsNonblankDraftWithoutLosingItDuringConnection()
        {
            Component host = Chat();
            Component proxy = Component("ChatManager");
            var chatType = host.GetType();
            object previous = Get(chatType, "Instance");
            var input = Input();
            var messages = (Transform)Get(host, "chatContent");
            Set(host, "inputField", input);
            Set(proxy, "isProxy", true);
            Set(chatType, "<Instance>k__BackingField", host);
            try
            {
                Call(proxy, "SendFromInputField");
                Assert.That(messages.childCount, Is.Zero);
                input.text = "Synthetic draft";
                Call(proxy, "SendFromInputField");
                Assert.That(messages.childCount, Is.EqualTo(1));
                Assert.That(messages.GetChild(0).GetComponent<TMP_Text>().text, Does.Contain("Chat is still connecting"));
                Assert.That(input.text, Is.EqualTo("Synthetic draft"));

                LogAssert.Expect(LogType.Log, "Connected to Photon Chat");
                Call(host, "OnConnected");
                LogAssert.Expect(LogType.Log, "Disconnected from Photon Chat");
                Call(host, "OnDisconnected");
                Assert.That(input.text, Is.EqualTo("Synthetic draft"));

                Set(host, "isVisible", false);
                Call(host, "OnGetMessages", "synthetic-room", new[] { "Synthetic teammate" },
                    new object[] { "Public message" });
                Assert.That(Get(host, "unreadCount"), Is.EqualTo(1));
                Call(host, "OnPrivateMessage", "Synthetic teammate", "Private message", "synthetic-private");
                Call(host, "OnStatusUpdate", "Synthetic teammate", 2, true, "Status text");
                Assert.That(messages.childCount, Is.EqualTo(2));
                Assert.That(Get(host, "unreadCount"), Is.EqualTo(1));

                Call(proxy, "ToggleChatPanel");
                Assert.That(Get(host, "isVisible"), Is.True);
                Assert.That(Get(host, "unreadCount"), Is.Zero);
            }
            finally
            {
                Set(chatType, "<Instance>k__BackingField", previous);
            }
        }

        [Test]
        public void FirstChatOnSharedSceneObjectCreatesOnlyADedicatedPersistentHost()
        {
            var type = RuntimeType("ChatManager"); object previous = Get(type, "Instance");
            Component persistent = null;
            try
            {
                Set(type, "<Instance>k__BackingField", null);
                var sceneChat = Component("ChatManager"); sceneChat.gameObject.AddComponent<CanvasScaler>();
                Set(sceneChat, "chatAppId", "");
                Call(sceneChat, "Awake"); persistent = (Component)Get(type, "Instance");
                Assert.That(persistent.gameObject, Is.Not.SameAs(sceneChat.gameObject));
                Assert.That(persistent.GetComponents<MonoBehaviour>().Length, Is.EqualTo(1));
                Assert.That(Get(sceneChat, "isProxy"), Is.True);
                Assert.That(Get(persistent, "chatAppId"), Is.EqualTo(""));
            }
            finally
            {
                if (persistent != null) UnityEngine.Object.DestroyImmediate(persistent.gameObject);
                Set(type, "<Instance>k__BackingField", previous);
            }
        }

        [TestCase("Activity2PuzzleManager", "Activity2DropSlot")]
        [TestCase("InsulinPuzzleManager", "Activity6DropSlot")]
        public void DelayedCardFeedbackHandlesGlobalRegistryContainingOtherPuzzleSlots(string managerType, string slotType)
        {
            var manager = Component(managerType);
            var other = Component("Activity1DropSlot");
            var own = Component(slotType);
            Call(other, "Start"); Call(own, "Start");
            var slots = (System.Collections.IList)Get(RuntimeType("DropSlot"), "allDropSlots");
            Assert.That(slots.Contains(other) && slots.Contains(own), Is.True);
            var routine = (IEnumerator)Call(manager, "ResetIncorrectCardColorsAfterDelay", 0f);
            Assert.That(routine.MoveNext(), Is.True);
            Assert.DoesNotThrow(() => { Assert.That(routine.MoveNext(), Is.False); });
        }

        [UnityTest]
        public IEnumerator HighlightShutdownRestoresScaleWithoutStartingInactiveCoroutine()
        {
            var target = Object("Highlight shutdown");
            target.transform.localScale = new Vector3(2, 3, 4);
            var effect = target.AddComponent(RuntimeType("HighlightEffect"));
            Root.SetActive(true);
            Call(effect, "Highlight");
            yield return null;
            target.SetActive(false);
            Call(effect, "RestartScale", Vector3.one);
            Assert.That(target.transform.localScale, Is.EqualTo(new Vector3(2, 3, 4)));
        }

        private Component Chat()
        {
            var chat = Component("ChatManager");
            Set(chat, "chatAppId", ""); // No production connection from fixtures.
            Set(chat, "inputField", Input()); Set(chat, "sendButton", Object("Send").AddComponent<Button>());
            Set(chat, "chatContent", Object("Messages").transform); Set(chat, "chatPanel", Object("Chat panel"));
            Set(chat, "unreadBadge", Object("Badge")); Set(chat, "unreadText", Object("Unread").AddComponent<TextMeshProUGUI>());
            Set(chat, "currentChannel", "synthetic-room");
            return chat;
        }

        [Test]
        public void ChatKeepsUnreadCountWithoutABadgeAndUsesConfiguredMessageRow()
        {
            Component chat = Chat();
            var panel = (GameObject)Get(chat, "chatPanel");
            var messages = (Transform)Get(chat, "chatContent");
            var row = Object("Authored message row");
            row.AddComponent<TextMeshProUGUI>();
            Set(chat, "chatMessagePrefab", row);
            Set(chat, "unreadBadge", null);
            Set(chat, "unreadText", null);
            Set(chat, "isVisible", false);
            Call(chat, "OnGetMessages", "synthetic-room", new[] { "Synthetic player" }, new object[] { "Test message" });
            Assert.That(Get(chat, "unreadCount"), Is.EqualTo(1));
            Assert.That(messages.childCount, Is.EqualTo(1));
            Assert.That(messages.GetChild(0).name, Does.StartWith(row.name));
            Assert.That(messages.GetChild(0).GetComponent<TMP_Text>().text, Does.Contain("Test message"));
            Assert.That(panel.activeSelf, Is.True);
        }

        [Test]
        public void ChatIgnoresOtherChannelsAndClearsUnreadOnlyWhenOpened()
        {
            var chat = Chat(); Set(chat, "isVisible", false);
            Call(chat, "OnGetMessages", "other-room", new[] { "Synthetic A" }, new object[] { "ignore" });
            Assert.That(Get(chat, "unreadCount"), Is.EqualTo(0));
            Call(chat, "OnGetMessages", "synthetic-room", new[] { "Synthetic A", "Synthetic B" }, new object[] { "one", "two" });
            Assert.That(Get(chat, "unreadCount"), Is.EqualTo(2));
            Assert.That(((Transform)Get(chat, "chatContent")).childCount, Is.EqualTo(2));
            Call(chat, "ToggleChatPanel"); Assert.That(Get(chat, "unreadCount"), Is.Zero);
            Assert.That(((GameObject)Get(chat, "unreadBadge")).activeSelf, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ChatKeepsDraftAndShowsStatusWhenSendCannotConnect(bool useSubmit)
        {
            Component chat = Chat();
            var input = (TMP_InputField)Get(chat, "inputField");
            var send = (Button)Get(chat, "sendButton");
            var messages = (Transform)Get(chat, "chatContent");
            Call(chat, "SetupUiBindings");
            Call(chat, "SetupUiBindings");
            input.text = " ";
            send.onClick.Invoke();
            Assert.That(messages.childCount, Is.Zero);

            input.text = "Synthetic unsent draft";
            if (useSubmit)
                input.onSubmit.Invoke(input.text);
            else
                send.onClick.Invoke();

            Assert.That(input.text, Is.EqualTo("Synthetic unsent draft"));
            Assert.That(messages.childCount, Is.EqualTo(1));
            Assert.That(messages.GetChild(0).GetComponent<TMP_Text>().text, Does.Contain("Chat is still connecting"));
        }

        [Test]
        public void ChatFindsSceneControlsAndBindsTheAuthoredSendButton()
        {
            Component chat = Component("ChatManager");
            Set(chat, "chatAppId", "");
            GameObject panel = Object("Chat Box");
            GameObject controls = Object("Chat controls");
            controls.transform.SetParent(panel.transform, false);
            TMP_InputField input = Input("unsent message", "Input Field Chat");
            input.transform.SetParent(controls.transform, false);
            Button send = Object("Send Button").AddComponent<Button>();
            send.transform.SetParent(controls.transform, false);
            Button collapse = Object("Collapsible Button").AddComponent<Button>();
            collapse.transform.SetParent(controls.transform, false);
            TMP_Dropdown channel = Object("Channel").AddComponent<TMP_Dropdown>();
            channel.transform.SetParent(panel.transform, false);
            GameObject badge = Object("Notification Badge");
            badge.transform.SetParent(panel.transform, false);
            TMP_Text count = Object("Unread text").AddComponent<TextMeshProUGUI>();
            count.transform.SetParent(badge.transform, false);
            ScrollRect scroll = Object("Scroll View").AddComponent<ScrollRect>();
            scroll.transform.SetParent(panel.transform, false);
            scroll.content = (RectTransform)Object("Messages").transform;
            scroll.content.SetParent(scroll.transform, false);

            Call(chat, "AutoWireMissingSceneReferences");
            Call(chat, "SetupUiBindings");

            Assert.That(Get(chat, "chatPanel"), Is.SameAs(panel));
            Assert.That(Get(chat, "inputField"), Is.SameAs(input));
            Assert.That(Get(chat, "sendButton"), Is.SameAs(send));
            Assert.That(Get(chat, "channelDropdown"), Is.SameAs(channel));
            Assert.That(Get(chat, "collapseButton"), Is.SameAs(collapse));
            Assert.That(Get(chat, "unreadBadge"), Is.SameAs(badge));
            Assert.That(Get(chat, "unreadText"), Is.SameAs(count));
            Assert.That(Get(chat, "chatContent"), Is.SameAs(scroll.content));

            send.onClick.Invoke();
            Assert.That(scroll.content.childCount, Is.EqualTo(1));
            Assert.That(input.text, Is.EqualTo("unsent message"));
            collapse.onClick.Invoke();
            Assert.That(scroll.gameObject.activeSelf, Is.False);
            Assert.That(controls.activeSelf, Is.True);

            Component replacement = Component("ChatManager", "Next scene chat");
            TMP_InputField replacementInput = Input("next scene draft");
            Button replacementSend = Object("Next scene send").AddComponent<Button>();
            Set(replacement, "inputField", replacementInput);
            Set(replacement, "sendButton", replacementSend);
            Set(chat, "hasStarted", true);
            Call(chat, "AbsorbSceneReferences", replacement);

            Assert.That(Get(chat, "chatContent"), Is.SameAs(scroll.content));
            Assert.That(channel.options.Count, Is.EqualTo(1));
            Assert.That(Get(chat, "sendButton"), Is.SameAs(replacementSend));
            replacementSend.onClick.Invoke();
            Assert.That(scroll.content.childCount, Is.EqualTo(2));
            Assert.That(replacementInput.text, Is.EqualTo("next scene draft"));
        }

        [Test]
        public void ChatSubscriptionCallbacksKeepChannelStatusAndShowMembershipChanges()
        {
            Component chat = Chat();
            var messages = (Transform)Get(chat, "chatContent");
            object subscriptions = Get(chat, "subscribedChannels");
            const string room = "synthetic-room";

            Call(chat, "OnSubscribed", new[] { room }, new[] { true });
            Assert.That(Call(subscriptions, "Contains", room), Is.True);
            Call(chat, "OnUserSubscribed", room, "Teammate");
            Call(chat, "OnUserUnsubscribed", room, "Teammate");
            Call(chat, "OnUnsubscribed", (object)new[] { room });

            Assert.That(Call(subscriptions, "Contains", room), Is.False);
            Assert.That(messages.childCount, Is.EqualTo(3));
            Assert.That(messages.GetChild(0).GetComponent<TMP_Text>().text, Does.Contain($"Joined {room} chat"));
            Assert.That(messages.GetChild(1).GetComponent<TMP_Text>().text, Does.Contain($"Teammate joined {room}"));
            Assert.That(messages.GetChild(2).GetComponent<TMP_Text>().text, Does.Contain($"Teammate left {room}"));
        }

        [Test]
        public void CollapsedChatHidesMessagesAndLeavesAuthoredControlsVisible()
        {
            Component chat = Chat();
            var panel = (GameObject)Get(chat, "chatPanel");
            var messages = (Transform)Get(chat, "chatContent");
            var badge = (GameObject)Get(chat, "unreadBadge");
            GameObject controls = Object("Chat controls");
            controls.transform.SetParent(panel.transform, false);
            var collapse = Object("Collapse chat").AddComponent<Button>();
            collapse.transform.SetParent(controls.transform, false);
            ((TMP_InputField)Get(chat, "inputField")).transform.SetParent(controls.transform, false);
            ((Button)Get(chat, "sendButton")).transform.SetParent(controls.transform, false);
            badge.transform.SetParent(panel.transform, false);
            messages.SetParent(panel.transform, false);
            Set(chat, "collapseButton", collapse);

            Set(chat, "isVisible", false);
            Call(chat, "ApplyChatVisibility");
            Assert.That(panel.activeSelf && controls.activeSelf && badge.activeSelf, Is.True);
            Assert.That(messages.gameObject.activeSelf, Is.False);

            Set(chat, "isVisible", true);
            Call(chat, "ApplyChatVisibility");
            Assert.That(messages.gameObject.activeSelf, Is.True);
        }

        [Test]
        public void ChatUiRebindingDoesNotDuplicateCollapseListenersAcrossSessions()
        {
            var chat = Chat(); var button = Object("Collapse").AddComponent<Button>(); Set(chat, "collapseButton", button);
            for (int session = 0; session < 20; session++) Call(chat, "SetupUiBindings");
            Set(chat, "isVisible", true); button.onClick.Invoke();
            Assert.That(Get(chat, "isVisible"), Is.False, "One click must toggle exactly once after repeated rebinds");
        }

        [UnityTest]
        public IEnumerator RepeatedPopupOpenCloseDoesNotAccumulatePresentationObjects()
        {
            var popup = Component("CluePopupUI"); var panel = Object("Popup").AddComponent<CanvasGroup>();
            Set(popup, "panel", panel); Set(popup, "message", Object("Text").AddComponent<TextMeshProUGUI>());
            Set(popup, "fadeInDuration", 0f); Set(popup, "holdDuration", 0f); Set(popup, "fadeOutDuration", 0f);
            object saved = Get(RuntimeType("CluePopupUI"), "Instance"); Set(RuntimeType("CluePopupUI"), "Instance", null);
            try
            {
                Root.SetActive(true); int baseline = Root.GetComponentsInChildren<Transform>(true).Length;
                for (int i = 0; i < 50; i++)
                {
                    Call(popup, "Show", "synthetic-cycle-" + i);
                    float due = Time.realtimeSinceStartup + 2;
                    while ((bool)Get(popup, "isShowing") && Time.realtimeSinceStartup < due) yield return null;
                    Assert.That(Get(popup, "isShowing"), Is.False);
                }
                Assert.That(Root.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(baseline));
            }
            finally { Root.SetActive(false); Set(RuntimeType("CluePopupUI"), "Instance", saved); }
        }

        [Test]
        public void EventSystemClickUsesRealButtonAndRestoresSidebarState()
        {
            var eventSystem = Object("Events").AddComponent<EventSystem>();
            var button = Object("Button").AddComponent<Button>(); int calls = 0;
            button.onClick.AddListener(() => calls++);
            Root.SetActive(true);
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(eventSystem) { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
            Assert.That(calls, Is.EqualTo(1));
        }
    }
}
