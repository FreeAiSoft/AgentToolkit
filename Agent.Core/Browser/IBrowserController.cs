using System.Threading;
using System.Threading.Tasks;

namespace Agent.Core.Browser
{
    /// <summary>
    /// Abstraction over a Playwright-backed browser session used by the native
    /// <c>browser</c> tool. Implementations return plain text so results can be fed
    /// back to the model, and they must never download or install browsers.
    /// </summary>
    public interface IBrowserController
    {
        /// <summary>Creates (or reuses) a browser session and optionally navigates to <paramref name="url"/>.</summary>
        Task<string> OpenAsync(string url, bool headless, string browser, string channel, string executablePath, CancellationToken cancellationToken);

        /// <summary>Navigates the current page to <paramref name="url"/>.</summary>
        Task<string> NavigateAsync(string url, CancellationToken cancellationToken);

        /// <summary>Clicks the element matching <paramref name="selector"/> (CSS, or "xpath=" / "text=" prefix).</summary>
        Task<string> ClickAsync(string selector, CancellationToken cancellationToken);

        /// <summary>Types <paramref name="text"/> into the element matching <paramref name="selector"/>.</summary>
        Task<string> TypeAsync(string selector, string text, CancellationToken cancellationToken);

        /// <summary>Returns the text of the element matching <paramref name="selector"/>, or of the whole page when empty.</summary>
        Task<string> GetTextAsync(string selector, CancellationToken cancellationToken);

        /// <summary>Closes the session and releases all Playwright resources.</summary>
        Task<string> CloseAsync(CancellationToken cancellationToken);
    }
}
