using UnityEngine;

namespace InteractiveShowcase.Prototype4
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DrawingTrailGraphic : UnityEngine.UI.MaskableGraphic
    {
        private const int CapSegments = 10;
        public DrawingTrail Trail { get; private set; }
        private double now;

        public void Bind(DrawingTrail trail)
        {
            Trail = trail;
            SetVerticesDirty();
        }

        public void Redraw(double time)
        {
            now = time;
            SetVerticesDirty();
        }

        public Vector2 MarkerPosition(RectTransform marker) => ClampPoint(rectTransform.InverseTransformPoint(marker.position));

        public Vector2 ClampPoint(Vector2 point)
        {
            var rect = rectTransform.rect;
            float radius = (Trail?.Thickness ?? 0) * .5f;
            float x = Mathf.Min(radius, rect.width * .5f);
            float y = Mathf.Min(radius, rect.height * .5f);
            return new Vector2(Mathf.Clamp(point.x, rect.xMin + x, rect.xMax - x),
                Mathf.Clamp(point.y, rect.yMin + y, rect.yMax - y));
        }

        protected override void OnDisable()
        {
            Trail?.Reset();
            base.OnDisable();
        }

        protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper mesh)
        {
            mesh.Clear();
            if (Trail == null || rectTransform.rect.width <= 0 || rectTransform.rect.height <= 0) return;

            float radius = Mathf.Min(Trail.Thickness, Mathf.Min(rectTransform.rect.width, rectTransform.rect.height)) * .5f;
            Vector2 previous = default;
            Color32 previousColor = default;
            for (int i = 0; i < Trail.Count; i++)
            {
                var point = Trail[i];
                var center = ClampPoint(point.Position);
                Color tint = color;
                tint.a *= Trail.Opacity(point, now);
                if (i > 0 && point.JoinsPrevious)
                    AddSegment(mesh, previous, center, radius, previousColor, tint);
                AddDisc(mesh, center, radius, tint);
                previous = center;
                previousColor = tint;
            }
        }

        private static void AddSegment(UnityEngine.UI.VertexHelper mesh, Vector2 from, Vector2 to, float radius, Color32 a, Color32 b)
        {
            Vector2 direction = (to - from).normalized;
            Vector2 side = new Vector2(-direction.y, direction.x) * radius;
            int index = mesh.currentVertCount;
            mesh.AddVert(from + side, a, Vector2.zero);
            mesh.AddVert(from - side, a, Vector2.zero);
            mesh.AddVert(to - side, b, Vector2.zero);
            mesh.AddVert(to + side, b, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index, index + 2, index + 3);
        }

        private static void AddDisc(UnityEngine.UI.VertexHelper mesh, Vector2 center, float radius, Color32 tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(center, tint, Vector2.zero);
            for (int i = 0; i < CapSegments; i++)
            {
                float angle = i * (2 * Mathf.PI / CapSegments);
                mesh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, tint, Vector2.zero);
                mesh.AddTriangle(start, start + i + 1, start + (i + 1) % CapSegments + 1);
            }
        }
    }
}
