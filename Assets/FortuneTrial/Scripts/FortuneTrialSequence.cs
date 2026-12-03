using System;
using InteractiveShowcase.Prototype2;
using InteractiveShowcase.Prototype3;
using UnityEngine;

namespace InteractiveShowcase.FortuneTrial
{
    public enum FortuneTrialCue { None, Start, Stop, Reveal }

    public sealed class FortuneTrialSequence
    {
        private readonly FortuneRun run;
        private readonly double detectionHold;
        private readonly double revealDelay;

        public SlotState State => run.State;
        public FortuneSettings.Result Result => ResultVisible ? run.Selected : null;
        public int StartCount => run.StartCount;
        public int SymbolIndex => run.SymbolIndex;
        public double EnteredAt { get; private set; }
        public bool ResultVisible { get; private set; }

        public FortuneTrialSequence(FortuneSettings settings, Func<int, int> drawTicket, double revealDelay)
        {
            var timings = settings.CopyTiming();
            if (revealDelay < 0 || revealDelay >= timings.resultSeconds || double.IsNaN(revealDelay))
                throw new ArgumentOutOfRangeException(nameof(revealDelay));
            detectionHold = timings.detectionHoldSeconds;
            this.revealDelay = revealDelay;
            run = new FortuneRun(settings, drawTicket);
        }

        public float Progress(double now) => State == SlotState.Qualifying
            ? Mathf.Clamp01((float)((now - EnteredAt) / detectionHold)) : 0f;

        public FortuneTrialCue Tick(double now, bool connected, bool face)
        {
            SlotState previous = State;
            run.Tick(now, connected, face);
            if (previous != State)
            {
                EnteredAt = now;
                ResultVisible = false;
                if (State == SlotState.Starting) return FortuneTrialCue.Start;
                if (State == SlotState.Result) return FortuneTrialCue.Stop;
            }
            if (State != SlotState.Result || ResultVisible || now < EnteredAt + revealDelay)
                return FortuneTrialCue.None;
            ResultVisible = true;
            return FortuneTrialCue.Reveal;
        }
    }
}
