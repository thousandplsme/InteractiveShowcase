using System;
using UnityEngine;

namespace InteractiveShowcase.Prototype4
{
    public enum DrawingState { Offline, Idle, Qualifying, Drawing }

    public sealed class DrawingTrail
    {
        public readonly struct Point
        {
            public readonly Vector2 Position;
            public readonly double AddedAt;
            public readonly bool JoinsPrevious;

            public Point(Vector2 position, double addedAt, bool joinsPrevious)
            {
                Position = position;
                AddedAt = addedAt;
                JoinsPrevious = joinsPrevious;
            }
        }

        private readonly DrawingSettings settings;
        private readonly Point[] points;
        private readonly double sampleInterval;
        private int head;
        private Vector2 lastPosition;
        private double lastSample = double.NegativeInfinity;
        private double faceSince = double.NaN, absentSince = double.NaN;
        private bool penDown;

        public DrawingState State { get; private set; }
        public int Count { get; private set; }
        public float Thickness => settings.thickness;
        public bool IsFading(double now) => Count > 0 && now >= this[0].AddedAt + settings.lifetimeSeconds - settings.fadeSeconds;

        public DrawingTrail(DrawingSettings settings)
        {
            this.settings = settings.CheckedCopy();
            points = new Point[this.settings.maxPoints];
            sampleInterval = 1d / this.settings.samplesPerSecond;
        }

        public Point this[int index] => index >= 0 && index < Count
            ? points[(head + index) % points.Length] : throw new ArgumentOutOfRangeException(nameof(index));

        public float Opacity(Point point, double now) => Mathf.Clamp01((float)(
            (point.AddedAt + settings.lifetimeSeconds - now) / settings.fadeSeconds));

        public bool Tick(double now, bool connected, Vector2? position)
        {
            if (!connected) return Reset();

            bool changed = Expire(now);
            if (!position.HasValue)
            {
                penDown = false;
                faceSince = double.NaN;
                if (double.IsNaN(absentSince)) absentSince = now;
                if (State != DrawingState.Drawing || now >= absentSince + settings.exitSeconds)
                    State = DrawingState.Idle;
                return changed;
            }

            absentSince = double.NaN;
            if (State != DrawingState.Drawing)
            {
                State = DrawingState.Qualifying;
                if (double.IsNaN(faceSince)) faceSince = now;
                if (now < faceSince + settings.acquireSeconds) return changed;
                changed |= Clear();
                State = DrawingState.Drawing;
            }

            var current = position.Value;
            if (now < lastSample + sampleInterval ||
                (penDown && (current - lastPosition).sqrMagnitude < settings.minDistance * settings.minDistance))
                return changed;

            if (Count == points.Length) RemoveFirst();
            points[(head + Count) % points.Length] = new Point(current, now, penDown && Count > 0);
            Count++;
            lastPosition = current;
            lastSample = now;
            penDown = true;
            return true;
        }

        private bool Expire(double now)
        {
            int before = Count;
            while (Count > 0 && now >= this[0].AddedAt + settings.lifetimeSeconds) RemoveFirst();
            return before != Count;
        }

        private void RemoveFirst()
        {
            points[head] = default;
            head = (head + 1) % points.Length;
            Count--;
        }

        public bool Reset()
        {
            State = DrawingState.Offline;
            return Clear();
        }

        private bool Clear()
        {
            bool changed = Count > 0;
            if (changed) Array.Clear(points, 0, points.Length);
            head = Count = 0;
            penDown = false;
            faceSince = absentSince = double.NaN;
            lastSample = double.NegativeInfinity;
            lastPosition = default;
            return changed;
        }
    }
}
