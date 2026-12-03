using System;
using InteractiveShowcase.Prototype2;

namespace InteractiveShowcase.Prototype3
{
    public sealed class FortuneRun
    {
        private readonly FortuneSettings settings;
        private readonly SlotStateMachine slot;
        private readonly Func<int, int> drawTicket;

        public FortuneSettings.Result Selected { get; private set; }
        public SlotState State => slot.State;
        public int StartCount => slot.StartCount;
        public int SymbolIndex => slot.SymbolIndex;
        public bool Active => slot.Active;

        public FortuneRun(FortuneSettings settings, Func<int, int> drawTicket)
        {
            this.settings = settings;
            this.drawTicket = drawTicket;
            slot = settings.CreateSlot();
        }

        public void Tick(double now, bool connected, bool face)
        {
            if (slot.Tick(now, connected, face))
                Selected = settings.SelectTicket(drawTicket(settings.TotalWeight));
            else if (State == SlotState.Offline || State == SlotState.Idle)
                Selected = null;
        }
    }
}
