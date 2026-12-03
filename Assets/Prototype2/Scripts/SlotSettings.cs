using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace InteractiveShowcase.Prototype2
{
    [Serializable]
    public sealed class SlotSettings
    {
        public double detectionHoldSeconds = 1;
        public double startingSeconds = .3;
        public double spinSeconds = 3;
        public double resultSeconds = 3;
        public double exitHoldSeconds = 1;
        public double idleIntervalSeconds = .8;
        public double fastIntervalSeconds = .1;
        public double slowIntervalSeconds = .5;

        public static SlotSettings Load(string path = null) => Parse(File.ReadAllText(path ??
            Path.Combine(Directory.GetParent(Application.dataPath).FullName, "config/prototype2.json")));

        public void Validate()
        {
            foreach (double value in new[] { detectionHoldSeconds, startingSeconds, spinSeconds, resultSeconds,
                exitHoldSeconds, idleIntervalSeconds, fastIntervalSeconds, slowIntervalSeconds })
                if (double.IsNaN(value) || double.IsInfinity(value) || value < .05 || value > 30)
                    throw new FormatException("P2 durations must be finite and 0.05..30 seconds.");
            if (fastIntervalSeconds > slowIntervalSeconds || slowIntervalSeconds > spinSeconds)
                throw new FormatException("Require fastInterval <= slowInterval <= spinSeconds.");
        }

        public static SlotSettings Parse(string json)
        {
            const string number = @"-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?";
            string member = "\"(?<key>detectionHoldSeconds|startingSeconds|spinSeconds|resultSeconds|exitHoldSeconds|idleIntervalSeconds|fastIntervalSeconds|slowIntervalSeconds)\"\\s*:\\s*(?<value>" + number + ")";
            if (json == null || !Regex.IsMatch(json, @"\A\s*\{\s*" + member + @"(?:\s*,\s*" + member + @")*\s*\}\s*\z"))
                throw new FormatException("Invalid P2 settings JSON.");
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (Match match in Regex.Matches(json, member))
            {
                if (!seen.Add(match.Groups["key"].Value)) throw new FormatException("Duplicate P2 field.");
                if (!double.TryParse(match.Groups["value"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                    || double.IsNaN(value) || double.IsInfinity(value) || value < .05 || value > 30)
                    throw new FormatException("Invalid P2 duration.");
            }
            if (seen.Count != 8) throw new FormatException("All eight P2 fields are required.");
            var settings = JsonUtility.FromJson<SlotSettings>(json);
            settings.Validate();
            return settings;
        }

        public SlotSettings Copy() => (SlotSettings)MemberwiseClone();
    }
}
