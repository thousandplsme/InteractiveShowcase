using System;
using NUnit.Framework;

namespace InteractiveShowcase.Prototype2.Tests
{
    public sealed class SlotTests
    {
        private SlotStateMachine Started()
        {
            var m = new SlotStateMachine(new SlotSettings());
            m.Tick(0, true, true); Assert.True(m.Tick(1, true, true)); return m;
        }

        [Test] public void T01_IdleChangesWithoutStarting()
        {
            var m = new SlotStateMachine(new SlotSettings());
            m.Tick(0, true, false); int first = m.SymbolIndex;
            m.Tick(.8, true, false); Assert.AreNotEqual(first, m.SymbolIndex);
            Assert.AreEqual(SlotState.Idle, m.State); Assert.Zero(m.StartCount);
        }
        [Test] public void T02_HoldBoundaryAndInterruption()
        {
            var m = new SlotStateMachine(new SlotSettings());
            m.Tick(0, true, true); Assert.False(m.Tick(.999, true, true));
            m.Tick(1, true, false); m.Tick(2, true, true);
            Assert.False(m.Tick(2.999, true, true)); Assert.True(m.Tick(3, true, true));
            Assert.False(m.Tick(3.001, true, true)); Assert.AreEqual(1, m.StartCount);
        }
        [Test] public void T03_OneExperienceUntilExit()
        {
            var m = Started(); m.Tick(1.3, true, true); Assert.AreEqual(SlotState.Spinning, m.State);
            m.Tick(4.3, true, true); Assert.AreEqual(SlotState.Result, m.State); Assert.Zero(m.SymbolIndex);
            m.Tick(7.3, true, true); Assert.AreEqual(SlotState.AwaitExit, m.State);
            m.Tick(100, true, true); Assert.AreEqual(1, m.StartCount);
        }
        [TestCase(1.1)] [TestCase(2)] [TestCase(5)]
        public void T04_LeaveAndReturnDoesNotRestart(double at)
        {
            var m = Started(); m.Tick(at, true, false); m.Tick(at + .1, true, true);
            m.Tick(7.3, true, true); Assert.AreEqual(SlotState.AwaitExit, m.State); Assert.AreEqual(1, m.StartCount);
        }
        [Test] public void T05_SlowdownAndFixedStop()
        {
            var m = Started(); m.Tick(1.3, true, true); double fast = m.CurrentInterval;
            int symbol = m.SymbolIndex; m.Tick(1.5, true, true); Assert.AreNotEqual(symbol, m.SymbolIndex);
            m.Tick(4.29, true, true); Assert.Greater(m.CurrentInterval, fast);
            Assert.LessOrEqual(m.CurrentInterval, .5); m.Tick(4.3, true, true);
            Assert.Zero(m.SymbolIndex); Assert.AreEqual(SlotState.Result, m.State);
        }
        [Test] public void T06_ResultAndExitBoundary()
        {
            var m = Started(); m.Tick(4.299, true, true); Assert.AreEqual(SlotState.Spinning, m.State);
            m.Tick(4.3, true, true); Assert.AreEqual(SlotState.Result, m.State);
            m.Tick(6.3, true, false); m.Tick(7.299, true, false); Assert.AreEqual(SlotState.Result, m.State);
            m.Tick(7.3, true, false); Assert.AreEqual(SlotState.Idle, m.State);
        }
        [Test] public void T07_AbsenceIsNotLatched()
        {
            var m = Started(); m.Tick(2, true, false); m.Tick(3, true, false);
            m.Tick(6, true, true); m.Tick(7.3, true, true); Assert.AreEqual(SlotState.AwaitExit, m.State);
            m.Tick(8, true, false); m.Tick(8.5, true, true); m.Tick(9, true, false);
            m.Tick(9.999, true, false); Assert.AreEqual(SlotState.AwaitExit, m.State);
            m.Tick(10, true, false); Assert.AreEqual(SlotState.Idle, m.State);
        }
        [Test] public void T08_RearmRequiresNewHold()
        {
            var m = Started(); m.Tick(2, true, false); m.Tick(7.3, true, false);
            m.Tick(8, true, true); Assert.False(m.Tick(8.999, true, true));
            Assert.True(m.Tick(9, true, true)); Assert.AreEqual(2, m.StartCount);
        }
        [TestCase(0)] [TestCase(.5)] [TestCase(1.1)] [TestCase(2)] [TestCase(5)] [TestCase(8)]
        public void T09_DisconnectEveryState(double at)
        {
            var m = new SlotStateMachine(new SlotSettings()); m.Tick(0, true, at != 0);
            if (at >= 1) m.Tick(1, true, true);
            m.Tick(at, true, at != 0);
            m.Tick(at, false, true); Assert.AreEqual(SlotState.Offline, m.State);
            m.Tick(100, true, true); Assert.False(m.Tick(100.999, true, true)); Assert.True(m.Tick(101, true, true));
        }
        [TestCase(1)] [TestCase(1.3)] [TestCase(4.3)] [TestCase(7.3)]
        public void T09_DisconnectWinsDeadline(double at)
        {
            var m = new SlotStateMachine(new SlotSettings()); m.Tick(0, true, true);
            if (at > 1) m.Tick(1, true, true);
            Assert.False(m.Tick(at, false, true)); Assert.AreEqual(SlotState.Offline, m.State);
        }
        [Test] public void T10_SparseUpdatesDoNotExtendDeadlines()
        {
            var m = Started(); Assert.False(m.Tick(1, true, true));
            m.Tick(100, true, true); Assert.AreEqual(SlotState.AwaitExit, m.State); Assert.AreEqual(1, m.StartCount);
            var a = Started(); var b = Started();
            for (int i = 1; i <= 250; i++) a.Tick(1 + i / 100.0, true, true);
            b.Tick(3.5, true, true); Assert.AreEqual(a.SymbolIndex, b.SymbolIndex);
            Assert.AreEqual(a.State, b.State);
            a.Reset(); Assert.Zero(a.StartCount); Assert.AreEqual(SlotState.Offline, a.State);
        }
        [Test] public void T11_ConfigCopyAndCustomTimes()
        {
            var s = new SlotSettings { detectionHoldSeconds=.5, startingSeconds=.2, spinSeconds=1, resultSeconds=.5, exitHoldSeconds=.2 };
            var m = new SlotStateMachine(s); s.detectionHoldSeconds = 10;
            m.Tick(0, true, true); Assert.True(m.Tick(.5, true, true));
            m.Tick(.7, true, true); Assert.AreEqual(SlotState.Spinning, m.State);
            m.Tick(1.7, true, true); Assert.AreEqual(SlotState.Result, m.State);
            m.Tick(2.2, true, true); Assert.AreEqual(SlotState.AwaitExit, m.State);
        }
        [Test] public void T11_CheckedInSettings() { var s = SlotSettings.Load(); Assert.AreEqual(3,s.spinSeconds); }
        [TestCase("{}")] [TestCase("[]")] [TestCase("bad")]
        public void T11_IncompleteSettings(string value) { Assert.Throws<FormatException>(() => SlotSettings.Parse(value)); }
        [TestCase("null")] [TestCase("true")] [TestCase("\"1\"")] [TestCase("NaN")] [TestCase("1e999")] [TestCase("0")] [TestCase("-1")] [TestCase("31")]
        public void T11_InvalidValues(string value)
        {
            string json = UnityEngine.JsonUtility.ToJson(new SlotSettings());
            json = System.Text.RegularExpressions.Regex.Replace(json, "\"spinSeconds\":[^,}]+", "\"spinSeconds\":" + value);
            Assert.Throws<FormatException>(() => SlotSettings.Parse(json));
        }
        [Test] public void T11_DuplicateUnknownAndReversedIntervals()
        {
            string json = UnityEngine.JsonUtility.ToJson(new SlotSettings());
            Assert.Throws<FormatException>(() => SlotSettings.Parse(json.Replace("{", "{\"spinSeconds\":1,")));
            Assert.Throws<FormatException>(() => SlotSettings.Parse(json.Replace("spinSeconds", "unknown")));
            Assert.Throws<FormatException>(() => new SlotSettings { fastIntervalSeconds = 1 }.Validate());
            Assert.Throws<FormatException>(() => new SlotSettings { spinSeconds = .2 }.Validate());
        }
    }
}
