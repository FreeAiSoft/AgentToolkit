using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Agent.Core.Models;
using Agent.Models;

namespace Agent.Toolkit.Wpf.Controls
{
    /// <summary>
    /// The agent chat cycle owned by the toolkit (<see cref="ChatHostBase"/> /
    /// <see cref="ChatAgentSession"/>). <see cref="ChatControl"/> depends only on this seam for
    /// sending, cancelling and resuming turns, compacting the transcript, switching conversations
    /// and reading the running state. Host-specific operations (commit control, build errors,
    /// create robot, checkpoint state) live on <see cref="Agent.Core.Contracts.IChatHostActions"/>.
    /// </summary>
    public interface IChatHostSession
    {
        /// <summary>
        /// Sends the given text (and optional attachments) to the agent, then drains the pending
        /// message queue. Called by the chat view when the user sends a message.
        /// </summary>
        Task SendChatAsync(string text, IReadOnlyList<ChatAttachment> attachments);

        /// <summary>
        /// Cancels the currently running agent turn and remembers that it is resumable, so the
        /// chat can offer "Resume task" once the run has stopped.
        /// </summary>
        void CancelAgentRun();

        /// <summary>Resumes the last interrupted agent run.</summary>
        Task ResumeAgentRunAsync();

        /// <summary>Whether an agent turn is currently running (drives the Cancel/Resume status UI).</summary>
        bool IsAgentRunning { get; }

        /// <summary>
        /// Starts a fresh chat conversation. The host cancels any running turn, resets its agent,
        /// checkpoint and workspace-scoping state and resets the model transcript (see
        /// <c>ChatModel.StartNewChat</c>); the chat view switches back to the conversation view.
        /// </summary>
        void StartNewChat();

        /// <summary>
        /// Opens a saved conversation by id. The host cancels any running turn, opens the
        /// conversation in the model, rehydrates checkpoint/diff metadata and restores the
        /// provider transcript; the chat view then switches back to the conversation view.
        /// </summary>
        void OpenConversation(string id);

        /// <summary>
        /// Drops host-side state (resume snapshot, checkpoint baseline, save timer) that belonged
        /// to a conversation that was just closed, deleted or cleared.
        /// </summary>
        void OnConversationRemoved();

        /// <summary>Runs context compaction through the host agent runner and applies the condensed transcript.</summary>
        Task CompactNowAsync();

        /// <summary>Restores a previously saved checkpoint commit through the toolkit-owned checkpoint controller.</summary>
        Task RestoreCheckpointAsync(string commitHash, CancellationToken ct = default);
    }

    /// <summary>
    /// Legacy combined host contract. Superseded by <see cref="IChatHostSession"/> +
    /// <see cref="Agent.Core.Contracts.IChatHostActions"/>: hosts now implement only the actions
    /// and let <see cref="ChatHostBase"/> own the agent cycle. Kept for source compatibility and
    /// will be removed in a future major version.
    /// </summary>
    [Obsolete("Implement IChatHostActions and let ChatHostBase own the agent cycle; use IChatHostSession for the cycle seam.")]
    public interface IChatHost : IChatHostSession
    {
        /// <summary>Opens the commit control (Git + VS document save).</summary>
        void OpenCommitControl();

        /// <summary>Feeds the current VS build/compilation errors into the chat as agent context.</summary>
        void SendBuildErrors();

        /// <summary>Opens the create-robot dialog.</summary>
        void OpenCreateRobot();

        /// <summary>
        /// Legacy hook: rebuilds the agent tools. New hosts rebuild the runtime through
        /// <see cref="ChatHostBase.RebuildRuntime"/> and receive
        /// <see cref="Agent.Core.Contracts.IChatHostActions.OnAgentToolsRebuilt"/>.
        /// </summary>
        void RebuildAgentTools();

        /// <summary>
        /// Legacy hook: <see cref="ChatControl"/> now renders the documentation index itself and no
        /// longer calls this method. Kept on the contract for backwards compatibility.
        /// </summary>
        void ShowDocsIndex();

        /// <summary>
        /// Legacy hook: <see cref="ChatControl"/> now inserts the memory-bank update prompt itself and
        /// no longer calls this method. Kept on the contract for backwards compatibility.
        /// </summary>
        void RequestMemoryUpdate();
    }
}
