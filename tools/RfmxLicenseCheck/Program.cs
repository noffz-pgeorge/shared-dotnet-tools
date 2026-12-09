using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Noffz.NiSoftware.Rfmx;

namespace RfmxLicenseCheck
{
    /// <summary>
    /// Usage: RfmxLicenseCheck [personality ...] [--json] [--assembly-dir &lt;path&gt;] [--model &lt;5841&gt;] [--no-nipkg]
    ///
    /// Personalities by any name (e.g. LTE, NR, Bluetooth or BT); all known personalities if none are given.
    /// Exit codes: 0 = all usable, 2 = at least one not usable, 1 = the check itself failed.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                var options = new RfmxLicenseCheckOptions
                {
                    AssemblyDirectory = ValueOf(args, "--assembly-dir"),
                    SimulatedModel = ValueOf(args, "--model") ?? "5841",
                    UseNiPackageManager = !args.Contains("--no-nipkg"),
                };

                var names = Positional(args);
                var personalities = names.Count == 0 ? null : names.Select(RfmxPersonalities.Find).ToList();

                var results = RfmxLicenseChecker.Check(personalities, options);

                if (args.Contains("--json"))
                {
                    var json = new JsonSerializerOptions { WriteIndented = true };
                    json.Converters.Add(new JsonStringEnumConverter());
                    Console.WriteLine(JsonSerializer.Serialize(results, json));
                }
                else
                {
                    PrintTable(results);
                }

                return results.All(r => r.IsUsable) ? 0 : 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"RfmxLicenseCheck failed: {ex.Message}");
                return 1;
            }
        }

        private static void PrintTable(IReadOnlyList<RfmxLicenseCheckResult> results)
        {
            foreach (var r in results)
            {
                long totalMs = r.Steps.Sum(s => s.ElapsedMilliseconds);
                string timing = r.Steps.Count == 0 ? "" : $"{totalMs} ms";
                Console.WriteLine($"{r.Personality.Name,-10} {r.Status,-12} {r.AssemblyVersion,-14} {timing,-9} {r.Message}");
            }
        }

        // Values that follow these flags are not personality names.
        private static readonly string[] FlagsWithValue = { "--assembly-dir", "--model" };

        private static List<string> Positional(string[] args)
        {
            var names = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (FlagsWithValue.Contains(args[i])) { i++; continue; }
                if (args[i].StartsWith("--", StringComparison.Ordinal)) continue;
                names.Add(args[i]);
            }
            return names;
        }

        private static string? ValueOf(string[] args, string flag)
        {
            int i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
