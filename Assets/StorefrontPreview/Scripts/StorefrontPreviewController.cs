using TMPro;
using UnityEngine;

namespace InteractiveShowcase.StorefrontPreview
{
    public sealed class StorefrontPreviewController : MonoBehaviour
    {
        public const string ScenePath = "Assets/StorefrontPreview/Scenes/StorefrontPreview.unity";
        public const string InviteTitle = "のぞいて\nみよう！";
        public const string InviteHint = "画面の前に立ってみてね";
        public const string GreetingTitle = "みつけた！";
        public const string GreetingHint = "こんにちは！";
        public const string OfflineTitle = "ただいま\n準備中";
        public const string OfflineHint = "準備ができたら遊べるよ";
        public const string Privacy = "カメラで顔の位置を検出します。映像は保存しません。";

        public enum Phase { Offline, Invite, Greeting }

        [SerializeField] private UdpVisionReceiver receiver;
        [SerializeField] private TMP_Text headline;
        [SerializeField] private TMP_Text hint;
        [SerializeField] private RectTransform figure;
        [SerializeField] private CircleMarker halo;
        [SerializeField] private RectTransform greetingSparkles;
        [SerializeField] private Color greetingHalo;
        [SerializeField, Min(0)] private float releaseGraceSeconds = .22f;

        private Color restingHalo;
        private Vector2 restingPosition;
        private float enteredAt;
        private float lastSeenAt;
        private float greetingBlend;

        public Phase State { get; private set; }

        private void OnEnable()
        {
            restingHalo = halo.color;
            restingPosition = figure.anchoredPosition;
            lastSeenAt = float.NegativeInfinity;
            Present(Phase.Offline, Time.unscaledTime);
        }

        private void LateUpdate()
        {
            float now = Time.unscaledTime;
            var reception = receiver.State;
            if (reception == UdpVisionReceiver.ReceptionState.Tracking)
                lastSeenAt = now;
            else if (reception != UdpVisionReceiver.ReceptionState.NoFace)
                lastSeenAt = float.NegativeInfinity;

            Phase next = reception switch
            {
                UdpVisionReceiver.ReceptionState.Tracking => Phase.Greeting,
                UdpVisionReceiver.ReceptionState.NoFace => now - lastSeenAt < releaseGraceSeconds
                    ? Phase.Greeting : Phase.Invite,
                _ => Phase.Offline
            };
            if (next != State)
                Present(next, now);

            bool greeting = State == Phase.Greeting;
            greetingBlend = Mathf.MoveTowards(greetingBlend, greeting ? 1 : 0, 5 * Time.unscaledDeltaTime);
            float wave = Mathf.Sin(now * 2);
            float elapsed = now - enteredAt;
            float jump = greeting ? Mathf.Sin(Mathf.Clamp01(elapsed / .46f) * Mathf.PI) : 0;
            figure.anchoredPosition = restingPosition + Vector2.up * (wave * 13 + greetingBlend * 18 + jump * 34);
            figure.localRotation = Quaternion.Euler(0, 0, wave * (1.8f + greetingBlend * 3));
            halo.color = Color.Lerp(restingHalo, greetingHalo, greetingBlend);
            halo.rectTransform.localScale = Vector3.one * (1 + wave * .024f + greetingBlend * .07f);
            if (greeting)
                greetingSparkles.localScale = Vector3.one * (.75f + .25f * Mathf.Clamp01(elapsed / .24f) + jump * .08f);
        }

        private void Present(Phase phase, float now)
        {
            State = phase;
            enteredAt = now;
            (headline.text, hint.text) = phase switch
            {
                Phase.Invite => (InviteTitle, InviteHint),
                Phase.Greeting => (GreetingTitle, GreetingHint),
                _ => (OfflineTitle, OfflineHint)
            };
            greetingSparkles.gameObject.SetActive(phase == Phase.Greeting);
        }

        private void OnDisable()
        {
            halo.color = restingHalo;
            halo.rectTransform.localScale = Vector3.one;
            figure.anchoredPosition = restingPosition;
            figure.localRotation = Quaternion.identity;
            greetingBlend = 0;
        }
    }
}
