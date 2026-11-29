using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimWorldFrontiers.Sessions
{
    /// <summary>
    /// Produces a deterministic compatibility key for the world and the inputs
    /// that materially affect its generation. It is not a world transfer mechanism.
    /// </summary>
    public static class WorldCompatibilityFingerprint
    {
        public static string Compute(Game game)
        {
            if (game == null || game.World == null || game.World.info == null || Find.WorldGrid == null)
                return string.Empty;

            WorldInfo info = game.World.info;
            StringBuilder canonical = new StringBuilder();
            Append(canonical, "protocol", ProtocolVersion());
            Append(canonical, "seed", info.seedString);
            Append(canonical, "persistentRandomValue", info.persistentRandomValue);
            Append(canonical, "tileCount", Find.WorldGrid.TilesCount);
            Append(canonical, "planetCoverage", info.planetCoverage);
            Append(canonical, "rainfall", info.overallRainfall);
            Append(canonical, "temperature", info.overallTemperature);
            Append(canonical, "population", info.overallPopulation);
            Append(canonical, "landmarkDensity", info.landmarkDensity);
            Append(canonical, "initialMapSize", info.initialMapSize);
            Append(canonical, "pollution", info.pollution);

            if (info.factions != null)
                for (int i = 0; i < info.factions.Count; i++)
                    Append(canonical, "worldFaction", info.factions[i] == null ? string.Empty : info.factions[i].defName);

            Scenario scenario = game.Scenario;
            if (scenario != null)
            {
                Append(canonical, "scenarioName", scenario.name);
                foreach (ScenPart part in scenario.AllParts)
                {
                    if (part == null) continue;
                    Append(canonical, "scenarioPartType", part.GetType().FullName);
                    Append(canonical, "scenarioPartDef", part.def == null ? string.Empty : part.def.defName);
                    FieldInfo[] fields = part.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public);
                    Array.Sort(fields, delegate(FieldInfo left, FieldInfo right) { return string.CompareOrdinal(left.Name, right.Name); });
                    for (int i = 0; i < fields.Length; i++)
                    {
                        if (fields[i].Name == "def" || fields[i].Name == "visible" || fields[i].Name == "summarized") continue;
                        Append(canonical, "scenario." + fields[i].Name, CanonicalValue(fields[i].GetValue(part), 0));
                    }
                }
            }

            // ActiveModsInLoadOrder includes Core and active DLCs as well as workshop mods.
            foreach (ModMetaData mod in ModsConfig.ActiveModsInLoadOrder)
            {
                if (mod == null) continue;
                Append(canonical, "mod", (mod.PackageId ?? string.Empty) + "|" +
                    (mod.ModVersion ?? string.Empty));
            }

            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical.ToString()));
                StringBuilder hex = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return hex.ToString();
            }
        }

        private static string ProtocolVersion()
        {
            return "frontiers-world-v2";
        }

        private static void Append(StringBuilder builder, string key, object value)
        {
            builder.Append(key).Append('=').Append(CanonicalValue(value, 0)).Append('\n');
        }

        private static string CanonicalValue(object value, int depth)
        {
            if (value == null) return "<null>";
            if (value is Def def) return "def:" + def.defName;
            Type type = value.GetType();
            if (type.IsEnum || type.IsPrimitive || value is string || value is decimal)
                return Convert.ToString(value, CultureInfo.InvariantCulture);

            IEnumerable enumerable = value as IEnumerable;
            if (enumerable != null && !(value is string))
            {
                StringBuilder list = new StringBuilder("[");
                foreach (object item in enumerable)
                    list.Append(CanonicalValue(item, depth + 1)).Append(';');
                return list.Append(']').ToString();
            }

            if (depth >= 2) return type.FullName;

            BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
            if (type.IsValueType) flags |= BindingFlags.NonPublic;
            FieldInfo[] fields = type.GetFields(flags);
            Array.Sort(fields, delegate(FieldInfo left, FieldInfo right) { return string.CompareOrdinal(left.Name, right.Name); });
            StringBuilder result = new StringBuilder(type.FullName).Append('{');
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].IsStatic) continue;
                result.Append(fields[i].Name).Append(':')
                    .Append(CanonicalValue(fields[i].GetValue(value), depth + 1)).Append(';');
            }
            return result.Append('}').ToString();
        }
    }
}
