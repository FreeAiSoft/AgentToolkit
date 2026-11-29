using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Agent.Core.AgentTools;

namespace Agent.Core.Mcp
{
    /// <summary>
    /// Result of connecting to a set of MCP servers. Successful servers contribute their live
    /// <see cref="McpClient"/> instances plus the agent tools built from them; failures are
    /// collected in <see cref="Errors"/> instead of being thrown, so one broken server never
    /// prevents the remaining servers from connecting.
    /// </summary>
    public sealed class McpConnectResult
    {
        /// <summary>Live clients for every server that connected successfully. The caller owns them.</summary>
        public IReadOnlyList<McpClient> Clients { get; }

        /// <summary>Agent tools built from the connected servers (tool adapters + context tools).</summary>
        public IReadOnlyList<IAgentTool> Tools { get; }

        /// <summary>Human-readable connection errors, one entry per failed server.</summary>
        public IReadOnlyList<string> Errors { get; }

        public McpConnectResult(
            IReadOnlyList<McpClient> clients,
            IReadOnlyList<IAgentTool> tools,
            IReadOnlyList<string> errors)
        {
            Clients = clients ?? new List<McpClient>();
            Tools = tools ?? new List<IAgentTool>();
            Errors = errors ?? new List<string>();
        }
    }

    /// <summary>
    /// Single shared entry point for connecting to MCP servers: parse configuration, pick the
    /// right transport, run the MCP handshake and list tools, then wrap everything as agent
    /// tools. Hosts only supply the <c>mcpServers</c> JSON or a list of
    /// <see cref="McpServerConfig"/>; they no longer duplicate the
    /// <c>parse → connect → adapters</c> pipeline.
    /// </summary>
    public static class McpServerManager
    {
        /// <summary>Parses <c>mcpServers</c> JSON and connects to every enabled server.</summary>
        public static Task<McpConnectResult> ConnectAsync(string mcpServersJson, CancellationToken ct)
        {
            return ConnectAsync(McpServerSettings.Parse(mcpServersJson), ct);
        }

        /// <summary>Connects to every enabled server in <paramref name="configs"/>.</summary>
        public static async Task<McpConnectResult> ConnectAsync(IReadOnlyList<McpServerConfig> configs, CancellationToken ct)
        {
            var clients = new List<McpClient>();
            var tools = new List<IAgentTool>();
            var errors = new List<string>();

            if (configs == null)
                return new McpConnectResult(clients, tools, errors);

            foreach (var config in configs)
            {
                ct.ThrowIfCancellationRequested();

                if (config == null || config.Disabled)
                    continue;

                McpClient client = null;
                try
                {
                    client = await ConnectServerAsync(config, ct).ConfigureAwait(false);
                    var serverTools = await client.ListToolsAsync(ct).ConfigureAwait(false);

                    foreach (var tool in serverTools)
                        tools.Add(new McpToolAdapter(config.Name, tool, client));

                    tools.AddRange(McpContextTools.Create(config.Name, client));
                    clients.Add(client);
                }
                catch (OperationCanceledException)
                {
                    client?.Dispose();
                    throw;
                }
                catch (Exception ex)
                {
                    client?.Dispose();
                    errors.Add(FormatError(config, ex));
                }
            }

            return new McpConnectResult(clients, tools, errors);
        }

        private static async Task<McpClient> ConnectServerAsync(McpServerConfig config, CancellationToken ct)
        {
            var transport = CreateTransport(config);
            var client = new McpClient(transport);
            if (config.TimeoutSeconds > 0)
                client.RequestTimeout = TimeSpan.FromSeconds(config.TimeoutSeconds);

            try
            {
                await client.InitializeAsync(ct).ConfigureAwait(false);
                return client;
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        private static IMcpTransport CreateTransport(McpServerConfig config)
        {
            switch (config.Type)
            {
                case McpTransportType.Sse:
                    return new SseMcpTransport(config.Url);
                case McpTransportType.StreamableHttp:
                    return new StreamableHttpMcpTransport(config.Url);
                default:
                    return new StdioMcpTransport(config);
            }
        }

        private static string FormatError(McpServerConfig config, Exception ex)
        {
            var name = string.IsNullOrWhiteSpace(config.Name) ? "(unnamed)" : config.Name;
            return name + ": " + ex.Message;
        }
    }
}
