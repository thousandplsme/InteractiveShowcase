using System;
using System.Linq;
using InteractiveShowcase.Prototype2;
using NUnit.Framework;

namespace InteractiveShowcase.Prototype3.Tests
{
    public sealed class FortuneTests
    {
        private const string Timing = "{\"detectionHoldSeconds\":1,\"startingSeconds\":0.3,\"spinSeconds\":3," +
            "\"resultSeconds\":3,\"exitHoldSeconds\":1,\"idleIntervalSeconds\":0.8,\"fastIntervalSeconds\":0.1,\"slowIntervalSeconds\":0.5}";

        private static string Config(string results) => "{\"timing\":" + Timing + ",\"results\":[" + results + "]}";

        [Test]
        public void O01_AllProductionTicketsHaveExactWeightsAndNames()
        {
            var settings = FortuneSettings.Load();
            Assert.AreEqual(100, settings.TotalWeight);
            var assigned = Enumerable.Range(0, settings.TotalWeight).Select(settings.SelectTicket).ToArray();
            CollectionAssert.AreEqual(new[] { "daikichi", "chukichi", "shokichi" }, settings.Results.Select(result => result.Id));
            CollectionAssert.AreEqual(new[] { "大吉", "中吉", "小吉" }, settings.Results.Select(result => result.Name));
            CollectionAssert.AreEqual(new[] { 10, 60, 30 }, assigned.GroupBy(result => result.Id).Select(group => group.Count()));
            for (int ticket = 0; ticket < assigned.Length; ticket++)
                Assert.AreSame(settings.Results[ticket < 10 ? 0 : ticket < 70 ? 1 : 2], assigned[ticket], $"Ticket {ticket}");
            Assert.Throws<ArgumentOutOfRangeException>(() => settings.SelectTicket(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => settings.SelectTicket(100));
        }

        [Test]
        public void O02_OneDrawPerStartEvenWithLossReentryAndSparseFrames()
        {
            var tickets = new[] { 9, 69 };
            int draws = 0;
            var run = new FortuneRun(FortuneSettings.Load(), total =>
            {
                Assert.AreEqual(100, total);
                return tickets[draws++];
            });

            run.Tick(0, true, true);
            run.Tick(.5, true, false);
            run.Tick(1, true, true);
            run.Tick(1.999, true, true);
            Assert.Zero(draws);
            Assert.Null(run.Selected);
            run.Tick(2, true, true);
            var first = run.Selected;
            Assert.AreEqual("daikichi", first.Id);
            run.Tick(2.5, true, false);
            run.Tick(2.6, true, true);
            run.Tick(6, true, true);
            Assert.AreEqual(SlotState.Result, run.State);
            Assert.AreSame(first, run.Selected);
            run.Tick(15, true, true);
            Assert.AreEqual(SlotState.AwaitExit, run.State);
            Assert.AreEqual(1, draws);
            run.Tick(16, true, false);
            run.Tick(16.99, true, false);
            Assert.AreEqual(SlotState.AwaitExit, run.State);
            run.Tick(17, true, false);
            Assert.AreEqual(SlotState.Idle, run.State);
            Assert.Null(run.Selected);
            run.Tick(18, true, true);
            run.Tick(19, true, true);
            Assert.AreEqual("chukichi", run.Selected.Id);
            Assert.AreEqual(2, draws);
            Assert.AreEqual(draws, run.StartCount);
        }

        [Test]
        public void O04_ExitCompletesButDisconnectDiscardsAndRecoveryQualifiesAgain()
        {
            int draws = 0;
            var run = new FortuneRun(FortuneSettings.Load(), _ => draws++ == 0 ? 99 : 10);
            run.Tick(0, true, true);
            run.Tick(1, true, true);
            run.Tick(1.5, true, false);
            Assert.AreEqual(SlotState.Spinning, run.State);
            run.Tick(4.3, true, false);
            Assert.AreEqual(SlotState.Result, run.State);
            Assert.AreEqual("shokichi", run.Selected.Id);
            run.Tick(5, false, false);
            Assert.AreEqual(SlotState.Offline, run.State);
            Assert.Null(run.Selected);
            run.Tick(10, true, true);
            run.Tick(10.999, true, true);
            Assert.AreEqual(SlotState.Qualifying, run.State);
            Assert.AreEqual(1, draws);
            run.Tick(11, true, true);
            Assert.AreEqual("chukichi", run.Selected.Id);
            Assert.AreEqual(2, draws);
        }

        [Test]
        public void O05_ProductionTimingsUseAbsoluteBoundaries()
        {
            var run = new FortuneRun(FortuneSettings.Load(), _ => 0);
            run.Tick(0, true, false);
            Assert.AreEqual(0, run.SymbolIndex);
            run.Tick(.8, true, false);
            Assert.AreEqual(1, run.SymbolIndex);
            run.Tick(1, true, true);
            run.Tick(1.999, true, true);
            Assert.AreEqual(SlotState.Qualifying, run.State);
            run.Tick(2, true, true);
            Assert.AreEqual(SlotState.Starting, run.State);
            run.Tick(2.299, true, false);
            Assert.AreEqual(SlotState.Starting, run.State);
            run.Tick(2.3, true, false);
            Assert.AreEqual(SlotState.Spinning, run.State);
            run.Tick(5.299, true, false);
            Assert.AreEqual(SlotState.Spinning, run.State);
            run.Tick(5.3, true, false);
            Assert.AreEqual(SlotState.Result, run.State);
            run.Tick(8.299, true, false);
            Assert.AreEqual(SlotState.Result, run.State);
            run.Tick(8.3, true, false);
            Assert.AreEqual(SlotState.Idle, run.State);
            Assert.Null(run.Selected);
        }

        [TestCase("")]
        [TestCase("null")]
        [TestCase("{\"id\":\"a\",\"name\":\"大吉\"}")]
        [TestCase("{\"id\":\"a\",\"name\":\"大吉\",\"weight\":-1}")]
        [TestCase("{\"id\":\"a\",\"name\":\"大吉\",\"weight\":1.0}")]
        [TestCase("{\"id\":\"a\",\"name\":\"大吉\",\"weight\":\"1\"}")]
        [TestCase("{\"id\":\"a\",\"name\":\"大吉\",\"weight\":0}")]
        [TestCase("{\"id\":\"a\",\"name\":\"大吉\",\"weight\":2147483648}")]
        [TestCase("{\"id\":\"a\",\"name\":\"大吉\",\"weight\":999999999999999999999999}")]
        [TestCase("{\"id\":\"a\",\"name\":\"大吉\",\"weight\":2147483647},{\"id\":\"b\",\"name\":\"中吉\",\"weight\":1}")]
        [TestCase("{\"id\":\"a\",\"name\":\"大吉\",\"weight\":1},{\"id\":\"a\",\"name\":\"中吉\",\"weight\":2}")]
        [TestCase("{\"id\":\"a\",\"name\":\"大吉\",\"weight\":1,\"weight\":2}")]
        [TestCase("{\"id\":\" \",\"name\":\"大吉\",\"weight\":1}")]
        [TestCase("{\"id\":\"a\",\"name\":\" \",\"weight\":1}")]
        public void O05_RejectsInvalidResults(string results)
        {
            Assert.Throws<FormatException>(() => FortuneSettings.Parse(Config(results)));
        }

        [Test]
        public void O05_RejectsInvalidTimingAndMalformedJson()
        {
            const string validResult = "{\"id\":\"a\",\"name\":\"大吉\",\"weight\":1}";
            Assert.Throws<FormatException>(() => FortuneSettings.Parse(Config(validResult).Replace("\"startingSeconds\":0.3", "\"startingSeconds\":0")));
            Assert.Throws<FormatException>(() => FortuneSettings.Parse("{"));
            Assert.Throws<FormatException>(() => FortuneSettings.Parse(null));
        }

        [Test]
        public void O05_ZeroWeightIsSkippedAndLargestSupportedTotalIsSafe()
        {
            var settings = FortuneSettings.Parse(Config("{\"id\":\"a\",\"name\":\"大吉\",\"weight\":0}," +
                "{\"id\":\"b\",\"name\":\"中吉\",\"weight\":2147483647}"));
            Assert.AreEqual(int.MaxValue, settings.TotalWeight);
            Assert.AreEqual("b", settings.SelectTicket(0).Id);
            Assert.AreEqual("b", settings.SelectTicket(int.MaxValue - 1).Id);
        }
    }
}
