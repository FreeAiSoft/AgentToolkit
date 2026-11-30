using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Agent.Core.AgentTools;
using Agent.Core.Browser;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the single native <c>browser</c> tool: action dispatch, required-argument
    /// validation and the wiring from <see cref="NativeToolCatalog"/> to an
    /// <see cref="IBrowserController"/>.
    /// </summary>
    [TestFixture]
    public class BrowserToolTests
    {
        private sealed class FakeBrowserController : IBrowserController
        {
            public string OpenArgs { get; private set; }
            public string NavigateUrl { get; private set; }
            public string ClickSelector { get; private set; }
            public string TypeSelector { get; private set; }
            public string TypeText { get; private set; }
            public string GetTextSelector { get; private set; }
            public bool CloseCalled { get; private set; }

            public string OpenResult { get; set; } = "opened";
            public string NavigateResult { get; set; } = "navigated";
            public string ClickResult { get; set; } = "clicked";
            public string TypeResult { get; set; } = "typed";
            public string GetTextResult { get; set; } = "text";
            public string CloseResult { get; set; } = "closed";

            public Task<string> OpenAsync(string url, bool headless, string browser, string channel, string executablePath, CancellationToken cancellationToken)
            {
                OpenArgs = string.Join("|", url, headless.ToString(), browser, channel, executablePath);
                return Task.FromResult(OpenResult);
            }

            public Task<string> NavigateAsync(string url, CancellationToken cancellationToken)
            {
                NavigateUrl = url;
                return Task.FromResult(NavigateResult);
            }

            public Task<string> ClickAsync(string selector, CancellationToken cancellationToken)
            {
                ClickSelector = selector;
                return Task.FromResult(ClickResult);
            }

            public Task<string> TypeAsync(string selector, string text, CancellationToken cancellationToken)
            {
                TypeSelector = selector;
                TypeText = text;
                return Task.FromResult(TypeResult);
            }

            public Task<string> GetTextAsync(string selector, CancellationToken cancellationToken)
            {
                GetTextSelector = selector;
                return Task.FromResult(GetTextResult);
            }

            public Task<string> CloseAsync(CancellationToken cancellationToken)
            {
                CloseCalled = true;
                return Task.FromResult(CloseResult);
            }
        }

        private static async Task<string> Run(FakeBrowserController fake, JObject args)
        {
            var deps = new NativeToolHostDependencies { Browser = fake };
            var registry = NativeToolCatalog.BuildRegistry(dependencies: deps);
            var tool = registry.Find("browser");
            Assert.That(tool, Is.Not.Null, "browser tool must be registered");
            return await tool.ExecuteAsync(args, CancellationToken.None);
        }

        [Test]
        public async Task Browser_Open_ForwardsArguments()
        {
            var fake = new FakeBrowserController();

            var result = await Run(fake, new JObject
            {
                ["action"] = "open",
                ["url"] = "https://example.com",
                ["headless"] = false,
                ["browser"] = "firefox",
                ["channel"] = "firefox",
                ["executable_path"] = "C:\\firefox\\firefox.exe"
            });

            Assert.That(result, Is.EqualTo("opened"));
            Assert.That(fake.OpenArgs, Is.EqualTo("https://example.com|False|firefox|firefox|C:\\firefox\\firefox.exe"));
        }

        [Test]
        public async Task Browser_Navigate_ForwardsUrl()
        {
            var fake = new FakeBrowserController();

            var result = await Run(fake, new JObject { ["action"] = "navigate", ["url"] = "https://example.com" });

            Assert.That(result, Is.EqualTo("navigated"));
            Assert.That(fake.NavigateUrl, Is.EqualTo("https://example.com"));
        }

        [Test]
        public async Task Browser_Navigate_RequiresUrl()
        {
            var result = await Run(new FakeBrowserController(), new JObject { ["action"] = "navigate" });

            Assert.That(result, Does.Contain("\"url\" is required for action=navigate"));
        }

        [Test]
        public async Task Browser_Click_ForwardsSelector()
        {
            var fake = new FakeBrowserController();

            var result = await Run(fake, new JObject { ["action"] = "click", ["selector"] = "#submit" });

            Assert.That(result, Is.EqualTo("clicked"));
            Assert.That(fake.ClickSelector, Is.EqualTo("#submit"));
        }

        [Test]
        public async Task Browser_Click_RequiresSelector()
        {
            var result = await Run(new FakeBrowserController(), new JObject { ["action"] = "click" });

            Assert.That(result, Does.Contain("\"selector\" is required for action=click"));
        }

        [Test]
        public async Task Browser_Type_ForwardsSelectorAndText()
        {
            var fake = new FakeBrowserController();

            var result = await Run(fake, new JObject { ["action"] = "type", ["selector"] = "input", ["text"] = "hello" });

            Assert.That(result, Is.EqualTo("typed"));
            Assert.That(fake.TypeSelector, Is.EqualTo("input"));
            Assert.That(fake.TypeText, Is.EqualTo("hello"));
        }

        [Test]
        public async Task Browser_Type_RequiresText()
        {
            var result = await Run(new FakeBrowserController(), new JObject { ["action"] = "type", ["selector"] = "input" });

            Assert.That(result, Does.Contain("\"text\" is required for action=type"));
        }

        [Test]
        public async Task Browser_GetText_ForwardsSelector()
        {
            var fake = new FakeBrowserController();

            var result = await Run(fake, new JObject { ["action"] = "get_text", ["selector"] = "article" });

            Assert.That(result, Is.EqualTo("text"));
            Assert.That(fake.GetTextSelector, Is.EqualTo("article"));
        }

        [Test]
        public async Task Browser_Close_InvokesController()
        {
            var fake = new FakeBrowserController();

            var result = await Run(fake, new JObject { ["action"] = "close" });

            Assert.That(result, Is.EqualTo("closed"));
            Assert.That(fake.CloseCalled, Is.True);
        }

        [Test]
        public async Task Browser_UnknownAction_ReturnsSupportedActions()
        {
            var result = await Run(new FakeBrowserController(), new JObject { ["action"] = "scroll" });

            Assert.That(result, Does.Contain("unknown action \"scroll\""));
            Assert.That(result, Does.Contain("open, navigate, click, type, get_text, close"));
        }

        [Test]
        public async Task Browser_NullController_ReturnsClearMessage()
        {
            var deps = new NativeToolHostDependencies { Browser = null };
            var registry = NativeToolCatalog.BuildRegistry(dependencies: deps);

            var result = await registry.Find("browser").ExecuteAsync(new JObject { ["action"] = "open" }, CancellationToken.None);

            Assert.That(result, Does.Contain("no browser implementation is configured"));
        }
    }
}
