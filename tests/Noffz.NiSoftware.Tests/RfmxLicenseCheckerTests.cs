using Noffz.NiSoftware.Rfmx;

namespace Noffz.NiSoftware.Tests
{
    public class RfmxLicenseCheckerTests
    {
        [Fact]
        public void IsLicenseFailure_RecognizesTheLicenseErrorCode()
        {
            // Reference PXI with Bluetooth deactivated.
            var step = new RfmxCheckStep("commit", false, 777,
                "RFmxException (-686283): NationalInstruments.RFmx.BTMX: -686283: License verification for RFmxBT Failed. Please activate your licenses from the NI License Manager.",
                -686283);

            Assert.True(RfmxLicenseChecker.IsLicenseFailure(step));
        }

        [Fact]
        public void IsLicenseFailure_FallsBackToTheMessage()
        {
            var step = new RfmxCheckStep("commit", false, 1, "License verification for RFmxFoo Failed.", ErrorCode: -1);

            Assert.True(RfmxLicenseChecker.IsLicenseFailure(step));
        }

        [Theory]
        [InlineData(-380440, "No Measurements have been enabled in specified signal or list step instance.")]
        [InlineData(-380016, "Specified operation could not be completed as the calling function is not supported on the Initialized RFmx Session.")]
        public void IsLicenseFailure_OtherErrors_AreNotLicenseFailures(int code, string message)
        {
            Assert.False(RfmxLicenseChecker.IsLicenseFailure(new RfmxCheckStep("commit", false, 1, message, code)));
        }

        [Fact]
        public void Classify_AllStepsSucceeded_IsUsable()
        {
            var steps = new[] { new RfmxCheckStep("create-signal", true, 1), new RfmxCheckStep("commit", true, 1) };

            Assert.Equal(RfmxLicenseStatus.Usable, RfmxLicenseChecker.Classify(steps));
        }

        [Fact]
        public void Classify_LicenseErrorAtCommit_IsNotLicensed()
        {
            var steps = new[] { new RfmxCheckStep("create-signal", true, 1), new RfmxCheckStep("commit", false, 1, "License verification for RFmxBT Failed.", -686283) };

            Assert.Equal(RfmxLicenseStatus.NotLicensed, RfmxLicenseChecker.Classify(steps));
        }

        [Fact]
        public void Classify_NotSupportedOnSession_IsNotSupported()
        {
            // VNA committed on a simulated VST, from the reference PXI.
            var steps = new[] { new RfmxCheckStep("commit", false, 1, "Specified operation could not be completed as the calling function is not supported on the Initialized RFmx Session.", -380016) };

            Assert.Equal(RfmxLicenseStatus.NotSupported, RfmxLicenseChecker.Classify(steps));
        }

        [Fact]
        public void Classify_OtherFailure_IsError()
        {
            var steps = new[] { new RfmxCheckStep("commit", false, 1, "No Measurements have been enabled in specified signal or list step instance.", -380440) };

            Assert.Equal(RfmxLicenseStatus.Error, RfmxLicenseChecker.Classify(steps));
        }

        [Fact]
        public void Classify_NoSteps_IsError()
        {
            Assert.Equal(RfmxLicenseStatus.Error, RfmxLicenseChecker.Classify([]));
        }

        [Fact]
        public void CleanMessage_DropsErrorCodeLinesAndJoinsTheRest()
        {
            string raw = "NationalInstruments.RFmx.BTMX: -686283: License verification for RFmxBT Failed. Please activate your licenses from the NI License Manager.\r\n\r\n\r\nError code: -686283";

            Assert.Equal(
                "NationalInstruments.RFmx.BTMX: -686283: License verification for RFmxBT Failed. Please activate your licenses from the NI License Manager.",
                RfmxLicenseChecker.CleanMessage(raw));
        }

        [Fact]
        public void Check_PersonalityWithoutSupportedCheck_IsNotSupported_WithoutNeedingRfmx()
        {
            // VNA on the reference PXI: a simulated VST can't run it (-380016), and a simulated 5633
            // fails Commit on an empty frequency list (-686760), so its license can't be checked generically.
            var options = new RfmxLicenseCheckOptions
            {
                AssemblyDirectory = Path.Combine(Path.GetTempPath(), $"no-rfmx-{Guid.NewGuid():N}"),
                UseNiPackageManager = false,
            };

            var results = RfmxLicenseChecker.Check([RfmxPersonalities.Lte, RfmxPersonalities.Vna], options);

            Assert.Equal(new[] { "Lte", "Vna" }, results.Select(r => r.Personality.Name)); // requested order kept
            Assert.Equal(RfmxLicenseStatus.NotInstalled, results[0].Status);
            Assert.Equal(RfmxLicenseStatus.NotSupported, results[1].Status);
        }

        [Fact]
        public void IsLicenseFailure_SucceededStep_IsNotAFailure()
        {
            Assert.False(RfmxLicenseChecker.IsLicenseFailure(new RfmxCheckStep("commit", true, 1)));
        }

        [Fact]
        public void Check_MissingAssemblyDirectory_ReportsNotInstalled()
        {
            var options = new RfmxLicenseCheckOptions
            {
                AssemblyDirectory = Path.Combine(Path.GetTempPath(), $"no-rfmx-{Guid.NewGuid():N}"),
                UseNiPackageManager = false,
            };

            var results = RfmxLicenseChecker.Check([RfmxPersonalities.Lte, RfmxPersonalities.NR], options);

            Assert.All(results, r => Assert.Equal(RfmxLicenseStatus.NotInstalled, r.Status));
        }

        [Fact]
        public void GetUsableAndUnusable_SplitTheRequestedPersonalities()
        {
            // Uses the real machine's RFmx if present; on a machine without it, nothing is usable.
            string[] requested = { "LTE", "BLUETOOTH", "VNA" };

            string[] usable = RfmxLicenseChecker.GetUsablePersonalities(requested);
            string[] unusable = RfmxLicenseChecker.GetUnusablePersonalities(requested);

            // Every requested personality lands in exactly one list, as RfmxPersonality.Name.
            Assert.Equal(new[] { "Lte", "Bluetooth", "Vna" }.OrderBy(n => n), usable.Concat(unusable).OrderBy(n => n));
            Assert.Contains("Vna", unusable); // VNA's license can't be checked, so it's never reported usable
        }

        /// <summary>
        /// The .NET 10 experiment: can RFmx's .NET Framework assemblies be used in-process here?
        /// Run on a machine with RFmx. Slow (~15 s), so explicit only.
        /// </summary>
        [Fact(Explicit = true)]
        public void Check_OnThisMachine_InProcessOnDotNet10()
        {
            var results = RfmxLicenseChecker.Check();

            var output = TestContext.Current.TestOutputHelper!;
            foreach (var r in results)
            {
                output.WriteLine($"{r.Personality.Name,-10} {r.Status,-12} {r.AssemblyVersion,-14} {r.Message}");
                foreach (var s in r.Steps.Where(s => !s.Succeeded))
                    output.WriteLine($"{"",-10} {s.Name}: {s.Error}");
            }

            // Usable, NotLicensed, NotInstalled and NotSupported are all real answers; Error means the check itself broke.
            Assert.DoesNotContain(results, r => r.Status == RfmxLicenseStatus.Error);
        }
    }
}
