using System;

namespace InteractiveShowcase.Prototype2
{
    public enum SlotState { Offline, Idle, Qualifying, Starting, Spinning, Result, AwaitExit }

    // Absolute deadlines prevent a slow frame from extending every later stage.
    public sealed class SlotStateMachine
    {
        private readonly SlotSettings settings;
        private double faceSince = double.NaN, absentSince = double.NaN, idleSince;
        private double startedAt, previousTime = double.NegativeInfinity;
        public SlotState State { get; private set; } = SlotState.Offline;
        public int StartCount { get; private set; }
        public int SymbolIndex { get; private set; }
        public double CurrentInterval { get; private set; }
        public bool Active => State == SlotState.Starting || State == SlotState.Spinning || State == SlotState.Result;

        public SlotStateMachine(SlotSettings settings)
        {
            settings.Validate();
            this.settings = settings.Copy();
        }

        public void Reset()
        {
            State = SlotState.Offline;
            StartCount = SymbolIndex = 0;
            faceSince = absentSince = double.NaN;
            previousTime = double.NegativeInfinity;
        }

        public bool Tick(double now, bool connected, bool face)
        {
            if (double.IsNaN(now) || double.IsInfinity(now) || now < previousTime)
                throw new ArgumentOutOfRangeException(nameof(now), "Supply finite, monotonic time.");
            previousTime = now;
            if (!connected)
            {
                State = SlotState.Offline;
                faceSince = absentSince = double.NaN;
                SymbolIndex = 0;
                return false;
            }
            if (State == SlotState.Offline) { State = SlotState.Idle; idleSince = now; }
            if (State == SlotState.Idle || State == SlotState.Qualifying)
            {
                CurrentInterval = settings.idleIntervalSeconds;
                SymbolIndex = (int)(Math.Floor((now - idleSince) / CurrentInterval) % 3);
                if (!face) { faceSince = double.NaN; State = SlotState.Idle; return false; }
                if (State == SlotState.Idle) { State = SlotState.Qualifying; faceSince = now; }
                if (now < faceSince + settings.detectionHoldSeconds) return false;
                // Start at the observation that confirms detection, never in the past.
                startedAt = now;
                absentSince = double.NaN;
                State = SlotState.Starting;
                StartCount++;
                return true;
            }

            if (face) absentSince = double.NaN;
            else if (double.IsNaN(absentSince)) absentSince = now;
            double elapsed = now - startedAt;
            double spinStart = startedAt + settings.startingSeconds;
            double spinEnd = spinStart + settings.spinSeconds;
            double resultEnd = spinEnd + settings.resultSeconds;
            if (now < spinStart) State = SlotState.Starting;
            else if (now < spinEnd)
            {
                State = SlotState.Spinning;
                double t = now - spinStart;
                double slope = (settings.slowIntervalSeconds - settings.fastIntervalSeconds) / settings.spinSeconds;
                CurrentInterval = settings.fastIntervalSeconds + slope * t;
                // Integral of frequency: deterministic at any frame rate, with no catch-up loop.
                double ticks = slope == 0 ? t / settings.fastIntervalSeconds
                    : Math.Log(CurrentInterval / settings.fastIntervalSeconds) / slope;
                SymbolIndex = (int)(Math.Floor(ticks) % 3);
            }
            else if (now < resultEnd) { State = SlotState.Result; SymbolIndex = 0; }
            else
            {
                SymbolIndex = 0;
                State = !face && now >= absentSince + settings.exitHoldSeconds ? SlotState.Idle : SlotState.AwaitExit;
                if (State == SlotState.Idle) { idleSince = now; faceSince = absentSince = double.NaN; }
            }
            return false;
        }
    }
}
