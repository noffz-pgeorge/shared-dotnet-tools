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

            Assert.DoesNotContain(results, r => r.Status == RfmxLicenseStatus.Error);
        }
    }
}
