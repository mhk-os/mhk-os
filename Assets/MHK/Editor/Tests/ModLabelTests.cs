using System.Collections.Generic;
using System.Reflection;
using MHK.Modding;
using NUnit.Framework;

namespace MHK.Tests
{
    public class ModLabelTests
    {
        static Dictionary<string, (ModLabel label, string reason)> Parse(string featured, string flagged) =>
            (Dictionary<string, (ModLabel, string)>)typeof(ModSources)
                .GetMethod("ParseLabels", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { featured, flagged });

        [Test]
        public void WithoutListsTheBuiltInModsAreFeaturedAndNothingIsFlagged()
        {
            var labels = Parse(null, null);

            Assert.AreEqual(ModLabel.Featured, labels["moorhuhn-os/mhk2-mod"].label);
            Assert.IsFalse(labels.ContainsKey("moorhuhn-os/music-asset-pack"));
            CollectionAssert.DoesNotContain(System.Linq.Enumerable.Select(labels.Values, l => l.label), ModLabel.Harmful);
        }

        [Test]
        public void AnEmptyFeaturedListFeaturesNothing() => Assert.IsEmpty(Parse("", ""));

        [Test]
        public void FlaggedLineCarriesLabelAndReason()
        {
            var labels = Parse("", "someone/bad-mod harmful Crashes the game on purpose\nother/rude inappropriate Slurs in a track\n");

            Assert.AreEqual((ModLabel.Harmful, "Crashes the game on purpose"), labels["Someone/Bad-Mod"]);
            Assert.AreEqual((ModLabel.Inappropriate, "Slurs in a track"), labels["other/rude"]);
        }

        [TestCase("a/b")]
        [TestCase("a/b something-new Reason")]
        public void UnknownOrMissingLabelCountsAsHarmful(string line) => Assert.AreEqual(ModLabel.Harmful, Parse("", line)["a/b"].label);

        [Test]
        public void AFlagBeatsFeatured() => Assert.AreEqual(ModLabel.Harmful, Parse("a/b\n", "a/b harmful Reason\n")["a/b"].label);

        [Test]
        public void LinesThatAreNoRepositoryAreIgnored() => Assert.IsEmpty(Parse("\n  \nnot a repository\n", "\n<html>\n"));
    }
}
