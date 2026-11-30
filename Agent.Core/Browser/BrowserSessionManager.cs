using System;

namespace Agent.Core.Browser
{
    /// <summary>
    /// Process-wide holder for the default browser controller. A single shared instance keeps
    /// one browser session alive across multiple <c>browser</c> tool calls and registry rebuilds.
    /// </summary>
    internal static class BrowserSessionManager
    {
        private static readonly Lazy<IBrowserController> CurrentLazy =
            new Lazy<IBrowserController>(() => new PlaywrightBrowserController());

        /// <summary>The shared default controller; created lazily on first use.</summary>
        public static IBrowserController Current => CurrentLazy.Value;
    }
}
