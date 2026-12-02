using Agent.Versioning;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>§9.3 — a new tag must be newer than the latest existing tag (no downgrade).</summary>
    [TestFixture]
    public class VersionMonotonicityTests
    {
        [Test]
        public void NewTagGreaterThanLatest_IsAllowed()
        {
            Assert.That(
                TagValidator.Validate("v1.25.1", "1.25.1", "v1.25.0"),
                Is.EqualTo(TagValidationResult.Valid));
        }

        [Test]
        public void SameTagAgain_IsSkipped()
        {
            Assert.That(
                TagValidator.Validate("v1.25.0", "1.25.0", "v1.25.0"),
                Is.EqualTo(TagValidationResult.SkipAlreadyExists));
        }

        [Test]
        public void LowerTag_IsRejected()
        {
            Assert.That(
                TagValidator.Validate("v1.24.0", "1.24.0", "v1.25.0"),
                Is.EqualTo(TagValidationResult.NotNewerThanLatest));
        }

        [Test]
        public void MajorBump_IsAllowed()
        {
            Assert.That(
                TagValidator.Validate("v2.0.0", "2.0.0", "v1.25.0"),
                Is.EqualTo(TagValidationResult.Valid));
        }
    }
}
