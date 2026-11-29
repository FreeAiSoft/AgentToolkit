using System;
using Agent.Core.Checkpoints;
using Agent.Core.Contracts;
using Agent.Core.Services;
using Agent.Models;

namespace Agent.Toolkit.Wpf.Controls
{
    /// <summary>
    /// Drop-in <see cref="IChatHostSession"/> for standalone/smoke hosts. It wires the shared
    /// <see cref="ChatHostBase"/>/<see cref="ChatAgentSession"/> loop to a
    /// <see cref="StubRuntimeProvider"/> and no-op host actions, so a host can run the full chat UI
    /// without implementing any DTE/Git/Roslyn/robot seams.
    /// </summary>
    public class StandaloneChatHost : ChatHostBase
    {
        private readonly IChatHostActions _hostActions;

        /// <summary>
        /// Creates the standalone host. When <paramref name="checkpointIntegration"/> is supplied,
        /// the session owns automatic checkpoint snapshots after mutating tools.
        /// </summary>
        public StandaloneChatHost(
            ChatModel model,
            IAgentLogger logger = null,
            IChatHostActions hostActions = null,
            IAgentRuntimeProvider runtimeProvider = null,
            ICheckpointHostIntegration checkpointIntegration = null,
            Func<bool> checkpointsEnabled = null)
            : base(model, runtimeProvider ?? new StubRuntimeProvider(), logger, checkpointIntegration, checkpointsEnabled)
        {
            _hostActions = hostActions ?? NullHostActions.Instance;
        }

        protected override IChatHostActions HostActions => _hostActions;
    }
}
