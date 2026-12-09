using System;
using System.Collections.Generic;
using System.Linq;

namespace Noffz.NiSoftware.Rfmx
{
    /// <summary>
    /// An RFmx personality and the names it goes by in NI's packages and .NET assemblies,
    /// which don't always agree (Bluetooth is "bluetooth" in packages but "BT" in its assembly).
    /// </summary>
    /// <param name="Name">Display name, e.g. "Bluetooth", "SpecAn".</param>
    /// <param name="PackageKey">Key in NI Package Manager names, as in "ni-rfmx-&lt;key&gt;-c-runtime".</param>
    /// <param name="AssemblyKey">Key in .NET assembly names, as in "NationalInstruments.RFmx.&lt;key&gt;MX.Fx40.dll".</param>
    public sealed record RfmxPersonality(string Name, string PackageKey, string AssemblyKey)
    {
        /// <summary>
        /// Whether <see cref="RfmxLicenseChecker"/> can check this personality's license with a default
        /// configuration. False for personalities that need instrument-specific setup before Commit
        /// (e.g. VNA needs a VNA instrument and a frequency list), where a failure wouldn't show whether
        /// the license or the configuration was the problem.
        /// </summary>
        public bool LicenseCheckSupported { get; init; } = true;

        public override string ToString() => Name;
    }

    /// <summary>Known RFmx personalities.</summary>
    public static class RfmxPersonalities
    {
        public static readonly RfmxPersonality Bluetooth = new("Bluetooth", "bluetooth", "BT");
        public static readonly RfmxPersonality Cdma2k = new("Cdma2k", "cdma2k", "Cdma2k");
        public static readonly RfmxPersonality Demod = new("Demod", "demod", "Demod");
        public static readonly RfmxPersonality Evdo = new("Evdo", "evdo", "Evdo");
        public static readonly RfmxPersonality Gsm = new("Gsm", "gsm", "Gsm");
        public static readonly RfmxPersonality Lte = new("Lte", "lte", "Lte");
        public static readonly RfmxPersonality NR = new("NR", "nr", "NR");
        public static readonly RfmxPersonality Pulse = new("Pulse", "pulse", "Pulse");
        public static readonly RfmxPersonality SpecAn = new("SpecAn", "specan", "SpecAn");
        public static readonly RfmxPersonality Tdscdma = new("Tdscdma", "tdscdma", "Tdscdma");
        public static readonly RfmxPersonality Uwb = new("Uwb", "uwb", "Uwb");
        // Needs a VNA (not a VST) and a frequency list before Commit; not checked.
        public static readonly RfmxPersonality Vna = new("Vna", "vna", "Vna") { LicenseCheckSupported = false };
        public static readonly RfmxPersonality Wcdma = new("Wcdma", "wcdma", "Wcdma");
        public static readonly RfmxPersonality Wlan = new("Wlan", "wlan", "Wlan");

        public static IReadOnlyList<RfmxPersonality> All { get; } = new[]
        {
            Bluetooth, Cdma2k, Demod, Evdo, Gsm, Lte, NR, Pulse, SpecAn, Tdscdma, Uwb, Vna, Wcdma, Wlan,
        };

        /// <summary>
        /// Finds a personality by any of its names, case-insensitively: "Bluetooth", "bluetooth" or "BT".
        /// </summary>
        /// <exception cref="ArgumentException">The name isn't a known personality.</exception>
        public static RfmxPersonality Find(string name) =>
            TryFind(name) ?? throw new ArgumentException(
                $"Unknown RFmx personality '{name}'. Known: {string.Join(", ", All.Select(p => p.Name))}.", nameof(name));

        public static RfmxPersonality? TryFind(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;

            string trimmed = name!.Trim();
            return All.FirstOrDefault(p =>
                string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(p.PackageKey, trimmed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(p.AssemblyKey, trimmed, StringComparison.OrdinalIgnoreCase));
        }
    }
}
