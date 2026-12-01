using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Agent.Core.AgentTools;

namespace Agent.Tests
{
    [TestFixture]
    public class DsmlNormalizerTests
    {
        [Test]
        public void LooksLikeMarkup_DetectsToolCallMarkup()
        {
            Assert.That(DsmlNormalizer.LooksLikeMarkup("<invoke name=\"tool_call\"></invoke>"), Is.True);
            Assert.That(DsmlNormalizer.LooksLikeMarkup("<parameter name=\"tool\">x</parameter>"), Is.True);
            Assert.That(DsmlNormalizer.LooksLikeMarkup("<dsml>...</dsml>"), Is.True);
        }

        [Test]
        public void LooksLikeMarkup_RejectsNullOrJson()
        {
            Assert.That(DsmlNormalizer.LooksLikeMarkup(null), Is.False);
            Assert.That(DsmlNormalizer.LooksLikeMarkup(""), Is.False);
            Assert.That(DsmlNormalizer.LooksLikeMarkup("   "), Is.False);
            Assert.That(DsmlNormalizer.LooksLikeMarkup("{\"action\":\"final\",\"text\":\"ok\"}"), Is.False);
        }

        [Test]
        public void Normalize_SingleInvoke_ReturnsToolCallJson()
        {
            var content =
                "<dsml>\n" +
                "<invoke name=\"tool_call\">\n" +
                "<parameter name=\"tool\">read_files</parameter>\n" +
                "<parameter name=\"arguments\">{\"path\":\"a.txt\"}</parameter>\n" +
                "</invoke>\n" +
                "</dsml>";

            var json = DsmlNormalizer.Normalize(content);

            var obj = JObject.Parse(json);
            Assert.That(obj.Value<string>("action"), Is.EqualTo("tool_call"));
            Assert.That(obj.Value<string>("tool"), Is.EqualTo("read_files"));
            Assert.That(obj["arguments"].Value<string>("path"), Is.EqualTo("a.txt"));
        }

        [Test]
        public void Normalize_MultipleInvokes_ReturnsArray()
        {
            var content =
                "<invoke name=\"tool_call\">" +
                "<parameter name=\"tool\">read_files</parameter>" +
                "<parameter name=\"arguments\">{}</parameter>" +
                "</invoke>" +
                "<invoke name=\"tool_call\">" +
                "<parameter name=\"tool\">git_status</parameter>" +
                "<parameter name=\"arguments\">{}</parameter>" +
                "</invoke>";

            var json = DsmlNormalizer.Normalize(content);

            var array = JArray.Parse(json);
            Assert.That(array.Count, Is.EqualTo(2));
            Assert.That(array[0].Value<string>("tool"), Is.EqualTo("read_files"));
            Assert.That(array[1].Value<string>("tool"), Is.EqualTo("git_status"));
        }

        [Test]
        public void Normalize_InvokeWithoutTool_IsSkipped()
        {
            var content =
                "<invoke name=\"tool_call\">" +
                "<parameter name=\"arguments\">{}</parameter>" +
                "</invoke>";

            Assert.That(DsmlNormalizer.Normalize(content), Is.Null);
        }

        [Test]
        public void Normalize_ArgumentsAsString_WrapsInValue()
        {
            var content =
                "<invoke name=\"tool_call\">" +
                "<parameter name=\"tool\">read_files</parameter>" +
                "<parameter name=\"arguments\">hello world</parameter>" +
                "</invoke>";

            var json = DsmlNormalizer.Normalize(content);

            var obj = JObject.Parse(json);
            Assert.That(obj["arguments"].Value<string>("value"), Is.EqualTo("hello world"));
        }

        [Test]
        public void Normalize_NullOrWhitespace_ReturnsNull()
        {
            Assert.That(DsmlNormalizer.Normalize(null), Is.Null);
            Assert.That(DsmlNormalizer.Normalize(""), Is.Null);
            Assert.That(DsmlNormalizer.Normalize("   "), Is.Null);
        }

        [Test]
        public void Normalize_NoRecoverableCall_ReturnsNull()
        {
            Assert.That(DsmlNormalizer.Normalize("<dsml></dsml>"), Is.Null);
        }
    }
}
