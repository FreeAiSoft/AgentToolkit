using System;
using System.Collections.Generic;

namespace Agent.Models
{
    /// <summary>
    /// UI-free descriptor of a host-provided domain action rendered by the shared
    /// <c>HostActionBar</c>. It carries only data: a stable <see cref="Key"/> that maps to an
    /// <see cref="Agent.Core.Contracts.IChatHostActions"/> handler, display text and the string
    /// name of a <c>MaterialIconKind</c> icon. The view turns it into a rendered button.
    /// </summary>
    public sealed class HostActionDefinition
    {
        /// <summary>
        /// Creates an immutable action descriptor. <paramref name="key"/> and
        /// <paramref name="header"/> must be non-null and non-empty.
        /// </summary>
        /// <param name="key">Stable action key (e.g. <c>"Commit"</c>, <c>"BuildErrors"</c>, <c>"CreateRobot"</c>).</param>
        /// <param name="header">Display text (used for accessibility and as the tooltip fallback).</param>
        /// <param name="toolTip">Optional hover tooltip.</param>
        /// <param name="materialIconKey">Optional <c>MaterialIconKind</c> name for the button icon.</param>
        public HostActionDefinition(
            string key,
            string header,
            string toolTip = null,
            string materialIconKey = null)
        {
            if (string.IsNullOrEmpty(key))
                throw new ArgumentException("Key must not be null or empty.", nameof(key));
            if (string.IsNullOrEmpty(header))
                throw new ArgumentException("Header must not be null or empty.", nameof(header));

            Key = key;
            Header = header;
            ToolTip = toolTip ?? "";
            MaterialIconKey = materialIconKey ?? "";
        }

        /// <summary>Stable action key, unique within an action collection.</summary>
        public string Key { get; }

        /// <summary>Display text of the action.</summary>
        public string Header { get; }

        /// <summary>Hover tooltip.</summary>
        public string ToolTip { get; }

        /// <summary>String name of the <c>MaterialIconKind</c> used for the button icon.</summary>
        public string MaterialIconKey { get; }
    }

    /// <summary>
    /// The host actions owned by the core toolkit contract
    /// (<see cref="Agent.Core.Contracts.IChatHostActions"/>). Hosts register these (or a subset of
    /// them) on the <c>HostActionBar</c>; unknown keys are ignored by the bar.
    /// </summary>
    public static class CoreHostActions
    {
        /// <summary>Key of the commit action (<c>IChatHostActions.OpenCommitControl</c>).</summary>
        public const string CommitKey = "Commit";

        /// <summary>Key of the build-errors action (<c>IChatHostActions.SendBuildErrors</c>).</summary>
        public const string BuildErrorsKey = "BuildErrors";

        /// <summary>Key of the create-robot action (<c>IChatHostActions.OpenCreateRobot</c>).</summary>
        public const string CreateRobotKey = "CreateRobot";

        /// <summary>Opens the commit control.</summary>
        public static HostActionDefinition Commit { get; } =
            new HostActionDefinition(CommitKey, "Commit", "Commit", "SourceCommit");

        /// <summary>Feeds the current build errors into the chat as agent context.</summary>
        public static HostActionDefinition BuildErrors { get; } =
            new HostActionDefinition(BuildErrorsKey, "Send errors", "Send errors to chat", "AlertCircleOutline");

        /// <summary>Opens the create-robot dialog.</summary>
        public static HostActionDefinition CreateRobot { get; } =
            new HostActionDefinition(CreateRobotKey, "Create robot", "Create robot", "RobotOutline");

        /// <summary>All core-owned host actions in display order: Commit, BuildErrors, CreateRobot.</summary>
        public static IReadOnlyList<HostActionDefinition> All { get; } = new[] { Commit, BuildErrors, CreateRobot };
    }
}
