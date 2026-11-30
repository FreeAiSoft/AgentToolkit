using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright;

namespace Agent.Core.Browser
{
    /// <summary>
    /// Playwright-backed <see cref="IBrowserController"/>. Launches only already-installed
    /// browsers (system channels or an explicit executable path); it never downloads or
    /// installs browsers.
    /// </summary>
    internal sealed class PlaywrightBrowserController : IBrowserController
    {
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private IPlaywright _playwright;
        private IBrowser _browser;
        private IPage _page;

        /// <inheritdoc />
        public async Task<string> OpenAsync(string url, bool headless, string browser, string channel, string executablePath, CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_page == null)
                {
                    _playwright = await Playwright.CreateAsync().ConfigureAwait(false);
                    _browser = await LaunchAsync(_playwright, headless, browser, channel, executablePath).ConfigureAwait(false);
                    _page = await _browser.NewPageAsync().ConfigureAwait(false);
                }

                if (!string.IsNullOrWhiteSpace(url))
                {
                    await _page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded }).ConfigureAwait(false);
                    return "Opened " + url;
                }

                return "Browser is ready" + (_browser?.BrowserType != null ? " (engine " + _browser.BrowserType.Name + ")" : "") + ".";
            }
            catch (Exception ex)
            {
                return "browser open failed: " + ex.Message;
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <inheritdoc />
        public async Task<string> NavigateAsync(string url, CancellationToken cancellationToken)
        {
            if (_page == null)
                return "browser: no open session; run action=open first.";

            try
            {
                await _page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded }).ConfigureAwait(false);
                return "Navigated to " + url;
            }
            catch (Exception ex)
            {
                return "browser navigate failed: " + ex.Message;
            }
        }

        /// <inheritdoc />
        public async Task<string> ClickAsync(string selector, CancellationToken cancellationToken)
        {
            if (_page == null)
                return "browser: no open session; run action=open first.";

            try
            {
                await _page.Locator(selector).ClickAsync().ConfigureAwait(false);
                return "Clicked " + selector;
            }
            catch (Exception ex)
            {
                return "browser click failed: " + ex.Message;
            }
        }

        /// <inheritdoc />
        public async Task<string> TypeAsync(string selector, string text, CancellationToken cancellationToken)
        {
            if (_page == null)
                return "browser: no open session; run action=open first.";

            try
            {
                await _page.Locator(selector).FillAsync(text).ConfigureAwait(false);
                return "Typed into " + selector;
            }
            catch (Exception ex)
            {
                return "browser type failed: " + ex.Message;
            }
        }

        /// <inheritdoc />
        public async Task<string> GetTextAsync(string selector, CancellationToken cancellationToken)
        {
            if (_page == null)
                return "browser: no open session; run action=open first.";

            try
            {
                var target = string.IsNullOrWhiteSpace(selector) ? "body" : selector;
                return await _page.Locator(target).InnerTextAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                return "browser get_text failed: " + ex.Message;
            }
        }

        /// <inheritdoc />
        public async Task<string> CloseAsync(CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_page != null)
                {
                    try { await _page.CloseAsync().ConfigureAwait(false); } catch { /* best effort */ }
                    _page = null;
                }

                if (_browser != null)
                {
                    try { await _browser.CloseAsync().ConfigureAwait(false); } catch { /* best effort */ }
                    _browser = null;
                }

                if (_playwright != null)
                {
                    _playwright.Dispose();
                    _playwright = null;
                }

                return "Browser closed.";
            }
            finally
            {
                _gate.Release();
            }
        }

        private static async Task<IBrowser> LaunchAsync(IPlaywright playwright, bool headless, string browser, string channel, string executablePath)
        {
            // Explicit executable path wins.
            if (!string.IsNullOrWhiteSpace(executablePath))
            {
                var type = BrowserType(playwright, browser);
                try
                {
                    return await type.LaunchAsync(new BrowserTypeLaunchOptions
                    {
                        Headless = headless,
                        ExecutablePath = executablePath
                    }).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    throw new Exception("cannot launch browser at executable_path \"" + executablePath + "\": " + ex.Message, ex);
                }
            }

            // Explicit system channel.
            if (!string.IsNullOrWhiteSpace(channel))
            {
                var type = BrowserTypeForChannel(playwright, channel);
                try
                {
                    return await type.LaunchAsync(new BrowserTypeLaunchOptions
                    {
                        Headless = headless,
                        Channel = channel
                    }).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    throw new Exception("cannot launch system browser channel \"" + channel + "\": " + ex.Message, ex);
                }
            }

            // Default chain: already-installed system browsers chrome → msedge → firefox.
            var errors = new List<string>();
            foreach (var candidate in SystemChannelChain(playwright))
            {
                try
                {
                    return await candidate.BrowserType.LaunchAsync(new BrowserTypeLaunchOptions
                    {
                        Headless = headless,
                        Channel = candidate.Channel
                    }).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    errors.Add(candidate.Channel + ": " + ex.Message);
                }
            }

            throw new Exception(
                "no usable browser found. This tool never downloads or installs browsers. " +
                "Provide an already-installed browser via \"channel\" (chrome | msedge | firefox) or \"executable_path\", " +
                "or install a Playwright-compatible browser yourself. Tried: " + string.Join("; ", errors));
        }

        private static IBrowserType BrowserType(IPlaywright playwright, string browser)
        {
            switch ((browser ?? "").Trim().ToLowerInvariant())
            {
                case "firefox": return playwright.Firefox;
                case "webkit": return playwright.Webkit;
                default: return playwright.Chromium;
            }
        }

        private static IBrowserType BrowserTypeForChannel(IPlaywright playwright, string channel)
        {
            switch ((channel ?? "").Trim().ToLowerInvariant())
            {
                case "firefox": return playwright.Firefox;
                default: return playwright.Chromium;
            }
        }

        private static IEnumerable<(IBrowserType BrowserType, string Channel)> SystemChannelChain(IPlaywright playwright)
        {
            yield return (playwright.Chromium, "chrome");
            yield return (playwright.Chromium, "msedge");
            yield return (playwright.Firefox, "firefox");
        }
    }
}
