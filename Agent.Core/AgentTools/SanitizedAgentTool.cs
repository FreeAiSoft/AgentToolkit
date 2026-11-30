using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Agent.Core.Models;

namespace Agent.Core.AgentTools
{
    /// <summary>
    /// Delegating <see cref="IAgentTool"/> that exposes a provider-safe <see cref="Name"/> while
    /// forwarding every other member (including execution) to the wrapped tool. Used by
    /// <see cref="AgentToolRegistry"/> so a host-registered tool with an invalid name
    /// (e.g. a dotted <c>xaml.add_activity</c>) never reaches the provider un-sanitized.
    /// </summary>
    internal sealed class SanitizedAgentTool : IAgentTool, IHasToolCategory, IHasToolAvailability
    {
        private readonly IAgentTool _inner;

        public SanitizedAgentTool(IAgentTool inner, string name)
        {
            _inner = inner;
            Name = name;
        }

        public string Name { get; }

        public string Description => _inner.Description;

        public string ParametersSchema => _inner.ParametersSchema;

        public bool Mutates => _inner.Mutates;

        public AgentPermissions Permission => _inner.Permission;

        public bool CompletesRun => _inner.CompletesRun;

        public string Category => (_inner as IHasToolCategory)?.Category;

        public bool IsAvailable => ToolMetadata.IsAvailable(_inner);

        public Task<string> ExecuteAsync(JObject arguments, CancellationToken cancellationToken)
        {
            return _inner.ExecuteAsync(arguments, cancellationToken);
        }

        public Task<string> GetDisplayResultAsync(JObject arguments, CancellationToken cancellationToken)
        {
            return _inner.GetDisplayResultAsync(arguments, cancellationToken);
        }
    }
}
