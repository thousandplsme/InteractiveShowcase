using System;
using TMPro;
using UnityEngine;

namespace InteractiveShowcase.Prototype2
{
    public sealed class SlotController : MonoBehaviour
    {
        public const string Invite = "顔を向けるとスタート！";
        public const string StartingText = "スタート！";
        public const string ResultText = "ラッキー！";
        public const string OfflineText = "準備中";
        public const string ExitText = "また遊んでね！";
        public const string Privacy = "カメラで顔の位置を検出しています。映像は保存しません。";
        public static readonly string[] Symbols = { "★", "◆", "●" };

        [SerializeField] private UdpVisionReceiver receiver;
        [SerializeField] private CircleMarker marker;
        [SerializeField] private TMP_Text instruction, symbol, message;
        [SerializeField] private Color normalColor = new Color(.25f, .9f, .8f, 1);
        [SerializeField] private Color activeColor = new Color(.25f, 1f, .35f, 1);
        private SlotStateMachine machine;
        public SlotState State => machine?.State ?? SlotState.Offline;
        public int StartCount => machine?.StartCount ?? 0;
        public bool SettingsValid { get; private set; }
        public string DisplayedSymbol => symbol != null ? symbol.text : "";
        public string DisplayedMessage => message != null && message.gameObject.activeSelf ? message.text : "";

        public void Configure(UdpVisionReceiver source, CircleMarker circle, TMP_Text header, TMP_Text glyph, TMP_Text text)
        { receiver = source; marker = circle; instruction = header; symbol = glyph; message = text; }

        private void OnEnable() => Initialize();

        public void Initialize(string path = null)
        {
            machine = null; SettingsValid = false;
            try { machine = new SlotStateMachine(SlotSettings.Load(path)); SettingsValid = true; }
            catch (Exception error) when (error is System.IO.IOException || error is UnauthorizedAccessException || error is FormatException)
            { Debug.LogError("Prototype 2 settings unavailable: " + error.GetType().Name, this); }
            Render();
        }

        private void LateUpdate()
        {
            if (!SettingsValid) return;
            var reception = receiver != null ? receiver.State : UdpVisionReceiver.ReceptionState.Stopped;
            bool connected = reception == UdpVisionReceiver.ReceptionState.Tracking || reception == UdpVisionReceiver.ReceptionState.NoFace;
            machine.Tick(Time.realtimeSinceStartupAsDouble, connected, reception == UdpVisionReceiver.ReceptionState.Tracking);
            Render();
        }

        private static void SetText(TMP_Text target, string value)
        { if (target != null && target.text != value) target.text = value; }

        private void Render()
        {
            var state = State;
            bool online = state != SlotState.Offline;
            SetText(instruction, !online ? OfflineText : state == SlotState.AwaitExit ? ExitText : Invite);
            if (symbol != null)
            {
                symbol.gameObject.SetActive(online);
                SetText(symbol, Symbols[machine?.SymbolIndex ?? 0]);
            }
            string value = state == SlotState.Starting ? StartingText : state == SlotState.Result ? ResultText : "";
            SetText(message, value);
            if (message != null) message.gameObject.SetActive(value.Length > 0);
            if (marker != null) marker.color = machine != null && machine.Active ? activeColor : normalColor;
        }

        private void OnDisable() { machine?.Reset(); Render(); }
    }
}
