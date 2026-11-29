using System;
using System.IO;

namespace Agent.Core.Services
{
    /// <summary>
    /// Pure path builder for the core chat transcript logger. The logger writes a single
    /// JSON-lines file named <c>chat.log</c> into a configurable directory. When the configured
    /// directory is empty, the default local app-data folder is used so a host never has to
    /// provide a path for the core logging to work.
    /// </summary>
    public static class ChatLogPaths
    {
        /// <summary>Folder name that holds chat transcripts under the default location.</summary>
        public const string ChatLogFolderName = "chatlogs";

        /// <summary>File name used for the full chat transcript.</summary>
        public const string DefaultFileName = "chat.log";

        /// <summary>
        /// Default directory: <c>%LocalAppData%\AgentChat\[version]\chatlogs</c>. Local app data is
        /// used because a chat transcript is diagnostic/derived state, not roaming user settings.
        /// </summary>
        public static string DefaultDirectory => AppDataPaths.ResolveLocal(ChatLogFolderName);

        /// <summary>
        /// Resolves the effective log directory. Null, empty or whitespace falls back to
        /// <see cref="DefaultDirectory"/>; otherwise the configured value is used unchanged.
        /// </summary>
        public static string ResolveDirectory(string configured)
        {
            return string.IsNullOrWhiteSpace(configured) ? DefaultDirectory : configured;
        }

        /// <summary>Resolves the full chat log file path inside <paramref name="directory"/>.</summary>
        public static string ResolveFile(string directory)
        {
            return Path.Combine(string.IsNullOrWhiteSpace(directory) ? DefaultDirectory : directory, DefaultFileName);
        }

        /// <summary>
        /// File name used for a single conversation's transcript: <c>chat-&lt;id&gt;.log</c>.
        /// An empty/whitespace conversation id falls back to <c>chat-default.log</c>.
        /// </summary>
        public static string ConversationFileName(string conversationId)
        {
            var id = string.IsNullOrWhiteSpace(conversationId) ? "default" : SanitizeFileName(conversationId.Trim());
            return "chat-" + id + ".log";
        }

        /// <summary>Resolves the full chat log file path for a single conversation.</summary>
        public static string ResolveConversationFile(string directory, string conversationId)
        {
            return Path.Combine(
                string.IsNullOrWhiteSpace(directory) ? DefaultDirectory : directory,
                ConversationFileName(conversationId));
        }

        private static string SanitizeFileName(string value)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var chars = value.ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0)
                    chars[i] = '_';
            }
            return new string(chars);
        }
    }
}
