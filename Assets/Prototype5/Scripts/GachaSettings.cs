using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using InteractiveShowcase.Prototype3;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace InteractiveShowcase.Prototype5
{
    public sealed class GachaSettings
    {
        public sealed class Result
        {
            private readonly FortuneSettings.Result ticket;
            public string Id => ticket.Id;
            public string Name => ticket.Name;
            public int Weight => ticket.Weight;
            public string Rarity { get; }
            public Sprite Art { get; }

            internal Result(FortuneSettings.Result ticket, Sprite art, string rarity)
            {
                this.ticket = ticket;
                Art = art;
                Rarity = rarity;
            }
        }

        private readonly Dictionary<string, Result> byId;
        public FortuneSettings Lottery { get; }
        public IReadOnlyList<Result> Results { get; }

        private GachaSettings(FortuneSettings lottery, Result[] results)
        {
            Lottery = lottery;
            Results = Array.AsReadOnly(results);
            byId = new Dictionary<string, Result>(results.Length, StringComparer.Ordinal);
            foreach (var result in results) byId.Add(result.Id, result);
        }

        public Result Find(string id) => byId[id];

        public static GachaSettings Load(string path = null) => Parse(File.ReadAllText(path ??
            Path.Combine(Directory.GetParent(Application.dataPath).FullName, "config/prototype5.json")),
            id => Resources.Load<Sprite>("Prototype5/" + id));

        public static GachaSettings Parse(string json, Func<string, Sprite> loadArt)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new FormatException("Gacha settings are empty.");
            JObject root;
            try
            {
                root = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            }
            catch (JsonException error)
            {
                throw new FormatException("Invalid gacha settings JSON.", error);
            }

            if (root.Count != 2 || !(root["timing"] is JObject timing) || !(root["results"] is JArray entries) || entries.Count != 3)
                throw new FormatException("Gacha settings require timing and three results.");

            var tickets = new JArray();
            var rarity = new string[entries.Count];
            for (int i = 0; i < entries.Count; i++)
            {
                if (!(entries[i] is JObject entry) || entry.Count != 4 || entry["id"]?.Type != JTokenType.String ||
                    !Regex.IsMatch((string)entry["id"], @"\A[a-z][a-z0-9_-]*\z") ||
                    entry["name"] == null || entry["weight"] == null)
                    throw new FormatException("A gacha result requires an ID, name, weight and rarity.");

                var rank = entry["rarity"];
                if (rank == null || (rank.Type != JTokenType.Null &&
                    (rank.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)rank))))
                    throw new FormatException("Rarity must be a nonempty name or null.");

                rarity[i] = (string)rank ?? "";
                tickets.Add(new JObject { ["id"] = entry["id"], ["name"] = entry["name"], ["weight"] = entry["weight"] });
            }

            // Keep ticket validation and selection in the tested P3 lottery.
            var lottery = FortuneSettings.Parse(new JObject { ["timing"] = timing, ["results"] = tickets }.ToString(Formatting.None));
            var results = new Result[entries.Count];
            var usedArt = new HashSet<Sprite>();
            for (int i = 0; i < entries.Count; i++)
            {
                var ticket = lottery.Results[i];
                var art = loadArt(ticket.Id);
                if (art == null || !usedArt.Add(art)) throw new FormatException("Gacha art is missing or duplicated: " + ticket.Id);
                results[i] = new Result(ticket, art, rarity[i]);
            }
            return new GachaSettings(lottery, results);
        }
    }
}
