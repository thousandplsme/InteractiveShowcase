using System;
using System.IO;
using InteractiveShowcase.Prototype2;
using TMPro;
using UnityEngine;

namespace InteractiveShowcase.Prototype3
{
    public sealed class FortuneController : MonoBehaviour
    {
        [SerializeField] private UdpVisionReceiver receiver;
        [SerializeField] private CircleMarker marker;
        [SerializeField] private TMP_Text instruction, display, message;

        private static readonly Color NormalColor = new Color(.25f, .9f, .8f, 1);
        private static readonly Color ActiveColor = new Color(.25f, 1f, .35f, 1);
        private FortuneRun run;

        public SlotState State => run?.State ?? SlotState.Offline;
        public int StartCount => run?.StartCount ?? 0;
        public string SelectedId => run?.Selected?.Id;
        public string DisplayedText => display != null && display.gameObject.activeSelf ? display.text : "";
        public bool SettingsValid => run != null;

        public void Configure(UdpVisionReceiver source, CircleMarker circle, TMP_Text header, TMP_Text center, TMP_Text status)
        {
            receiver = source;
            marker = circle;
            instruction = header;
            display = center;
            message = status;
        }

        private void OnEnable() => Initialize();

        public void Initialize(string path = null, Func<int, int> drawTicket = null)
        {
            run = null;
            try
            {
                run = new FortuneRun(FortuneSettings.Load(path), drawTicket ?? RandomTicket);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is FormatException)
            {
                Debug.LogError("Prototype 3 settings unavailable: " + error.GetType().Name, this);
            }
            Render();
        }

        private static int RandomTicket(int total) => UnityEngine.Random.Range(0, total);

        private void LateUpdate()
        {
            if (run == null) return;
            var reception = receiver != null ? receiver.State : UdpVisionReceiver.ReceptionState.Stopped;
            bool face = reception == UdpVisionReceiver.ReceptionState.Tracking;
            run.Tick(Time.realtimeSinceStartupAsDouble, face || reception == UdpVisionReceiver.ReceptionState.NoFace, face);
            Render();
        }

        private void OnDisable()
        {
            run = null;
            Render();
        }

        private void Render()
        {
            var state = State;
            string header = state == SlotState.Offline ? SlotController.OfflineText
                : state == SlotState.AwaitExit ? SlotController.ExitText : SlotController.Invite;
            if (instruction != null && instruction.text != header) instruction.text = header;

            string center = state == SlotState.Offline ? "" : state == SlotState.Result ? run.Selected.Name
                : SlotController.Symbols[run.SymbolIndex];
            SetVisibleText(display, center);
            SetVisibleText(message, state == SlotState.Starting ? SlotController.StartingText : "");
            if (marker != null) marker.color = run != null && run.Active ? ActiveColor : NormalColor;
        }

        private static void SetVisibleText(TMP_Text target, string value)
        {
            if (target == null) return;
            if (target.text != value) target.text = value;
            bool visible = value.Length > 0;
            if (target.gameObject.activeSelf != visible) target.gameObject.SetActive(visible);
        }
    }
}
