using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace SGH.Tests
{
    [Category("RegressionFixes")]
    public class PhotonProtocolRegressionTests : GameTestFixture
    {
        private static Type PhotonType(string name)
        {
            return AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).First(t => t != null);
        }

        private static object Message(byte code, object payload)
        {
            Type type = PhotonType("ExitGames.Client.Photon.EventData");
            object message = Activator.CreateInstance(type);
            Set(message, "Code", code);
            // Photon ParameterCode.Data=245. Supplying the actual wire envelope
            // exercises receivers rather than only testing a helper validator.
            object parameters = Activator.CreateInstance(type.GetField("Parameters", Members).FieldType);
            parameters.GetType().GetProperty("Item").SetValue(parameters, payload, new object[] { (byte)245 });
            Set(message, "Parameters", parameters);
            return message;
        }

        [Test]
        public void AllApplicationEventCodesAreUniqueAndRetiredCodesAreUnused()
        {
            byte[] codes = new[] { "Analytics", "ClueCloseRemaining", "CrosswordText", "CrosswordResult", "WordSearchState" }
                .Select(name => (byte)Get(RuntimeType("SghPhotonEvents"), name)).ToArray();
            Assert.That(codes.Distinct().Count(), Is.EqualTo(5));
            Assert.That(codes.All(code => code > 43 && code < 200), Is.True);
        }

        [TestCase("GameSessionCsvLogger", "GameplayLogEventCode")]
        [TestCase("ClueUI", "ClueCloseRemainingEventCode")]
        [TestCase("CrosswordManager", "CrosswordTextSyncEventCode")]
        [TestCase("CrosswordManager", "CrosswordResultSyncEventCode")]
        [TestCase("WordSearchManager", "WordSearchCellStateEventCode")]
        public void ReceiversIgnoreMalformedAndOtherProtocolPayloads(string type, string codeField)
        {
            object receiver = Component(type);
            byte code = (byte)Get(RuntimeType(type), codeField);
            object[] analytics = { 1, "synthetic", 1, "Synthetic A", 3, 1, 2d, "answer" };
            object[] clue = { "ClueClose_synthetic", 1, 1 };
            object[] crossword = { 0, 0, "a", 1, 1 };
            object[] cells = { 1, 1, 3 };
            foreach (object payload in new object[] { null, "wrong", new object[0], new object[] { null, null, null },
                new object[] { "x", "y", "state" }, analytics, clue, crossword, cells,
                new object[] { 0, 0, "too long", 1, 1 },
                new object[] { 1, "synthetic", 1, "Synthetic A", 3, 1, double.NaN, "answer" } })
                Assert.DoesNotThrow(() => Call(receiver, "OnEvent", Message(code, payload)));
            foreach (byte retired in new byte[] { 41, 42, 43 })
                Assert.DoesNotThrow(() => Call(receiver, "OnEvent", Message(retired, analytics)));
            Assert.DoesNotThrow(() => Call(receiver, "OnEvent", new object[] { null }));
        }

        [Test]
        public void CrosswordHandlesUpdatesBeforeTheGridIsInitialized()
        {
            Component crossword = Component("CrosswordManager");
            byte resultCode = (byte)Get(RuntimeType("SghPhotonEvents"), "CrosswordResult");
            Type resultType = RuntimeType("CrosswordManager+CrosswordCellResultState");
            Set(crossword, "gridSize", 2);
            Assert.That(Get(crossword, "grid"), Is.Null);

            Assert.DoesNotThrow(() => Call(crossword, "OnEvent",
                Message(resultCode, new object[] { 0, 1, 1 })));
            Assert.DoesNotThrow(() => Call(crossword.GetType(), "ApplyInputFieldResultColor",
                null, Enum.Parse(resultType, "Correct")));
            Assert.DoesNotThrow(() => Call(crossword, "SyncCellTextProperty", 0, 1, "A"));
            Assert.That(Get(crossword, "grid"), Is.Null);
        }

        [Test]
        public void CrosswordKeepsNewestLetterAndAppliesResultToItsCell()
        {
            Component crossword = Component("CrosswordManager");
            Type cellType = RuntimeType("CrosswordCell");
            Array grid = Array.CreateInstance(cellType, 2, 2);
            TMP_InputField field = Input();
            Component cell = field.gameObject.AddComponent(cellType);
            Set(cell, "inputField", field);
            grid.SetValue(cell, 1, 0);
            Set(crossword, "gridSize", 2);
            Set(crossword, "grid", grid);
            Type events = RuntimeType("SghPhotonEvents");
            byte textCode = (byte)Get(events, "CrosswordText");
            byte resultCode = (byte)Get(events, "CrosswordResult");

            Call(crossword, "OnEvent", Message(textCode, new object[] { 0, 1, "B", 2, 2 }));
            Call(crossword, "OnEvent", Message(textCode, new object[] { 0, 1, "A", 2, 1 }));
            Assert.That(field.text, Is.EqualTo("B"));
            Call(crossword, "OnEvent", Message(resultCode, new object[] { 0, 1, 1 }));
            Assert.That(field.image.color, Is.EqualTo(Color.green));

            Call(crossword, "OnEvent", Message(textCode, new object[] { 1, 1, "C", 2, 3 }));
            Call(crossword, "OnEvent", Message(resultCode, new object[] { 1, 1, 2 }));
            Assert.That(field.text, Is.EqualTo("B"));
            Assert.That(field.image.color, Is.EqualTo(Color.green));
        }

        [Test]
        public void AnalyticsAcceptsOnlyItsTypedFiniteEightFieldPayload()
        {
            object logger = Component("GameSessionCsvLogger");
            byte code = (byte)Get(RuntimeType("SghPhotonEvents"), "Analytics");
            object[] payload = { 1, "synthetic", 1, "Synthetic A", 3, 1, 2d, "answer" };
            Call(logger, "OnEvent", Message(code, payload));
            Assert.That(((IDictionary)Get(logger, "teamStatsByKey")).Count, Is.EqualTo(1));
            payload[6] = double.PositiveInfinity;
            Call(logger, "OnEvent", Message(code, payload));
            foreach (object row in ((IDictionary)Get(logger, "teamStatsByKey")).Values)
                Assert.That(Get(row, "CorrectAnswers"), Is.EqualTo(1));
        }
    }
}
