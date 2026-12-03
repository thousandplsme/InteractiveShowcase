using System;
using System.IO;
using InteractiveShowcase.Prototype2;
using InteractiveShowcase.Prototype3;
using TMPro;
using UnityEngine;

namespace InteractiveShowcase.Prototype5
{
    public sealed class GachaController : MonoBehaviour
    {
        public const string Invite = "顔を向けるとパーツガチャ";
        [SerializeField] private UdpVisionReceiver receiver;
        [SerializeField] private CircleMarker marker;
        [SerializeField] private UnityEngine.UI.Image artwork;
        [SerializeField] private TMP_Text instruction, caption, rarity;

        private static readonly Color NormalColor = new Color(.25f, .9f, .8f, 1);
        private static readonly Color ActiveColor = new Color(.25f, 1f, .35f, 1);
        private GachaSettings settings;
        private FortuneRun run;
        public SlotState State => run?.State ?? SlotState.Offline;
        public string SelectedId => run?.Selected?.Id;
        public int StartCount => run?.StartCount ?? 0;

        public void Configure(UdpVisionReceiver source, CircleMarker circle, UnityEngine.UI.Image art, TMP_Text header,
            TMP_Text label, TMP_Text rank)
        {
            receiver = source;
            marker = circle;
            artwork = art;
            instruction = header;
            caption = label;
            rarity = rank;
        }

        private void OnEnable() => Initialize();

        public void Initialize(string path = null, Func<int, int> drawTicket = null)
        {
            run = null;
            settings = null;
            try
            {
                settings = GachaSettings.Load(path);
                run = new FortuneRun(settings.Lottery, drawTicket ?? RandomTicket);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is FormatException)
            {
                Debug.LogError("Prototype 5 settings unavailable: " + error.GetType().Name, this);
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
            settings = null;
            Render();
        }

        private void Render()
        {
            var state = State;
            string header = state == SlotState.Offline ? SlotController.OfflineText : state == SlotState.AwaitExit ? SlotController.ExitText : Invite;
            if (instruction != null && instruction.text != header) instruction.text = header;

            var result = state == SlotState.Result ? settings.Find(SelectedId) : null;
            Sprite sprite = result?.Art;
            if (result == null && state != SlotState.Offline && state != SlotState.AwaitExit)
                sprite = settings.Results[run.SymbolIndex].Art;
            if (artwork != null)
            {
                if (artwork.sprite != sprite) artwork.sprite = sprite;
                if (artwork.gameObject.activeSelf != (sprite != null)) artwork.gameObject.SetActive(sprite != null);
            }
            SetVisibleText(caption, result?.Name ?? (state == SlotState.Starting ? SlotController.StartingText : ""));
            SetVisibleText(rarity, result?.Rarity ?? "");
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
