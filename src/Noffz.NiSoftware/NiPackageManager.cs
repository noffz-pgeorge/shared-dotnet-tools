using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace Noffz.NiSoftware
{
    /// <summary>A package installed by NI Package Manager.</summary>
    /// <param name="Name">Package name, e.g. "ni-rfmx-lte-c-runtime".</param>
    /// <param name="Version">Full package version, e.g. "25.0.1.49170-0+f18".</param>
    /// <param name="Architecture">e.g. "windows_x64".</param>
    /// <param name="Description">Package description; may be empty.</param>
    public sealed record NiPackage(string Name, string Version, string Architecture, string Description);

    /// <summary>
    /// Reads installed NI software from NI Package Manager (<c>nipkg list-installed</c>).
    /// </summary>
    /// <remarks>
    /// This is the authoritative record of what's installed. NI License Manager is not: it also lists
    /// products whose license stub packages are installed without the product itself.
    /// </remarks>
    public static class NiPackageManager
    {
        // Package names are lowercase (e.g. "ni-rfmx-lte-c-runtime"); versions start with a digit.
        private static readonly Regex PackageLine = new Regex(
            @"^(?<name>[a-z0-9][a-z0-9.+_-]*)\s+(?<version>\d\S*)\s+(?<arch>\S+)(?:\s+(?<desc>.*))?$",
            RegexOptions.Compiled);

        /// <summary>Default nipkg.exe location: C:\Program Files\National Instruments\NI Package Manager\nipkg.exe.</summary>
        public static string DefaultNipkgPath { get; } = Path.Combine(
            ProgramFiles64(), "National Instruments", "NI Package Manager", "nipkg.exe");

        /// <summary>True if nipkg.exe exists at the given (or default) path.</summary>
        public static bool IsAvailable(string? nipkgPath = null) => File.Exists(nipkgPath ?? DefaultNipkgPath);

        /// <summary>Runs <c>nipkg list-installed</c> and parses the result.</summary>
        /// <exception cref="FileNotFoundException">nipkg.exe isn't installed at the path.</exception>
        /// <exception cref="InvalidOperationException">nipkg failed or timed out.</exception>
        public static IReadOnlyList<NiPackage> ListInstalled(string? nipkgPath = null, int timeoutMilliseconds = 60000)
        {
            nipkgPath ??= DefaultNipkgPath;
            if (!File.Exists(nipkgPath))
                throw new FileNotFoundException("NI Package Manager (nipkg.exe) not found.", nipkgPath);

            var startInfo = new ProcessStartInfo(nipkgPath, "list-installed")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            using (var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Failed to start nipkg."))
            {
                // Read both streams asynchronously so a full stderr buffer can't block the process.
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();

                if (!process.WaitForExit(timeoutMilliseconds))
                {
                    try { process.Kill(); } catch { /* already exited */ }
                    throw new InvalidOperationException("nipkg list-installed timed out.");
                }

                if (process.ExitCode != 0)
                    throw new InvalidOperationException(
                        $"nipkg list-installed failed with exit code {process.ExitCode}: {stderr.Result.Trim()}");

                return ParseListInstalled(stdout.Result);
            }
        }

        /// <summary>
        /// Parses <c>nipkg list-installed</c> output: one package per line as name, version,
        /// architecture, then free-text description. Other lines (blank, a copied prompt) are ignored.
        /// </summary>
        public static IReadOnlyList<NiPackage> ParseListInstalled(string output)
        {
            var packages = new List<NiPackage>();
            foreach (string rawLine in output.Split('\n'))
            {
                var match = PackageLine.Match(rawLine.TrimEnd('\r'));
                if (!match.Success)
                    continue;

                packages.Add(new NiPackage(
                    match.Groups["name"].Value,
                    match.Groups["version"].Value,
                    match.Groups["arch"].Value,
                    match.Groups["desc"].Value.Trim()));
            }
            return packages;
        }

        // A 32-bit process (e.g. 32-bit TestStand) sees ProgramFiles as "Program Files (x86)";
        // nipkg is always under the 64-bit "Program Files".
        private static string ProgramFiles64()
        {
            string? fromEnvironment = Environment.GetEnvironmentVariable("ProgramW6432");
            return string.IsNullOrEmpty(fromEnvironment)
                ? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
                : fromEnvironment!;
        }
    }
}
