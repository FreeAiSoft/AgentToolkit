using Agent.Versioning;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>§9.1 — format rules for the vMAJOR.MINOR.PATCH tag shape.</summary>
    [TestFixture]
    public class VersionValidationTests
    {
        [Test]
        public void ValidTag_IsAccepted()
        {
            Assert.That(TagValidator.IsValidTagFormat("v1.25.0"), Is.True);
        }

        [Test]
        public void TagWithoutVPrefix_IsRejected()
        {
            Assert.That(TagValidator.IsValidTagFormat("1.25.0"), Is.False);
        }

        [Test]
        public void TagWithTwoComponents_IsRejected()
        {
            Assert.That(TagValidator.IsValidTagFormat("v1.25"), Is.False);
        }

        [Test]
        public void TagWithFourComponents_IsRejected()
        {
            Assert.That(TagValidator.IsValidTagFormat("v1.25.0.1"), Is.False);
        }

        [Test]
        public void TagWithLeadingZero_IsRejected()
        {
            Assert.That(TagValidator.IsValidTagFormat("v01.25.0"), Is.False);
        }

        [Test]
        public void TagWithPrerelease_IsRejected()
        {
            Assert.That(TagValidator.IsValidTagFormat("v1.25.0-beta"), Is.False);
        }

        [Test]
        public void TagWithBuildMetadata_IsRejected()
        {
            Assert.That(TagValidator.IsValidTagFormat("v1.25.0+sha"), Is.False);
        }

        [Test]
        public void TagWithNonNumericComponent_IsRejected()
        {
            Assert.That(TagValidator.IsValidTagFormat("v1.x.0"), Is.False);
        }
    }
}
