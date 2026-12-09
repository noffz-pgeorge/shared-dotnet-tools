namespace Noffz.NiSoftware.Tests
{
    public class NiPackageManagerTests
    {
        [Fact]
        public void ParseListInstalled_ReadsPackageRows_AndSkipsOtherLines()
        {
            var packages = NiPackageManager.ParseListInstalled(ReferenceSystem.NipkgOutput);

            Assert.Equal(10, packages.Count);
            var lte = Assert.Single(packages, p => p.Name == "ni-rfmx-lte-c-runtime");
            Assert.Equal("25.0.1.49170-0+f18", lte.Version);
            Assert.Equal("windows_x64", lte.Architecture);
            Assert.StartsWith("Run-time components", lte.Description);
        }

        [Fact]
        public void ParseListInstalled_SpaceSeparatedColumns_AreAlsoParsed()
        {
            var packages = NiPackageManager.ParseListInstalled(
                "ni-rfmx-nr      25.0.1.49171-0+f19      windows_x64     Extends the capabilities of RFmx NR.\n" +
                "ni-ssp-notifier 20.6.0.49152-0+f0       windows_all     This is an infrastructure package for NI Software.");

            Assert.Equal(new[] { "ni-rfmx-nr", "ni-ssp-notifier" }, packages.Select(p => p.Name));
            Assert.Equal("windows_all", packages[1].Architecture);
        }

        [Fact]
        public void ParseListInstalled_RowWithoutDescription_IsParsed()
        {
            var package = Assert.Single(NiPackageManager.ParseListInstalled("ni-foo 1.2.3-0+f1 windows_x64"));

            Assert.Equal("", package.Description);
        }

        [Fact]
        public void ListInstalled_OnThisMachine_ReturnsNiPackages()
        {
            Assert.SkipUnless(NiPackageManager.IsAvailable(), "NI Package Manager is not installed.");

            var packages = NiPackageManager.ListInstalled();

            Assert.Contains(packages, p => p.Name == "ni-package-manager");
        }
    }
}
