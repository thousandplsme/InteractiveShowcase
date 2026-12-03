using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using InteractiveShowcase.Prototype2;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace InteractiveShowcase.Prototype3
{
    public sealed class FortuneSettings
    {
        public sealed class Result
        {
            public string Id { get; }
            public string Name { get; }
            public int Weight { get; }

            internal Result(string id, string name, int weight)
            {
                Id = id;
                Name = name;
                Weight = weight;
            }
        }

        private readonly SlotSettings timing;
        private readonly Result[] results;
        public IReadOnlyList<Result> Results { get; }
        public int TotalWeight { get; }

        private FortuneSettings(SlotSettings timing, Result[] results, int totalWeight)
        {
            this.timing = timing;
            this.results = results;
            Results = Array.AsReadOnly(results);
            TotalWeight = totalWeight;
        }

        internal SlotStateMachine CreateSlot() => new SlotStateMachine(timing);

        public SlotSettings CopyTiming() => timing.Copy();

        public FortuneSettings WithTiming(SlotSettings schedule)
        {
            schedule.Validate();
            return new FortuneSettings(schedule.Copy(), results, TotalWeight);
        }

        public static FortuneSettings Load(string path = null) => Parse(File.ReadAllText(path ??
            Path.Combine(Directory.GetParent(Application.dataPath).FullName, "config/prototype3.json")));

        public static FortuneSettings Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new FormatException("Fortune settings are empty.");
            JObject root;
            try
            {
                root = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            }
            catch (JsonException error)
            {
                throw new FormatException("Invalid fortune settings JSON.", error);
            }

            if (root.Count != 2 || !(root["timing"] is JObject timing) || !(root["results"] is JArray entries) || entries.Count == 0)
                throw new FormatException("Fortune settings require timing and at least one result.");

            var slot = SlotSettings.Parse(timing.ToString(Formatting.None));
            var results = new Result[entries.Count];
            var ids = new HashSet<string>(StringComparer.Ordinal);
            long total = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                if (!(entries[i] is JObject entry) || entry.Count != 3 ||
                    entry["id"]?.Type != JTokenType.String || entry["name"]?.Type != JTokenType.String ||
                    entry["weight"]?.Type != JTokenType.Integer ||
                    !int.TryParse(entry["weight"].ToString(Formatting.None), NumberStyles.None, CultureInfo.InvariantCulture, out int weight))
                    throw new FormatException("Each fortune requires an ID, a name and a nonnegative integer weight.");

                string id = (string)entry["id"];
                string name = (string)entry["name"];
                if (string.IsNullOrWhiteSpace(id) || id != id.Trim() || !ids.Add(id) || string.IsNullOrWhiteSpace(name))
                    throw new FormatException("Fortune IDs must be unique and names must be nonempty.");

                total += weight;
                if (total > int.MaxValue) throw new FormatException("Total fortune weight is too large.");
                results[i] = new Result(id, name, weight);
            }

            if (total == 0) throw new FormatException("At least one fortune must have a positive weight.");
            return new FortuneSettings(slot, results, (int)total);
        }

        public Result SelectTicket(int ticket)
        {
            if (ticket < 0 || ticket >= TotalWeight) throw new ArgumentOutOfRangeException(nameof(ticket));
            foreach (var result in results)
            {
                if (ticket < result.Weight) return result;
                ticket -= result.Weight;
            }
            throw new InvalidOperationException("Ticket did not match a fortune.");
        }
    }
}
