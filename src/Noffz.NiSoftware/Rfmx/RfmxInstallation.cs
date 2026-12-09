using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Noffz.NiSoftware.Rfmx
{
    /// <summary>Whether an RFmx personality is installed, according to NI Package Manager.</summary>
    /// <param name="Personality">The personality.</param>
    /// <param name="IsInstalled">Its runtime package is installed.</param>
    /// <param name="Version">Version of the runtime package, if installed (e.g. "25.0.1.49170-0+f18").</param>
    public sealed record RfmxPersonalityInstallation(RfmxPersonality Personality, bool IsInstalled, string? Version);

    /// <summary>Which RFmx personalities are installed.</summary>
    /// <remarks>
    /// "Installed" means the personality's runtime package is present:
    /// <c>ni-rfmx-&lt;key&gt;-c-runtime</c> or <c>ni-rfmx-&lt;key&gt;-&lt;version&gt;-dotnet-runtime</c>.
    /// License packages (<c>-runtime-licence</c>, <c>-development-licence</c>) don't count: RFmx bundles
    /// install them for products that aren't installed, which is why NI License Manager can list
    /// a personality that isn't there. Names are matched exactly, so packages like
    /// "ni-rfmx-bluetooth-generation-runtime" or "ni-rfmx-bluetoothdtm-…" don't count as Bluetooth.
    /// Installed says nothing about licensing; use <see cref="RfmxLicenseChecker"/> for that.
    /// </remarks>
    public static class RfmxInstallation
    {
        /// <summary>Runs NI Package Manager and reports each personality.</summary>
        /// <param name="personalities">Personalities to report; all known ones if null.</param>
        /// <param name="nipkgPath">nipkg.exe path; the default install location if null.</param>
        public static IReadOnlyList<RfmxPersonalityInstallation> Discover(
            IEnumerable<RfmxPersonality>? personalities = null, string? nipkgPath = null) =>
            FromPackages(NiPackageManager.ListInstalled(nipkgPath), personalities);

        public static IReadOnlyList<RfmxPersonalityInstallation> FromPackages(
            IEnumerable<NiPackage> packages, IEnumerable<RfmxPersonality>? personalities = null)
        {
            var byName = new Dictionary<string, NiPackage>(StringComparer.OrdinalIgnoreCase);
            foreach (var package in packages)
            {
                if (!byName.ContainsKey(package.Name))
                    byName.Add(package.Name, package);
            }

            var result = new List<RfmxPersonalityInstallation>();
            foreach (var personality in personalities ?? RfmxPersonalities.All)
            {
                string key = personality.PackageKey;
                var dotnetRuntime = new Regex(
                    $@"^ni-rfmx-{Regex.Escape(key)}-\d+(\.\d+)*-dotnet-runtime$", RegexOptions.IgnoreCase);

                NiPackage? runtime =
                    (byName.TryGetValue($"ni-rfmx-{key}-c-runtime", out var cRuntime) ? cRuntime : null)
                    ?? byName.Values.FirstOrDefault(p => dotnetRuntime.IsMatch(p.Name));

                result.Add(new RfmxPersonalityInstallation(personality, runtime != null, runtime?.Version));
            }
            return result;
        }
    }
}
