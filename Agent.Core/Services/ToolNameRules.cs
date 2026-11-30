using System;
using System.Collections.Generic;
using System.Text;
using Agent.Core.Models;

namespace Agent.Core.Services
{
    /// <summary>
    /// Shared rules for agent tool names sent to AI providers. OpenAI-compatible and Anthropic
    /// endpoints require function/tool names to match <c>^[a-zA-Z0-9_-]+$</c>: ASCII letters,
    /// digits, hyphen and underscore only. Anything else (including Cyrillic, accents, spaces
    /// and punctuation) is rejected by the provider with an opaque 400 before the request even
    /// reaches the model, so invalid names are detected here with a readable message instead.
    /// </summary>
    internal static class ToolNameRules
    {
        /// <summary>True when the character is allowed in a provider tool name.</summary>
        public static bool IsAllowedChar(char ch)
        {
            return (ch >= 'a' && ch <= 'z') ||
                   (ch >= 'A' && ch <= 'Z') ||
                   (ch >= '0' && ch <= '9') ||
                   ch == '-' ||
                   ch == '_';
        }

        /// <summary>True when the whole name is non-empty and contains only allowed characters.</summary>
        public static bool IsValid(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;

            foreach (var ch in name)
            {
                if (!IsAllowedChar(ch))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Returns a provider-safe name: every disallowed character is replaced with <c>_</c>,
        /// so dotted MCP/host tool names (e.g. <c>xaml.add_activity</c>) and non-ASCII names are
        /// accepted by the provider instead of being rejected with an opaque 400.
        /// </summary>
        public static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "tool";

            var sb = new StringBuilder(name.Length);
            foreach (var ch in name)
                sb.Append(IsAllowedChar(ch) ? ch : '_');

            var sanitized = sb.ToString();
            return sanitized.Length > 0 ? sanitized : "tool";
        }

        /// <summary>
        /// Throws a descriptive <see cref="InvalidOperationException"/> when any tool has an
        /// invalid name, identifying the offending index and name so it can be fixed at the
        /// source (usually an MCP server/tool with non-ASCII characters in its name).
        /// </summary>
        public static void EnsureValidForProvider(IReadOnlyList<ToolDefinition> tools)
        {
            if (tools == null)
                return;

            for (var i = 0; i < tools.Count; i++)
            {
                var name = tools[i]?.Name;
                if (IsValid(name))
                    continue;

                throw new InvalidOperationException(
                    "Invalid tool name at index " + i + ": '" + (name ?? "") + "'. " +
                    "Tool names must contain only ASCII letters (a-z, A-Z), digits (0-9), '-' and '_' " +
                    "(provider pattern ^[a-zA-Z0-9_-]+$). Rename the MCP server/tool or fix the tool registration.");
            }
        }
    }
}
