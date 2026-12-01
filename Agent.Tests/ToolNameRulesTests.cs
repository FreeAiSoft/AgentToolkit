using System;
using System.Collections.Generic;
using NUnit.Framework;
using Agent.Core.Models;
using Agent.Core.Services;

namespace Agent.Tests
{
    [TestFixture]
    public class ToolNameRulesTests
    {
        [TestCase('a')]
        [TestCase('Z')]
        [TestCase('0')]
        [TestCase('-')]
        [TestCase('_')]
        public void IsAllowedChar_AcceptsAsciiLettersDigitsHyphenUnderscore(char ch)
        {
            Assert.That(ToolNameRules.IsAllowedChar(ch), Is.True);
        }

        [TestCase('а')]
        [TestCase(' ')]
        [TestCase('.')]
        [TestCase('!')]
        [TestCase('é')]
        public void IsAllowedChar_RejectsOtherCharacters(char ch)
        {
            Assert.That(ToolNameRules.IsAllowedChar(ch), Is.False);
        }

        [Test]
        public void IsValid_RejectsNullOrEmpty()
        {
            Assert.That(ToolNameRules.IsValid(null), Is.False);
            Assert.That(ToolNameRules.IsValid(""), Is.False);
        }

        [Test]
        public void IsValid_AcceptsProviderSafeNames()
        {
            Assert.That(ToolNameRules.IsValid("read_files"), Is.True);
            Assert.That(ToolNameRules.IsValid("xaml-add_activity2"), Is.True);
        }

        [Test]
        public void IsValid_RejectsCyrillicSpacesAndPunctuation()
        {
            Assert.That(ToolNameRules.IsValid("открыть"), Is.False);
            Assert.That(ToolNameRules.IsValid("read files"), Is.False);
            Assert.That(ToolNameRules.IsValid("xaml.add"), Is.False);
        }

        [Test]
        public void Sanitize_ReplacesInvalidCharacters()
        {
            Assert.That(ToolNameRules.Sanitize("xaml.add_activity"), Is.EqualTo("xaml_add_activity"));
            Assert.That(ToolNameRules.Sanitize("имя"), Is.EqualTo("___"));
            Assert.That(ToolNameRules.Sanitize("a b"), Is.EqualTo("a_b"));
        }

        [Test]
        public void Sanitize_NullOrEmpty_ReturnsTool()
        {
            Assert.That(ToolNameRules.Sanitize(null), Is.EqualTo("tool"));
            Assert.That(ToolNameRules.Sanitize(""), Is.EqualTo("tool"));
        }

        [Test]
        public void EnsureValidForProvider_NullOrValid_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => ToolNameRules.EnsureValidForProvider(null));
            Assert.DoesNotThrow(() => ToolNameRules.EnsureValidForProvider(new List<ToolDefinition>
            {
                new ToolDefinition { Name = "read_files" },
                new ToolDefinition { Name = "xaml-add_activity" }
            }));
        }

        [Test]
        public void EnsureValidForProvider_InvalidName_ThrowsWithIndex()
        {
            var tools = new List<ToolDefinition>
            {
                new ToolDefinition { Name = "read_files" },
                new ToolDefinition { Name = "открыть файл" }
            };

            var ex = Assert.Throws<InvalidOperationException>(() => ToolNameRules.EnsureValidForProvider(tools));

            Assert.That(ex.Message, Does.Contain("index 1"));
            Assert.That(ex.Message, Does.Contain("открыть файл"));
        }
    }
}
