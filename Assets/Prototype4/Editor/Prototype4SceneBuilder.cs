using InteractiveShowcase.Editor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace InteractiveShowcase.Prototype4.Editor
{
    public static class Prototype4SceneBuilder
    {
        public static string Create() => PrototypeSceneAuthoring.Create("Assets/Prototype0/Scenes/Prototype0.unity",
            "Assets/Prototype4/Scenes/Prototype4.unity", Configure);

        private static void Configure(Scene scene)
        {
            var receiver = PrototypeSceneAuthoring.Component<UdpVisionReceiver>(scene);
            var marker = PrototypeSceneAuthoring.Component<CircleMarker>(scene);
            var canvas = PrototypeSceneAuthoring.Component<Canvas>(scene);
            var font = PrototypeSceneAuthoring.Font("Assets/Prototype4/Fonts/P4 Drawing SDF.asset",
                DrawingController.Offline + DrawingController.Invite + DrawingController.Drawing + DrawingController.Privacy);

            var trail = new GameObject("DrawingTrail", typeof(RectTransform), typeof(CanvasRenderer), typeof(DrawingTrailGraphic))
                .GetComponent<DrawingTrailGraphic>();
            PrototypeSceneAuthoring.Stretch(trail.rectTransform, canvas.transform, Vector2.zero, Vector2.one);
            trail.transform.SetAsFirstSibling();
            trail.color = new Color(.24f, .91f, .80f, 1);
            trail.raycastTarget = false;
            var header = PrototypeSceneAuthoring.Label(canvas.transform, font, "Instruction", DrawingController.Offline, 64, .82f, .96f);
            PrototypeSceneAuthoring.Label(canvas.transform, font, "Privacy", DrawingController.Privacy, 30, .04f, .14f);
            var controller = receiver.gameObject.AddComponent<DrawingController>();
            controller.Configure(receiver, marker.rectTransform, trail, header);
        }
    }
}
