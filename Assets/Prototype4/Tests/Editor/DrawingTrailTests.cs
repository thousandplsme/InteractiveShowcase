using System;
using NUnit.Framework;
using UnityEngine;

namespace InteractiveShowcase.Prototype4.Tests
{
    public sealed class DrawingTrailTests
    {
        [Test]
        public void D01_OlderPointsFadeAndExpireIndividually()
        {
            var trail = new DrawingTrail(DrawingSettings.Load());
            trail.Tick(0, true, Vector2.zero);
            trail.Tick(1, true, Vector2.zero);
            trail.Tick(1.5, true, new Vector2(10, 0));
            var first = trail[0];
            var second = trail[1];
            Assert.AreEqual(1f, trail.Opacity(first, 3));
            Assert.AreEqual(.5f, trail.Opacity(first, 3.5));
            Assert.AreEqual(1f, trail.Opacity(second, 3.5));
            trail.Tick(4, true, null);
            Assert.AreEqual(1, trail.Count);
            Assert.AreEqual(second.AddedAt, trail[0].AddedAt);
            Assert.AreEqual(.5f, trail.Opacity(second, 4));
            trail.Tick(4.5, true, null);
            Assert.Zero(trail.Count);
            Assert.Zero(trail.Opacity(first, 20));
        }

        [Test]
        public void D02_StationaryAndMicroMovementDoNotAccumulate()
        {
            var trail = new DrawingTrail(DrawingSettings.Load());
            trail.Tick(0, true, Vector2.zero);
            trail.Tick(1, true, Vector2.zero);
            for (int i = 2; i < 20; i++) trail.Tick(i, true, new Vector2(i % 3, 0));
            Assert.Zero(trail.Count);
            Assert.AreEqual(DrawingState.Drawing, trail.State);
            trail.Tick(20, true, new Vector2(10, 0));
            Assert.AreEqual(1, trail.Count);
            Assert.False(trail[0].JoinsPrevious);
        }

        [TestCase(3)]
        [TestCase(300)]
        public void D02_HighFrequencyInputIsBoundedForTwoSimulatedMinutes(int limit)
        {
            var settings = DrawingSettings.Load();
            settings.maxPoints = limit;
            var trail = new DrawingTrail(settings);
            trail.Tick(0, true, Vector2.zero);
            int accepted = 0;
            double last = double.NegativeInfinity;
            for (int i = 1000; i <= 121000; i++)
            {
                double now = i / 1000d;
                trail.Tick(now, true, new Vector2(i % 2000, 0));
                if (trail.Count > limit) Assert.Fail("Point limit exceeded.");
                if (trail.Count == 0 || trail[trail.Count - 1].AddedAt != now) continue;
                if (now < last + 1d / settings.samplesPerSecond) Assert.Fail("Sample rate exceeded.");
                accepted++;
                last = now;
            }
            Assert.Greater(accepted, 3000);
            Assert.LessOrEqual(accepted, 3601);
            if (limit == 3) Assert.AreEqual(3, trail.Count);
            else Assert.That(trail.Count, Is.InRange(85, 90));
            Assert.That(trail[0].AddedAt, Is.GreaterThan(118));
        }

        [Test]
        public void D03_DetectionGapEndsStrokeAndExitLetsRemainingInkFade()
        {
            var trail = new DrawingTrail(DrawingSettings.Load());
            trail.Tick(0, true, Vector2.zero);
            trail.Tick(1, true, Vector2.zero);
            trail.Tick(1.1, true, new Vector2(50, 0));
            Assert.True(trail[1].JoinsPrevious);
            trail.Tick(1.2, true, null);
            trail.Tick(1.4, true, new Vector2(-500, 0));
            Assert.AreEqual(DrawingState.Drawing, trail.State);
            Assert.False(trail[2].JoinsPrevious);
            trail.Tick(1.6, true, null);
            trail.Tick(2.59, true, null);
            Assert.AreEqual(DrawingState.Drawing, trail.State);
            trail.Tick(2.6, true, null);
            Assert.AreEqual(DrawingState.Idle, trail.State);
            Assert.AreEqual(3, trail.Count);
            trail.Tick(2.7, true, Vector2.zero);
            trail.Tick(3.7, true, new Vector2(100, 0));
            Assert.AreEqual(1, trail.Count);
            Assert.False(trail[0].JoinsPrevious);
        }

        [Test]
        public void D04_OfflineAndResetClearAndRequireAFullReacquisition()
        {
            var trail = new DrawingTrail(DrawingSettings.Load());
            trail.Tick(0, true, Vector2.zero);
            trail.Tick(1, true, Vector2.zero);
            Assert.True(trail.Tick(1.1, false, null));
            Assert.AreEqual(DrawingState.Offline, trail.State);
            Assert.Zero(trail.Count);
            trail.Tick(1.2, true, new Vector2(40, 50));
            trail.Tick(2.19, true, new Vector2(40, 50));
            Assert.AreEqual(DrawingState.Qualifying, trail.State);
            Assert.Zero(trail.Count);
            trail.Tick(2.21, true, new Vector2(40, 50));
            Assert.AreEqual(1, trail.Count);
            Assert.False(trail[0].JoinsPrevious);
            Assert.True(trail.Reset());
            Assert.Zero(trail.Count);
        }

        [Test]
        public void D04_SettingsRejectMissingAndOutOfRangeValues()
        {
            Assert.Throws<FormatException>(() => DrawingSettings.Parse("{}"));
            var settings = DrawingSettings.Load();
            settings.fadeSeconds = settings.lifetimeSeconds + 1;
            Assert.Throws<FormatException>(() => new DrawingTrail(settings));
            settings.fadeSeconds = 1;
            settings.thickness = float.NaN;
            Assert.Throws<FormatException>(() => new DrawingTrail(settings));
        }
    }
}
