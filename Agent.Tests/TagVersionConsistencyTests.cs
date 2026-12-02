using Agent.Versioning;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>§9.2 — the tag must equal <c>v + &lt;Version&gt;</c> from Directory.Build.props.</summary>
    [TestFixture]
    public class TagVersionConsistencyTests
    {
        [Test]
        public void TagMatchesDirectoryBuildProps_IsValid()
        {
            Assert.That(
                TagValidator.Validate("v1.25.0", "1.25.0", latestExistingTag: null),
                Is.EqualTo(TagValidationResult.Valid));
        }

        [Test]
        public void TagMismatch_IsRejected()
        {
            Assert.That(
                TagValidator.Validate("v1.25.0", "1.25.1", latestExistingTag: null),
                Is.EqualTo(TagValidationResult.MismatchWithVersion));
        }

        [Test]
        public void DirectoryBuildPropsVersion_IsParsedCorrectly()
        {
            Assert.That(
                DirectoryBuildPropsVersion.ReadFromText("<Version>1.25.0</Version>"),
                Is.EqualTo("1.25.0"));
        }
    }
}
