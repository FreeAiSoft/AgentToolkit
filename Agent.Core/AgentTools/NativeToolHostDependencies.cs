using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Agent.Core.Browser;
using Agent.Core.Checkpoints;
using Agent.Core.Contracts;
using Agent.Core.Services;

namespace Agent.Core.AgentTools
{
    /// <summary>
    /// Host dependencies consumed by <see cref="DefaultNativeToolHandlers"/> to implement the
    /// native tools with real behaviour. Every dependency has a safe default, so a host that
    /// supplies none still gets a working tool set scoped to the detected repository root.
    /// </summary>
    public sealed class NativeToolHostDependencies
    {
        /// <summary>Repository/solution root used by git, memory-bank, skills and read-root fallbacks.</summary>
        public string RepositoryRoot { get; set; }

        /// <summary>Read roots enforced by <see cref="Services.ReadPathPolicy"/> for file tools.</summary>
        public IReadOnlyList<string> AllowedReadPaths { get; set; } = Array.Empty<string>();

        /// <summary>Directory containing skills (each skill is a subdirectory with a <c>SKILL.md</c>).</summary>
        public string SkillsPath { get; set; } = "";

        /// <summary>Root of the project memory bank; empty falls back to <see cref="RepositoryRoot"/>.</summary>
        public string MemoryBankRoot { get; set; } = "";

        /// <summary>Deny service/build directories (bin, obj, .git, ...) in path checks.</summary>
        public bool DenyServiceDirectories { get; set; } = true;

        /// <summary>Deny sensitive/secret file names in path checks.</summary>
        public bool DenySensitiveFiles { get; set; } = true;

        /// <summary>Logger for read/write path policy diagnostics; defaults to a no-op.</summary>
        public IAgentLogger Logger { get; set; } = NoOpLogger.Instance;

        /// <summary>File writer used by mutating file tools (editor, download_file).</summary>
        public IFileWriter FileWriter { get; set; } = SystemFileWriter.Instance;

        /// <summary>Git process runner used by git_status/git_diff.</summary>
        public IGitRunner GitRunner { get; set; } = new ProcessGitRunner();

        /// <summary>Fetches a URL and returns its text content.</summary>
        public Func<string, CancellationToken, Task<string>> WebFetcher { get; set; } = FetchTextAsync;

        /// <summary>Fetches a URL and returns the content to persist (download_file).</summary>
        public Func<string, CancellationToken, Task<string>> FileDownloader { get; set; } = FetchTextAsync;

        /// <summary>Browser controller used by the native <c>browser</c> tool; defaults to a shared Playwright-backed session.</summary>
        public IBrowserController Browser { get; set; } = BrowserSessionManager.Current;

        /// <summary>Runs a single non-interactive PowerShell command and returns its output.</summary>
        public Func<string, CancellationToken, Task<string>> CommandRunner { get; set; } = RunPowerShellAsync;

        /// <summary>Host UI seam for ask_question; null falls back to a clear message.</summary>
        public Func<JObject, CancellationToken, Task<string>> AskQuestion { get; set; }

        /// <summary>The memory-bank root, falling back to the repository root when not set.</summary>
        public string EffectiveMemoryBankRoot =>
            string.IsNullOrWhiteSpace(MemoryBankRoot) ? RepositoryRoot : MemoryBankRoot;

        /// <summary>
        /// Builds a best-effort dependency set: repository root is auto-detected from the current
        /// application base directory and becomes the single read root.
        /// </summary>
        public static NativeToolHostDependencies AutoDetect()
        {
            var root = RepositoryRootResolver.Resolve();
            return new NativeToolHostDependencies
            {
                RepositoryRoot = root,
                AllowedReadPaths = string.IsNullOrWhiteSpace(root) ? Array.Empty<string>() : new[] { root }
            };
        }

        private static async Task<string> FetchTextAsync(string url, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(url))
                return "";

            using (var client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(300);
                var response = await client.GetAsync(url, ct).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
        }

        private static async Task<string> RunPowerShellAsync(string command, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(command))
                return "";

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command " + Quote(command),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            try
            {
                using (var process = new Process { StartInfo = psi })
                using (ct.Register(() => { try { process.Kill(); } catch { } }))
                {
                    if (!process.Start())
                        return "Failed to start powershell.exe.";

                    var stdoutTask = process.StandardOutput.ReadToEndAsync();
                    var stderrTask = process.StandardError.ReadToEndAsync();
                    var exitTask = Task.Run(() => process.WaitForExit());
                    await Task.WhenAll(stdoutTask, stderrTask, exitTask).ConfigureAwait(false);

                    var stdout = stdoutTask.Result ?? "";
                    var stderr = stderrTask.Result ?? "";
                    var combined = string.IsNullOrWhiteSpace(stderr) ? stdout : stdout + "\n" + stderr;
                    return combined.TrimEnd();
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return "Command failed: " + ex.Message;
            }
        }

        private static string Quote(string value)
        {
            if (value == null)
                return "\"\"";
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }
}
