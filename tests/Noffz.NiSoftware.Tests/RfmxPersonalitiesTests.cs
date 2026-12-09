using Noffz.NiSoftware.Rfmx;

namespace Noffz.NiSoftware.Tests
{
    public class RfmxPersonalitiesTests
    {
        [Theory]
        [InlineData("Bluetooth")]
        [InlineData("BLUETOOTH")] // UWT's spelling
        [InlineData("bluetooth")] // package key
        [InlineData("BT")]        // assembly key
        [InlineData(" bt ")]
        public void Find_AcceptsAnyOfAPersonalitysNames(string name)
        {
            Assert.Same(RfmxPersonalities.Bluetooth, RfmxPersonalities.Find(name));
        }

        [Fact]
        public void Find_UnknownName_ThrowsListingKnownNames()
        {
            var ex = Assert.Throws<ArgumentException>(() => RfmxPersonalities.Find("Foo"));
            Assert.Contains("Lte", ex.Message);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Foo")]
        public void TryFind_UnknownOrBlank_ReturnsNull(string? name)
        {
            Assert.Null(RfmxPersonalities.TryFind(name));
        }

        [Fact]
        public void NoNameIsSharedBetweenPersonalities()
        {
            // Find() must be unambiguous: each Name/PackageKey/AssemblyKey belongs to exactly one personality.
            foreach (var p in RfmxPersonalities.All)
            {
                foreach (var name in new[] { p.Name, p.PackageKey, p.AssemblyKey })
                {
                    int owners = RfmxPersonalities.All.Count(q =>
                        new[] { q.Name, q.PackageKey, q.AssemblyKey }.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)));
                    Assert.True(owners == 1, $"'{name}' is used by {owners} personalities.");
                }
            }
        }
    }
}
