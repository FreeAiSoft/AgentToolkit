using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Agent.Core.AgentTools;

namespace Agent.Core.Browser
{
    /// <summary>
    /// Dispatches the single native <c>browser</c> tool to an <see cref="IBrowserController"/>
    /// after validating the <c>action</c> argument and the per-action required arguments.
    /// </summary>
    internal static class BrowserToolHandlers
    {
        public static async Task<string> Browser(NativeToolHostDependencies deps, JObject args, CancellationToken cancellationToken)
        {
            var action = (args?["action"]?.Value<string>() ?? "").Trim().ToLowerInvariant();
            var controller = deps?.Browser;
            if (controller == null)
                return "browser: no browser implementation is configured in this host.";

            switch (action)
            {
                case "open":
                    return await controller.OpenAsync(
                        args?["url"]?.Value<string>() ?? "",
                        args?["headless"]?.Value<bool>() ?? true,
                        args?["browser"]?.Value<string>() ?? "chromium",
                        args?["channel"]?.Value<string>() ?? "",
                        args?["executable_path"]?.Value<string>() ?? "",
                        cancellationToken).ConfigureAwait(false);

                case "navigate":
                {
                    var url = Required(args, "url");
                    if (url == null)
                        return "browser: \"url\" is required for action=navigate.";
                    return await controller.NavigateAsync(url, cancellationToken).ConfigureAwait(false);
                }

                case "click":
                {
                    var selector = Required(args, "selector");
                    if (selector == null)
                        return "browser: \"selector\" is required for action=click.";
                    return await controller.ClickAsync(selector, cancellationToken).ConfigureAwait(false);
                }

                case "type":
                {
                    var selector = Required(args, "selector");
                    if (selector == null)
                        return "browser: \"selector\" is required for action=type.";
                    var text = args?["text"]?.Value<string>() ?? "";
                    if (string.IsNullOrWhiteSpace(text))
                        return "browser: \"text\" is required for action=type.";
                    return await controller.TypeAsync(selector, text, cancellationToken).ConfigureAwait(false);
                }

                case "get_text":
                {
                    var text = await controller.GetTextAsync(args?["selector"]?.Value<string>() ?? "", cancellationToken).ConfigureAwait(false);
                    return Truncate(text, 12000);
                }

                case "close":
                    return await controller.CloseAsync(cancellationToken).ConfigureAwait(false);

                default:
                    return "browser: unknown action \"" + (args?["action"]?.Value<string>() ?? "") +
                           "\". Supported actions: open, navigate, click, type, get_text, close.";
            }
        }

        private static string Required(JObject args, string name)
        {
            var value = args?[name]?.Value<string>();
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        private static string Truncate(string text, int max)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= max)
                return text;
            return text.Substring(0, max) + "\n…(truncated)";
        }
    }
}
