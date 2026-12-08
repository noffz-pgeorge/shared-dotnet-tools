using Noffz.NiSoftware.Rfmx;

namespace Noffz.NiSoftware.Tests
{
    public class RfmxInstallationTests
    {
        private static Dictionary<string, RfmxPersonalityInstallation> FromReference() =>
            RfmxInstallation.FromPackages(NiPackageManager.ParseListInstalled(ReferenceSystem.NipkgOutput))
                .ToDictionary(i => i.Personality.Name);

        [Fact]
        public void CRuntimePresent_IsInstalled_WithItsVersion()
        {
            var lte = FromReference()["Lte"];

            Assert.True(lte.IsInstalled);
            Assert.Equal("25.0.1.49170-0+f18", lte.Version);
        }

        [Fact]
        public void DotnetRuntimeOnly_IsInstalled()
        {
            Assert.True(FromReference()["Wlan"].IsInstalled);
        }

        [Fact]
        public void LicenseStubsOnly_IsNotInstalled()
        {
            // RFmx UWB on the reference PXI: only license packages, which is why NI License Manager listed it.
            var uwb = FromReference()["Uwb"];

            Assert.False(uwb.IsInstalled);
            Assert.Null(uwb.Version);
        }

        [Fact]
        public void BluetoothGenerationAndDtmPackages_DoNotCountAsBluetooth()
        {
            Assert.False(FromReference()["Bluetooth"].IsInstalled);
        }

        [Fact]
        public void ReportsEveryRequestedPersonality()
        {
            var all = RfmxInstallation.FromPackages([]);
            Assert.Equal(RfmxPersonalities.All, all.Select(i => i.Personality));

            var some = RfmxInstallation.FromPackages([], [RfmxPersonalities.Lte, RfmxPersonalities.NR]);
            Assert.Equal(new[] { "Lte", "NR" }, some.Select(i => i.Personality.Name));
        }

        [Fact]
        public void Discover_OnThisMachine_ReportsEveryPersonality()
        {
            Assert.SkipUnless(NiPackageManager.IsAvailable(), "NI Package Manager is not installed.");

            var installations = RfmxInstallation.Discover();

            Assert.Equal(RfmxPersonalities.All.Count, installations.Count);
            var output = TestContext.Current.TestOutputHelper!;
            foreach (var i in installations)
                output.WriteLine($"{i.Personality.Name,-10} {(i.IsInstalled ? "installed" : "-"),-10} {i.Version}");
        }
    }
}
