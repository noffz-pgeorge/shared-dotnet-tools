#if NET
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

namespace Noffz.NiSoftware.Rfmx
{
    /// <summary>
    /// Lets modern .NET find the .NET Framework assemblies RFmx depends on.
    /// </summary>
    /// <remarks>
    /// RFmx's personality assemblies reference assemblies like NationalInstruments.Common, which NI installs
    /// into the .NET Framework GAC. .NET Framework finds them there automatically; modern .NET never looks
    /// in the GAC. This resolver checks the RFmx assembly folder, then the GAC folders on disk.
    /// Only compiled for modern .NET; on .NET Framework the runtime already does this.
    /// </remarks>
    internal static class FrameworkAssemblyResolver
    {
        private static readonly object Gate = new();
        private static readonly List<string> SearchDirectories = new();
        private static bool _installed;

        private static readonly string[] GacRoots =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Microsoft.NET", "assembly", "GAC_MSIL"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Microsoft.NET", "assembly", "GAC_64"),
        };

        public static void Install(string assemblyDirectory)
        {
            lock (Gate)
            {
                if (!SearchDirectories.Contains(assemblyDirectory, StringComparer.OrdinalIgnoreCase))
                    SearchDirectories.Add(assemblyDirectory);

                if (_installed)
                    return;
                AssemblyLoadContext.Default.Resolving += Resolve;
                _installed = true;
            }
        }

        private static Assembly? Resolve(AssemblyLoadContext context, AssemblyName name)
        {
            if (string.IsNullOrEmpty(name.Name))
                return null;

            string? path = FindInDirectories(name) ?? FindInGac(name);
            return path == null ? null : context.LoadFromAssemblyPath(path);
        }

        private static string? FindInDirectories(AssemblyName name)
        {
            lock (Gate)
            {
                return SearchDirectories
                    .Select(dir => Path.Combine(dir, name.Name + ".dll"))
                    .FirstOrDefault(File.Exists);
            }
        }

        /// <summary>
        /// GAC layout: GAC_MSIL\&lt;name&gt;\v4.0_&lt;version&gt;__&lt;publicKeyToken&gt;\&lt;name&gt;.dll.
        /// Prefers the exact version; otherwise the highest installed one (like a binding redirect).
        /// </summary>
        private static string? FindInGac(AssemblyName name)
        {
            string token = Convert.ToHexString(name.GetPublicKeyToken() ?? Array.Empty<byte>()).ToLowerInvariant();

            foreach (string root in GacRoots)
            {
                string assemblyRoot = Path.Combine(root, name.Name!);
                if (!Directory.Exists(assemblyRoot))
                    continue;

                if (name.Version != null)
                {
                    string exact = Path.Combine(assemblyRoot, $"v4.0_{name.Version}__{token}", name.Name + ".dll");
                    if (File.Exists(exact))
                        return exact;
                }

                string? highest = Directory.GetDirectories(assemblyRoot, $"v4.0_*__{token}")
                    .Select(dir => (Dir: dir, Version: ParseVersion(Path.GetFileName(dir))))
                    .Where(x => x.Version != null)
                    .OrderByDescending(x => x.Version)
                    .Select(x => Path.Combine(x.Dir, name.Name + ".dll"))
                    .FirstOrDefault(File.Exists);
                if (highest != null)
                    return highest;
            }

            return null;
        }

        // "v4.0_19.1.40.49152__dc6ad606294fc298" -> 19.1.40.49152
        private static Version? ParseVersion(string folderName)
        {
            int start = "v4.0_".Length;
            int end = folderName.IndexOf("__", StringComparison.Ordinal);
            return end > start && Version.TryParse(folderName.Substring(start, end - start), out var v) ? v : null;
        }
    }
}
#endif
