using InteractiveShowcase.FortuneTrial;
using InteractiveShowcase.Prototype2;
using InteractiveShowcase.Prototype3;
using NUnit.Framework;

namespace InteractiveShowcase.StaffTrial.Tests
{
    public sealed class FortuneTrialSequenceTests
    {
        [TestCase(0, "daikichi")]
        [TestCase(10, "chukichi")]
        [TestCase(70, "shokichi")]
        public void CuesEmitOnceAndResultMatchesTheTicket(int ticket, string expected)
        {
            var settings = FortuneSettings.Load();
            var timing = settings.CopyTiming();
            timing.spinSeconds = 2.0;
            timing.resultSeconds = 2.0;
            int draws = 0;
            var run = new FortuneTrialSequence(settings.WithTiming(timing), _ => { draws++; return ticket; }, .25);
            Assert.That(run.Tick(0, true, true), Is.EqualTo(FortuneTrialCue.None));
            Assert.That(run.Progress(.5), Is.EqualTo(.5f));
            Assert.That(run.Tick(.6, true, false), Is.EqualTo(FortuneTrialCue.None));
            Assert.That(run.Progress(.6), Is.Zero);
            Assert.That(run.Tick(1, true, true), Is.EqualTo(FortuneTrialCue.None));
            Assert.That(run.Tick(2, true, true), Is.EqualTo(FortuneTrialCue.Start));
            Assert.That(run.Tick(2.1, true, true), Is.EqualTo(FortuneTrialCue.None));
            Assert.That(run.Tick(3, true, false), Is.EqualTo(FortuneTrialCue.None));
            Assert.That(run.State, Is.EqualTo(SlotState.Spinning));
            Assert.That(run.Tick(4.31, true, false), Is.EqualTo(FortuneTrialCue.Stop));
            Assert.That(run.Result, Is.Null);
            Assert.That(run.Tick(4.5, true, false), Is.EqualTo(FortuneTrialCue.None));
            Assert.That(run.Tick(4.6, true, false), Is.EqualTo(FortuneTrialCue.Reveal));
            Assert.That(run.Result.Id, Is.EqualTo(expected));
            Assert.That(run.Tick(4.7, true, true), Is.EqualTo(FortuneTrialCue.None));
            Assert.That(draws, Is.EqualTo(1));
            Assert.That(run.Tick(5, false, false), Is.EqualTo(FortuneTrialCue.None));
            Assert.That(run.Result, Is.Null);
            Assert.That(run.Tick(6, true, true), Is.EqualTo(FortuneTrialCue.None));
            Assert.That(run.Tick(7, true, true), Is.EqualTo(FortuneTrialCue.Start));
            Assert.That(draws, Is.EqualTo(2));
            Assert.That(settings.CopyTiming().spinSeconds, Is.EqualTo(3));
        }
    }
}
