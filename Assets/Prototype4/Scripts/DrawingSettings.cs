using System;
using System.IO;
using UnityEngine;

namespace InteractiveShowcase.Prototype4
{
    [Serializable]
    public sealed class DrawingSettings
    {
        public float acquireSeconds, exitSeconds, lifetimeSeconds, fadeSeconds, minDistance, thickness;
        public int samplesPerSecond, maxPoints;

        public static DrawingSettings Load() => Parse(File.ReadAllText(
            Path.Combine(Directory.GetParent(Application.dataPath).FullName, "config/prototype4.json")));

        public static DrawingSettings Parse(string json)
        {
            DrawingSettings settings;
            try { settings = JsonUtility.FromJson<DrawingSettings>(json); }
            catch (ArgumentException error) { throw new FormatException("Invalid drawing settings JSON.", error); }
            if (settings == null) throw new FormatException("Drawing settings are empty.");
            settings.Validate();
            return settings;
        }

        internal DrawingSettings CheckedCopy()
        {
            Validate();
            return (DrawingSettings)MemberwiseClone();
        }

        private void Validate()
        {
            if (!Within(acquireSeconds, .05f, 30) || !Within(exitSeconds, .05f, 30) ||
                !Within(lifetimeSeconds, .05f, 30) || !Within(fadeSeconds, .05f, lifetimeSeconds) ||
                !Within(minDistance, 1, 100) || !Within(thickness, 1, 100) ||
                samplesPerSecond < 1 || samplesPerSecond > 60 || maxPoints < 2 || maxPoints > 1024)
                throw new FormatException("Drawing settings are missing or outside their supported ranges.");
        }

        private static bool Within(float value, float low, float high) => value >= low && value <= high;
    }
}
