using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Noffz.NiSoftware.Rfmx
{
    public enum RfmxLicenseStatus
    {
        /// <summary>A signal was created and committed: installed and licensed.</summary>
        Usable,

        /// <summary>RFmx rejected the license (error -686283 at commit).</summary>
        NotLicensed,

        /// <summary>The personality isn't installed.</summary>
        NotInstalled,

        /// <summary>
        /// The license couldn't be checked: the personality needs instrument-specific setup
        /// (<see cref="RfmxPersonality.LicenseCheckSupported"/> is false), or the simulated instrument
        /// doesn't support it (error -380016).
        /// </summary>
        NotSupported,

        /// <summary>The check failed for another reason; see <see cref="RfmxLicenseCheckResult.Steps"/>.</summary>
        Error,
    }

    /// <summary>One step of a license check, with its timing and any error.</summary>
    public sealed record RfmxCheckStep(string Name, bool Succeeded, long ElapsedMilliseconds, string? Error = null, int? ErrorCode = null);

    /// <summary>Result of checking one personality.</summary>
    /// <param name="Message">One-line explanation suitable for a UI or a TestStand report.</param>
    /// <param name="AssemblyVersion">Version of the personality's .NET assembly, if it was loaded.</param>
    /// <param name="EnabledMeasurement">Measurement enabled for the check, e.g. "RFmxLteMXMeasurementTypes.Acp".</param>
    public sealed record RfmxLicenseCheckResult(
        RfmxPersonality Personality,
        RfmxLicenseStatus Status,
        string Message,
        string? AssemblyVersion,
        string? EnabledMeasurement,
        IReadOnlyList<RfmxCheckStep> Steps)
    {
        public bool IsUsable => Status == RfmxLicenseStatus.Usable;
    }

    public sealed class RfmxLicenseCheckOptions
    {
        /// <summary>
        /// Folder with the RFmx .NET assemblies (NationalInstruments.RFmx.*MX.Fx40.dll);
        /// <see cref="RfmxLicenseChecker.DefaultAssemblyDirectory"/> if null.
        /// </summary>
        public string? AssemblyDirectory { get; set; }

        /// <summary>VST model to simulate, e.g. "5841". Any model the installed RFmx supports works.</summary>
        public string SimulatedModel { get; set; } = "5841";

        /// <summary>
        /// Ask NI Package Manager first and skip personalities that aren't installed (avoids loading RFmx
        /// for nothing). If nipkg isn't available, installation is judged by assembly presence alone.
        /// </summary>
        public bool UseNiPackageManager { get; set; } = true;

        /// <summary>nipkg.exe path; the default install location if null.</summary>
        public string? NipkgPath { get; set; }
    }

    /// <summary>
    /// Checks whether RFmx personalities are usable (installed and licensed) by asking RFmx itself.
    /// </summary>
    /// <remarks>
    /// NI provides no API for license status. For each personality this opens an RFmx session on a
    /// SIMULATED VST (no hardware, so it can't conflict with instruments in use), creates the
    /// personality's signal, enables one measurement, and commits it. An unlicensed personality creates
    /// its signal fine and fails at commit with <see cref="LicenseVerificationFailedErrorCode"/>.
    ///
    /// RFmx is loaded by reflection from the installed assemblies, so this works with whatever RFmx
    /// version a station has, without a compile-time dependency. RFmx's .NET assemblies target
    /// .NET Framework (e.g. TestStand); on modern .NET their GAC dependencies are resolved by
    /// FrameworkAssemblyResolver. Expect ~7 s for RFmx to
    /// start up, then ~1-3 s per personality. Requires a 64-bit process.
    /// </remarks>
    public static class RfmxLicenseChecker
    {
        /// <summary>RFmx error code for "License verification for RFmx&lt;personality&gt; Failed."</summary>
        public const int LicenseVerificationFailedErrorCode = -686283;

        /// <summary>RFmx error code for "the calling function is not supported on the Initialized RFmx Session".</summary>
        public const int NotSupportedOnSessionErrorCode = -380016;

        private const string SimulatedResource = "NoffzRfmxLicenseCheck";
        private const string InstrAssemblyFileName = "NationalInstruments.RFmx.InstrMX.Fx40.dll";

        /// <summary>C:\Program Files (x86)\National Instruments\MeasurementStudioVS2010\DotNET\Assemblies\Current</summary>
        public static string DefaultAssemblyDirectory { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "National Instruments", "MeasurementStudioVS2010", "DotNET", "Assemblies", "Current");

        /// <summary>Checks the given personalities (all known ones if null).</summary>
        public static IReadOnlyList<RfmxLicenseCheckResult> Check(
            IEnumerable<RfmxPersonality>? personalities = null, RfmxLicenseCheckOptions? options = null)
        {
            options ??= new RfmxLicenseCheckOptions();
            var requested = (personalities ?? RfmxPersonalities.All).Distinct().ToList();
            var results = new List<RfmxLicenseCheckResult>();

            HashSet<RfmxPersonality>? installed = FindInstalledWithNipkg(requested, options);

            // Answer what we can without RFmx first: not installed (per nipkg), or no supported check.
            var toCheck = new List<RfmxPersonality>();
            foreach (var personality in requested)
            {
                if (installed != null && !installed.Contains(personality))
                    results.Add(NotInstalled(personality, "Not installed (no runtime package in NI Package Manager)."));
                else if (!personality.LicenseCheckSupported)
                    results.Add(new RfmxLicenseCheckResult(personality, RfmxLicenseStatus.NotSupported,
                        $"License not checked: {personality.Name} needs instrument-specific setup that this check doesn't do.",
                        null, null, Array.Empty<RfmxCheckStep>()));
                else
                    toCheck.Add(personality);
            }

            if (toCheck.Count == 0)
                return InRequestedOrder(results, requested);

            string assemblyDir = options.AssemblyDirectory ?? DefaultAssemblyDirectory;
            string instrPath = Path.Combine(assemblyDir, InstrAssemblyFileName);
            if (!File.Exists(instrPath))
            {
                foreach (var p in toCheck)
                    results.Add(NotInstalled(p, $"RFmx is not installed ({InstrAssemblyFileName} not found in {assemblyDir})."));
                return InRequestedOrder(results, requested);
            }

#if NET
            // Modern .NET doesn't search the GAC, where NI installs RFmx's dependencies (e.g. NationalInstruments.Common).
            FrameworkAssemblyResolver.Install(assemblyDir);
#endif

            Type instrType;
            try
            {
                instrType = Assembly.LoadFrom(instrPath).GetType("NationalInstruments.RFmx.InstrMX.RFmxInstrMX", throwOnError: true)!;
            }
            catch (Exception ex)
            {
                foreach (var p in toCheck)
                    results.Add(new RfmxLicenseCheckResult(p, RfmxLicenseStatus.Error,
                        $"Could not load RFmx: {Describe(ex)}", null, null, Array.Empty<RfmxCheckStep>()));
                return InRequestedOrder(results, requested);
            }

            string sessionOptions = $"Simulate=1, DriverSetup=Model:{options.SimulatedModel}";
            foreach (var personality in toCheck)
            {
                string? assemblyPath = FindPersonalityAssembly(assemblyDir, personality);
                if (assemblyPath == null)
                {
                    results.Add(NotInstalled(personality,
                        $"Not installed (no NationalInstruments.RFmx.{personality.AssemblyKey}MX.Fx*.dll in {assemblyDir})."));
                    continue;
                }

                results.Add(new PersonalityCheck(personality, assemblyPath, instrType, sessionOptions).Run());
            }

            return InRequestedOrder(results, requested);
        }

        private static IReadOnlyList<RfmxLicenseCheckResult> InRequestedOrder(
            List<RfmxLicenseCheckResult> results, List<RfmxPersonality> requested) =>
            results.OrderBy(r => requested.IndexOf(r.Personality)).ToList();

        /// <summary>Checks one personality.</summary>
        public static RfmxLicenseCheckResult Check(RfmxPersonality personality, RfmxLicenseCheckOptions? options = null) =>
            Check(new[] { personality }, options)[0];

        // ---- Simple entry points, e.g. for TestStand steps ----

        /// <summary>True if the personality (e.g. "LTE", "Bluetooth", "BT") is installed and licensed.</summary>
        public static bool IsUsable(string personality) =>
            Check(RfmxPersonalities.Find(personality)).IsUsable;

        /// <summary>
        /// Returns the names of the given personalities that are usable (installed and licensed), in the
        /// order given, e.g. { "LTE", "UWB", "BLUETOOTH" } -> { "Lte", "Bluetooth" } when UWB isn't installed.
        /// Names in the result are <see cref="RfmxPersonality.Name"/>.
        /// </summary>
        public static string[] GetUsablePersonalities(string[] personalities) =>
            Check(personalities.Select(RfmxPersonalities.Find))
                .Where(r => r.IsUsable)
                .Select(r => r.Personality.Name)
                .ToArray();

        /// <summary>Returns the names of the given personalities that are not usable (empty if all are).</summary>
        public static string[] GetUnusablePersonalities(string[] personalities) =>
            Check(personalities.Select(RfmxPersonalities.Find))
                .Where(r => !r.IsUsable)
                .Select(r => r.Personality.Name)
                .ToArray();

        /// <summary>One line per personality, e.g. "Bluetooth: NotLicensed - Not licensed: activate it in NI License Manager."</summary>
        public static string[] GetStatusMessages(string[] personalities) =>
            Check(personalities.Select(RfmxPersonalities.Find))
                .Select(r => $"{r.Personality.Name}: {r.Status} - {r.Message}")
                .ToArray();

        // ---- Implementation ----

        private static HashSet<RfmxPersonality>? FindInstalledWithNipkg(List<RfmxPersonality> requested, RfmxLicenseCheckOptions options)
        {
            if (!options.UseNiPackageManager || !NiPackageManager.IsAvailable(options.NipkgPath))
                return null;

            try
            {
                return new HashSet<RfmxPersonality>(
                    RfmxInstallation.Discover(requested, options.NipkgPath).Where(i => i.IsInstalled).Select(i => i.Personality));
            }
            catch
            {
                return null; // fall back to assembly presence
            }
        }

        private static string? FindPersonalityAssembly(string assemblyDir, RfmxPersonality personality)
        {
            // Exact name match, preferring the highest .NET Framework flavor if several exist (Fx40, Fx45...).
            var exact = new Regex($@"^NationalInstruments\.RFmx\.{Regex.Escape(personality.AssemblyKey)}MX\.Fx(?<fx>\d+)\.dll$", RegexOptions.IgnoreCase);
            return Directory.GetFiles(assemblyDir, $"NationalInstruments.RFmx.{personality.AssemblyKey}MX.Fx*.dll")
                .Select(f => (File: f, Match: exact.Match(Path.GetFileName(f))))
                .Where(x => x.Match.Success)
                .OrderByDescending(x => int.Parse(x.Match.Groups["fx"].Value))
                .Select(x => x.File)
                .FirstOrDefault();
        }

        private static RfmxLicenseCheckResult NotInstalled(RfmxPersonality personality, string message) =>
            new RfmxLicenseCheckResult(personality, RfmxLicenseStatus.NotInstalled, message, null, null, Array.Empty<RfmxCheckStep>());

        internal static Exception Unwrap(Exception ex)
        {
            while (ex is TargetInvocationException tie && tie.InnerException != null)
                ex = tie.InnerException;
            return ex;
        }

        /// <summary>RFmxException exposes ErrorCode; read it by reflection to stay version-independent.</summary>
        internal static int? ErrorCodeOf(Exception ex)
        {
            ex = Unwrap(ex);
            object? value = ex.GetType().GetProperty("ErrorCode")?.GetValue(ex, null);
            return value is int code ? code : (int?)null;
        }

        internal static string Describe(Exception ex)
        {
            ex = Unwrap(ex);
            int? code = ErrorCodeOf(ex);
            string message = CleanMessage(ex.Message);
            return code is null ? $"{ex.GetType().Name}: {message}" : $"{ex.GetType().Name} ({code}): {message}";
        }

        /// <summary>
        /// RFmx messages end with "Error code: -686283" (plus blank lines); the code is reported
        /// separately, so drop those lines and join the rest into one line.
        /// </summary>
        internal static string CleanMessage(string message) =>
            string.Join(" ", message
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim())
                .Where(line => line.Length > 0 && !line.StartsWith("Error code:", StringComparison.OrdinalIgnoreCase)));

        /// <summary>Classifies a personality's check from its steps.</summary>
        internal static RfmxLicenseStatus Classify(IReadOnlyList<RfmxCheckStep> steps)
        {
            if (steps.Count > 0 && steps.All(s => s.Succeeded))
                return RfmxLicenseStatus.Usable;
            if (steps.Any(IsLicenseFailure))
                return RfmxLicenseStatus.NotLicensed;
            if (steps.Any(s => !s.Succeeded && s.ErrorCode == NotSupportedOnSessionErrorCode))
                return RfmxLicenseStatus.NotSupported;
            return RfmxLicenseStatus.Error;
        }

        internal static bool IsLicenseFailure(RfmxCheckStep step) =>
            !step.Succeeded
            && (step.ErrorCode == LicenseVerificationFailedErrorCode
                || (step.Error ?? "").IndexOf("License verification", StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>The steps for one personality: session → signal → measurement → commit.</summary>
        private sealed class PersonalityCheck
        {
            private readonly RfmxPersonality _personality;
            private readonly string _assemblyPath;
            private readonly Type _instrType;
            private readonly string _sessionOptions;
            private readonly List<RfmxCheckStep> _steps = new List<RfmxCheckStep>();
            private string? _assemblyVersion;
            private string? _enabledMeasurement;

            public PersonalityCheck(RfmxPersonality personality, string assemblyPath, Type instrType, string sessionOptions)
            {
                _personality = personality;
                _assemblyPath = assemblyPath;
                _instrType = instrType;
                _sessionOptions = sessionOptions;
            }

            public RfmxLicenseCheckResult Run()
            {
                object? session = null;
                try
                {
                    var assembly = Step("load-assembly", () => Assembly.LoadFrom(_assemblyPath));
                    if (assembly == null)
                        return Result();
                    _assemblyVersion = assembly.GetName().Version?.ToString();

                    // The personality's extension method, e.g. GetLteSignalConfiguration(RFmxInstrMX),
                    // found by pattern so naming differences between personalities don't matter.
                    MethodInfo? getter = ExportedTypes(assembly)
                        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                        .FirstOrDefault(m => m.Name.StartsWith("Get", StringComparison.Ordinal)
                                          && m.Name.EndsWith("SignalConfiguration", StringComparison.Ordinal)
                                          && m.GetParameters().Length == 1
                                          && m.GetParameters()[0].ParameterType == _instrType);
                    if (getter == null)
                    {
                        _steps.Add(new RfmxCheckStep("find-signal-getter", false, 0, "No public static Get*SignalConfiguration(RFmxInstrMX) method found."));
                        return Result();
                    }

                    // One simulated session per personality, so a failure in one can't affect the next.
                    session = Step("open-simulated-session", () => Activator.CreateInstance(_instrType, SimulatedResource, _sessionOptions));
                    if (session == null)
                        return Result();

                    object? signal = Step("create-signal", () => getter.Invoke(null, new[] { session }));
                    if (signal == null)
                        return Result();

                    // Commit fails with -380440 unless at least one measurement is enabled.
                    if (Step("enable-measurement", () => EnableFirstMeasurement(signal)) == null)
                        return Result();

                    // Licensing is verified here: an unlicensed personality fails with -686283.
                    Step("commit", () => InvokeStringMethod(signal, "Commit", ""));
                    return Result();
                }
                finally
                {
                    if (session != null)
                    {
                        try { InvokeStringMethod(session, "Close"); } catch { /* best effort */ }
                    }
                }
            }

            private RfmxLicenseCheckResult Result()
            {
                RfmxLicenseStatus status = Classify(_steps);
                var failed = _steps.FirstOrDefault(s => !s.Succeeded);
                string message = status switch
                {
                    RfmxLicenseStatus.Usable => "Installed and licensed.",
                    RfmxLicenseStatus.NotLicensed => "Not licensed: activate it in NI License Manager.",
                    RfmxLicenseStatus.NotSupported =>
                        $"License not checked: the simulated instrument ({_sessionOptions}) doesn't support this personality.",
                    _ => failed == null ? "Check did not complete." : $"{failed.Name} failed: {failed.Error}",
                };

                return new RfmxLicenseCheckResult(_personality, status, message, _assemblyVersion, _enabledMeasurement, _steps.ToArray());
            }

            /// <summary>Runs one step, records timing and outcome, and returns its value (null on failure).</summary>
            private T? Step<T>(string name, Func<T?> action) where T : class
            {
                var stopwatch = Stopwatch.StartNew();
                try
                {
                    T? value = action();
                    _steps.Add(new RfmxCheckStep(name, true, stopwatch.ElapsedMilliseconds));
                    return value;
                }
                catch (Exception ex)
                {
                    _steps.Add(new RfmxCheckStep(name, false, stopwatch.ElapsedMilliseconds, Describe(ex), ErrorCodeOf(ex)));
                    return null;
                }
            }

            /// <summary>
            /// Calls SelectMeasurements(string selector, TMeasurementTypes measurements, bool enableAllTraces)
            /// with the lowest non-zero measurement type (e.g. LTE Acp, Bluetooth Txp).
            /// </summary>
            private object EnableFirstMeasurement(object signal)
            {
                MethodInfo method = signal.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m =>
                    {
                        var ps = m.GetParameters();
                        return m.Name == "SelectMeasurements"
                            && ps.Length == 3
                            && ps[0].ParameterType == typeof(string)
                            && ps[1].ParameterType.IsEnum
                            && ps[2].ParameterType == typeof(bool);
                    })
                    ?? throw new MissingMethodException(signal.GetType().Name, "SelectMeasurements(string, enum, bool)");

                Type measurementType = method.GetParameters()[1].ParameterType;
                object measurement = Enum.GetValues(measurementType).Cast<object>()
                    .Where(v => Convert.ToInt64(v) != 0)
                    .OrderBy(v => Convert.ToInt64(v))
                    .FirstOrDefault()
                    ?? throw new InvalidOperationException($"{measurementType.Name} has no non-zero measurement types.");

                method.Invoke(signal, new object[] { "", measurement, true });
                _enabledMeasurement = $"{measurementType.Name}.{measurement}";
                return measurement;
            }

            /// <summary>Invokes a public instance method whose parameters are all strings, e.g. Commit(string).</summary>
            private static object InvokeStringMethod(object target, string name, params string[] args)
            {
                MethodInfo method = target.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m => m.Name == name
                                      && m.GetParameters().Length == args.Length
                                      && m.GetParameters().All(p => p.ParameterType == typeof(string)))
                    ?? throw new MissingMethodException(target.GetType().Name, name);

                method.Invoke(target, args);
                return name; // non-null marker for Step()
            }

            private static IEnumerable<Type> ExportedTypes(Assembly assembly)
            {
                try { return assembly.GetExportedTypes(); }
                catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t != null).Cast<Type>(); }
            }
        }
    }
}
