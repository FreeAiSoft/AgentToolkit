namespace Agent.Core.AgentTools
{
    /// <summary>
    /// Optional marker for tools that report whether a real host implementation exists. A tool
    /// reporting <c>false</c> is still listed on the Native tools settings tab but is annotated
    /// as unavailable in the current host.
    /// </summary>
    public interface IHasToolAvailability
    {
        /// <summary>False when the tool has no injected handler in this host.</summary>
        bool IsAvailable { get; }
    }
}
