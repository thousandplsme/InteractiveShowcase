using System;
using System.IO;
using InteractiveShowcase.Prototype2;
using InteractiveShowcase.Prototype3;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace InteractiveShowcase.FortuneTrial
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class FortuneTrialController : MonoBehaviour
    {
        public const string ScenePath = "Assets/FortuneTrial/Scenes/FortuneTrial.unity";
        public const string ModeTitle = "おみくじ演出比較";
        public const string IdleLabel = "顔を映すとおみくじが始まります";
        public const string ReadyLabel = "そのまま少しお待ちください";
        public const string ExitLabel = "次の方へ交代してください";
        public const string ResultLabel = "今日の運勢";
        public const string OfflineLabel = "カメラ送信を待っています";
        public const string ErrorLabel = "おみくじの設定を確認してください";
        public const string StartLabel = "スタート";
        public const string SpinLabel = "抽選中";
        public const string StopLabel = "停止";
        public static readonly string[] EffectLabels = { "演出なし", "メダル演出", "玉の演出" };
        private static readonly Color Teal = new Color32(112, 232, 207, 255);
        private static readonly Color Gold = new Color32(254, 188, 84, 255);
        private static readonly Color Neutral = new Color32(74, 117, 147, 255);

        [SerializeField] private UdpVisionReceiver receiver;
        [SerializeField] private CircleMarker marker;
        [SerializeField] private TMP_Text header, stage, center, effectLabel, volumeLabel;
        [SerializeField] private Image accent, progress, characterArt;
        [SerializeField] private GameObject characterPlaceholder;
        [SerializeField] private Button effectButton, volumeButton;
        [SerializeField] private ResultDecoration decoration;
        [SerializeField, Range(0f, 1f)] private float volume = .25f;
        [SerializeField] private ResultEffect effect = ResultEffect.None;
        [SerializeField, Range(.5f, 12f)] private float spinSeconds = 3f;
        [SerializeField, Range(1f, 15f)] private float resultSeconds = 3f;
        [SerializeField, Range(.12f, .8f)] private float revealDelay = .28f;

        private AudioSource speaker;
        private GameObject progressTrack;
        private AudioClip startSound, stopSound, revealSound;
        private FortuneTrialSequence sequence;
        private ResultEffect currentEffect;
        private double revealedAt;

        public SlotState State => sequence?.State ?? SlotState.Offline;
        public string ResultId => sequence?.Result?.Id;
        public string ResultName => sequence?.Result?.Name;
        public int StartCount => sequence?.StartCount ?? 0;

        private void Awake()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var input = new GameObject("FortuneTrialEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                input.transform.SetParent(transform, false);
                input.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            speaker = GetComponent<AudioSource>();
            progressTrack = progress.transform.parent.gameObject;
            speaker.playOnAwake = false;
            speaker.spatialBlend = 0;
            startSound = FortuneTrialSound.Make("Start", .11f, 660);
            stopSound = FortuneTrialSound.Make("Stop", .10f, 392);
            revealSound = FortuneTrialSound.Make("Reveal", .13f, 523.25f, 659.25f, 783.99f);
            effectButton.onClick.AddListener(CycleEffect);
            volumeButton.onClick.AddListener(CycleVolume);
            ApplyOptions();
        }

        private void OnEnable()
        {
            try
            {
                var settings = FortuneSettings.Load();
                var timing = settings.CopyTiming();
                timing.spinSeconds = spinSeconds;
                timing.resultSeconds = resultSeconds;
                sequence = new FortuneTrialSequence(settings.WithTiming(timing), count => UnityEngine.Random.Range(0, count), revealDelay);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException
                || error is FormatException || error is ArgumentOutOfRangeException)
            {
                sequence = null;
                Debug.LogError("Fortune trial configuration: " + error.Message, this);
            }
            Draw(Time.realtimeSinceStartupAsDouble);
        }

        private void LateUpdate()
        {
            if (sequence == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            var reception = receiver.State;
            bool face = reception == UdpVisionReceiver.ReceptionState.Tracking;
            var cue = sequence.Tick(now, face || reception == UdpVisionReceiver.ReceptionState.NoFace, face);
            if (cue == FortuneTrialCue.Start)
            {
                currentEffect = effect;
                Play(startSound);
            }
            else if (cue == FortuneTrialCue.Stop) Play(stopSound);
            else if (cue == FortuneTrialCue.Reveal)
            {
                revealedAt = now;
                Play(revealSound);
            }
            else if (State == SlotState.Offline && speaker.isPlaying) speaker.Stop();
            Draw(now);
        }

        private void Draw(double now)
        {
            var state = State;
            bool visible = sequence != null && sequence.ResultVisible;
            bool qualifying = state == SlotState.Qualifying;
            SetText(header, sequence == null ? ErrorLabel : state switch
            {
                SlotState.Offline => OfflineLabel,
                SlotState.Qualifying => ReadyLabel,
                SlotState.AwaitExit => ExitLabel,
                SlotState.Idle => IdleLabel,
                _ => ""
            });
            SetText(stage, state switch
            {
                SlotState.Starting => StartLabel,
                SlotState.Spinning => SpinLabel,
                SlotState.Result => visible ? ResultLabel : StopLabel,
                _ => ""
            });
            SetText(center, visible ? sequence.Result.Name : state switch
            {
                SlotState.Offline => "—",
                SlotState.Result => SlotController.Symbols[0],
                _ => SlotController.Symbols[sequence.SymbolIndex]
            });

            float age = visible ? Mathf.Max(0, (float)(now - revealedAt)) : 0;
            center.rectTransform.localScale = Vector3.one * (visible ? 1.11f + .07f * Mathf.Exp(-8f * age) : 1f);
            accent.color = state == SlotState.Result ? Gold : qualifying || state == SlotState.Starting ? Teal : Neutral;
            center.color = visible ? Gold : Color.white;
            marker.enabled = state != SlotState.Spinning && state != SlotState.Result;
            bool showProgress = qualifying || state == SlotState.Starting;
            if (progressTrack.activeSelf != showProgress) progressTrack.SetActive(showProgress);
            progress.fillAmount = qualifying ? Mathf.Max(.04f, sequence.Progress(now)) : state == SlotState.Starting ? 1 : 0;
            characterArt.enabled = visible && characterArt.sprite != null;
            characterPlaceholder.SetActive(visible && characterArt.sprite == null);
            decoration.Draw(visible ? currentEffect : ResultEffect.None, Mathf.Min(age, 1.4f));
            effectButton.interactable = state == SlotState.Offline || state == SlotState.Idle || state == SlotState.Qualifying || state == SlotState.AwaitExit;
        }

        private void Play(AudioClip clip)
        {
            if (volume == 0) return;
            speaker.clip = clip;
            speaker.Play();
        }

        private void CycleEffect()
        {
            effect = (ResultEffect)(((int)effect + 1) % EffectLabels.Length);
            ApplyOptions();
        }

        private void CycleVolume()
        {
            volume = volume < .25f ? .25f : volume < .5f ? .5f : 0;
            ApplyOptions();
        }

        private void ApplyOptions()
        {
            SetText(effectLabel, EffectLabels[(int)effect]);
            SetText(volumeLabel, volume == 0 ? "消音" : $"音量 {Mathf.RoundToInt(100 * volume)}%");
            speaker.volume = volume;
            if (volume == 0) speaker.Stop();
        }

        private static void SetText(TMP_Text target, string value)
        {
            if (target.text != value) target.text = value;
        }

        private void OnDisable()
        {
            if (speaker != null) speaker.Stop();
        }

        private void OnDestroy()
        {
            Destroy(startSound);
            Destroy(stopSound);
            Destroy(revealSound);
        }
    }
}
