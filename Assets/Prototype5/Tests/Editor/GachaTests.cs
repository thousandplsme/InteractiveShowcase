using System;
using System.Linq;
using InteractiveShowcase.Prototype2;
using InteractiveShowcase.Prototype3;
using NUnit.Framework;
using UnityEngine;

namespace InteractiveShowcase.Prototype5.Tests
{
    public sealed class GachaTests
    {
        private const string Timing = "{\"detectionHoldSeconds\":1,\"startingSeconds\":0.3,\"spinSeconds\":3," +
            "\"resultSeconds\":3,\"exitHoldSeconds\":1,\"idleIntervalSeconds\":0.8,\"fastIntervalSeconds\":0.1,\"slowIntervalSeconds\":0.5}";
        private const string SampleResults = "{\"id\":\"cpu\",\"name\":\"CPU\",\"weight\":2,\"rarity\":\"R\"}," +
            "{\"id\":\"memory\",\"name\":\"MEM\",\"weight\":5,\"rarity\":null}," +
            "{\"id\":\"ssd\",\"name\":\"SSD\",\"weight\":3,\"rarity\":\"S\"}";

        private static string Config(string results) => "{\"timing\":" + Timing + ",\"results\":[" + results + "]}";
        private static Sprite Art(string id) => Resources.Load<Sprite>("Prototype5/" + id);

        [Test]
        public void G01_ProductionResultsHaveDistinctOriginalSpritesAndLabels()
        {
            var results = GachaSettings.Load().Results;
            CollectionAssert.AreEqual(new[] { "cpu", "memory", "ssd" }, results.Select(result => result.Id));
            CollectionAssert.AreEqual(new[] { "CPU", "メモリ", "SSD" }, results.Select(result => result.Name));
            Assert.AreEqual(3, results.Select(result => result.Art).Distinct().Count());
            foreach (var result in results)
            {
                Assert.AreEqual(result.Id, result.Art.name);
                Assert.AreEqual(256, result.Art.texture.width);
                Assert.AreEqual(256, result.Art.texture.height);
            }
        }

        [TestCase("\"id\":\"memory\"", "\"id\":\"cpu\"")]
        [TestCase("\"id\":\"memory\"", "\"id\":\"../memory\"")]
        [TestCase("\"id\":\"memory\"", "\"id\":\"missing\"")]
        [TestCase("\"name\":\"MEM\",", "")]
        [TestCase("\"weight\":5,", "")]
        [TestCase("\"weight\":5", "\"weight\":-5")]
        [TestCase("\"weight\":5", "\"weight\":5.5")]
        [TestCase("\"rarity\":null", "\"unknown\":null")]
        [TestCase("\"rarity\":null", "\"rarity\":\" \"")]
        [TestCase("\"rarity\":null", "\"rarity\":false")]
        public void G01_RejectsInvalidResultDefinitions(string from, string to)
        {
            Assert.Throws<FormatException>(() => GachaSettings.Parse(Config(SampleResults.Replace(from, to)), Art));
        }

        [Test]
        public void G01_RejectsAbsentOrReusedArt()
        {
            Assert.Throws<FormatException>(() => GachaSettings.Parse(Config(SampleResults), _ => null));
            Assert.Throws<FormatException>(() => GachaSettings.Parse(Config(SampleResults), _ => Art("cpu")));
            Assert.AreEqual("", GachaSettings.Parse(Config(SampleResults), Art).Find("memory").Rarity);
        }

        [Test]
        public void G02_ProductionTicketsMatchApprovedProbabilitiesAndRarities()
        {
            var settings = GachaSettings.Load();
            Assert.AreEqual(100, settings.Lottery.TotalWeight);
            CollectionAssert.AreEqual(new[] { 10, 60, 30 }, settings.Results.Select(result => result.Weight));
            CollectionAssert.AreEqual(new[] { "レア", "ノーマル", "アンコモン" }, settings.Results.Select(result => result.Rarity));
            var expected = Enumerable.Repeat("cpu", 10).Concat(Enumerable.Repeat("memory", 60)).Concat(Enumerable.Repeat("ssd", 30));
            CollectionAssert.AreEqual(expected, Enumerable.Range(0, 100).Select(ticket => settings.Lottery.SelectTicket(ticket).Id));
        }

        [Test]
        public void G02_OneDrawPerStartAndResetDespiteSparseUpdates()
        {
            var settings = GachaSettings.Parse(Config(SampleResults), Art);
            var expectedIds = new[] { "cpu", "cpu", "memory", "memory", "memory", "memory", "memory", "ssd", "ssd", "ssd" };
            CollectionAssert.AreEqual(expectedIds, Enumerable.Range(0, 10).Select(ticket => settings.Lottery.SelectTicket(ticket).Id));

            int draws = 0;
            var run = new FortuneRun(settings.Lottery, _ => draws++ == 0 ? 1 : 7);
            run.Tick(0, true, true);
            run.Tick(1, true, true);
            var first = run.Selected;
            Assert.AreEqual("cpu", first.Id);
            run.Tick(2, true, false);
            run.Tick(2.1, true, true);
            run.Tick(6, true, true);
            Assert.AreEqual(SlotState.Result, run.State);
            Assert.AreSame(first, run.Selected);
            run.Tick(9, true, true);
            Assert.AreEqual(SlotState.AwaitExit, run.State);
            Assert.AreEqual(1, draws);

            run.Tick(10, false, false);
            Assert.Null(run.Selected);
            run.Tick(11, true, true);
            run.Tick(11.99, true, true);
            Assert.AreEqual(1, draws);
            run.Tick(12, true, true);
            Assert.AreEqual("ssd", run.Selected.Id);
            Assert.AreEqual(2, draws);
        }
    }
}
