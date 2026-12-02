using Agent.Versioning;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>§9.5 — tag names are derived from the three-component version with a v prefix.</summary>
    [TestFixture]
    public class TagNameBuilderTests
    {
        [Test]
        public void BuildTagFromVersion_AddsVPrefix()
        {
            Assert.That(TagNameBuilder.BuildTagFromVersion("1.25.0"), Is.EqualTo("v1.25.0"));
        }

        [Test]
        public void BuildTag_KeepsThreeComponents()
        {
            var tag = TagNameBuilder.BuildTagFromVersion("1.25.0");

            Assert.That(tag, Is.EqualTo("v1.25.0"));
            Assert.That(tag.Split('.').Length, Is.EqualTo(3),
                "The built tag must keep exactly three numeric components (never v1.25.0.0).");
        }
    }
}
