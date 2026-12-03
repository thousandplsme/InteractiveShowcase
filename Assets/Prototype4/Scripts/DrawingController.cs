using System;
using System.IO;
using TMPro;
using UnityEngine;

namespace InteractiveShowcase.Prototype4
{
    // The trail samples after FaceFollower has updated the marker's smoothed position.
    [DefaultExecutionOrder(100)]
    public sealed class DrawingController : MonoBehaviour
    {
        public const string Offline = "準備中";
        public const string Invite = "顔を映してお絵かき";
        public const string Drawing = "顔を動かして描こう！";
        public const string Privacy = "カメラで顔の位置を検出しています。映像や線は保存しません。";

        [SerializeField] private UdpVisionReceiver receiver;
        [SerializeField] private RectTransform marker;
        [SerializeField] private DrawingTrailGraphic graphic;
        [SerializeField] private TMP_Text instruction;

        private DrawingTrail trail;
        public DrawingState State => trail?.State ?? DrawingState.Offline;

        public void Configure(UdpVisionReceiver source, RectTransform cursor, DrawingTrailGraphic drawing, TMP_Text header)
        {
            receiver = source;
            marker = cursor;
            graphic = drawing;
            instruction = header;
        }

        private void OnEnable()
        {
            try { trail = new DrawingTrail(DrawingSettings.Load()); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is FormatException)
            {
                Debug.LogError("Prototype 4 settings unavailable: " + error.GetType().Name, this);
            }
            if (graphic != null) graphic.Bind(trail);
            UpdateInstruction();
        }

        private void LateUpdate()
        {
            if (trail == null || graphic == null) return;
            var reception = receiver != null ? receiver.State : UdpVisionReceiver.ReceptionState.Stopped;
            bool face = reception == UdpVisionReceiver.ReceptionState.Tracking;
            bool connected = graphic.isActiveAndEnabled && (face || reception == UdpVisionReceiver.ReceptionState.NoFace);
            Vector2? position = face && marker != null && marker.gameObject.activeInHierarchy
                ? graphic.MarkerPosition(marker) : (Vector2?)null;
            double now = Time.realtimeSinceStartupAsDouble;
            if (trail.Tick(now, connected, position) || trail.IsFading(now)) graphic.Redraw(now);
            UpdateInstruction();
        }

        private void OnDisable()
        {
            trail?.Reset();
            trail = null;
            if (graphic != null) graphic.Bind(null);
            UpdateInstruction();
        }

        private void UpdateInstruction()
        {
            string label = State == DrawingState.Offline ? Offline : State == DrawingState.Drawing ? Drawing : Invite;
            if (instruction != null && instruction.text != label) instruction.text = label;
        }
    }
}
