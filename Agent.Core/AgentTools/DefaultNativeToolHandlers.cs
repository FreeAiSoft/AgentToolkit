using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Agent.Core.Browser;
using Agent.Core.Checkpoints;
using Agent.Core.Services;

namespace Agent.Core.AgentTools
{
    /// <summary>
    /// Default, dependency-backed implementations of every native tool. The handlers read their
    /// configuration (repository root, read roots, skills path, memory-bank root, UI question seam)
    /// from <see cref="NativeToolHostDependencies"/>, so the full catalog works out of the box while
    /// a host can still override any single slot through <see cref="NativeToolHandlers"/>.
    /// </summary>
    public static class DefaultNativeToolHandlers
    {
        public static NativeToolHandlers Create(NativeToolHostDependencies deps)
        {
            deps = deps ?? NativeToolHostDependencies.AutoDetect();
            var handlers = new NativeToolHandlers();

            handlers.ReadFiles = (args, ct) => Task.FromResult(ReadFiles(deps, args));
            handlers.ListFiles = (args, ct) => Task.FromResult(ListFiles(deps, args));
            handlers.GitStatus = (args, ct) => GitStatusAsync(deps, ct);
            handlers.GitDiff = (args, ct) => GitDiffAsync(deps, args, ct);
            handlers.Editor = (args, ct) => Task.FromResult(EditFile(deps, args));
            handlers.RunCommands = (args, ct) => RunCommandsAsync(deps, args, ct);
            handlers.FetchWebContent = (args, ct) => FetchWebContentAsync(deps, args, ct);
            handlers.DownloadFile = (args, ct) => DownloadFileAsync(deps, args, ct);
            handlers.Browser = (args, ct) => BrowserToolHandlers.Browser(deps, args, ct);
            handlers.AskQuestion = (args, ct) => AskQuestionAsync(deps, args, ct);
            handlers.Skills = (args, ct) => Task.FromResult(ReadSkill(deps, args));
            handlers.SubmitAndExit = (args, ct) => Task.FromResult(args?["summary"]?.Value<string>() ?? "");
            // spawn_agent is executed by AgentRunner (which owns the provider/registry/budget); the handler below is only a direct-call fallback.
            handlers.SpawnAgent = (args, ct) => Task.FromResult("spawn_agent is executed by the agent runner (AgentRunner.ExecuteToolAsync).");
            handlers.ReadMemory = (args, ct) => Task.FromResult(ReadMemoryBank(deps, args));
            handlers.UpdateMemory = (args, ct) => Task.FromResult(UpdateMemoryBank(deps, args));

            return handlers;
        }

        private static string ReadFiles(NativeToolHostDependencies deps, JObject args)
        {
            var paths = StringArray(args?["paths"]);
            var startLine = args?["start_line"]?.Value<int>() ?? 0;
            var endLine = args?["end_line"]?.Value<int>() ?? 0;

            deps.Logger?.Info("[read-policy] read_files paths=[" + string.Join(" | ", paths) + "] start_line=" + startLine + " end_line=" + endLine);

            if (paths.Count == 0)
                return "read_files: \"paths\" is missing or empty.";

            var sb = new StringBuilder();
            foreach (var path in paths)
            {
                sb.Append("=== ").Append(path ?? "").AppendLine(" ===");
                sb.AppendLine(ReadFileText(deps, path, startLine, endLine));
            }
            return sb.ToString().TrimEnd();
        }

        private static string ReadFileText(NativeToolHostDependencies deps, string path, int startLine, int endLine)
        {
            var readDecision = IsPathAllowed(deps, "read_files", path);
            if (!readDecision.Allowed)
                return "Access denied by read policy: " + (path ?? "") + " — " + readDecision.Reason;

            try
            {
                if (!File.Exists(path))
                    return "File not found: " + path;

                var lines = File.ReadAllLines(path, Encoding.UTF8);
                if (startLine > 0)
                {
                    var end = endLine >= startLine ? endLine : startLine;
                    var from = Math.Min(startLine, lines.Length);
                    var to = Math.Min(end, lines.Length);
                    if (from > to)
                        return "";
                    return string.Join(Environment.NewLine, lines.Skip(from - 1).Take(to - from + 1));
                }

                return string.Join(Environment.NewLine, lines);
            }
            catch (Exception ex)
            {
                return "Failed to read " + path + ": " + ex.Message;
            }
        }

        private static string ListFiles(NativeToolHostDependencies deps, JObject args)
        {
            var path = args?["path"]?.Value<string>() ?? "";
            var recursive = args?["recursive"]?.Value<bool>() ?? false;

            deps.Logger?.Info("[read-policy] list_files path=" + path + " recursive=" + recursive);

            if (string.IsNullOrWhiteSpace(path))
                return "list_files: \"path\" is required.";
            var listDecision = IsPathAllowed(deps, "list_files", path);
            if (!listDecision.Allowed)
                return "Access denied by read policy: " + path + " — " + listDecision.Reason;
            if (!Directory.Exists(path))
                return "Directory not found: " + path;

            try
            {
                var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
                var entries = Directory.EnumerateFileSystemEntries(path, "*", option)
                    .OrderBy(e => e, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                return entries.Length == 0
                    ? "(empty directory)"
                    : string.Join(Environment.NewLine, entries);
            }
            catch (Exception ex)
            {
                return "Failed to list " + path + ": " + ex.Message;
            }
        }

        private static async Task<string> GitStatusAsync(NativeToolHostDependencies deps, CancellationToken ct)
        {
            var repo = deps.RepositoryRoot;
            if (string.IsNullOrWhiteSpace(repo))
                return "No repository root configured for git_status.";

            var result = await deps.GitRunner.RunAsync(repo, new[] { "status", "--porcelain" }, ct).ConfigureAwait(false);
            return GitRunText(result);
        }

        private static async Task<string> GitDiffAsync(NativeToolHostDependencies deps, JObject args, CancellationToken ct)
        {
            var repo = deps.RepositoryRoot;
            if (string.IsNullOrWhiteSpace(repo))
                return "No repository root configured for git_diff.";

            var gitArgs = new List<string> { "diff" };
            var path = args?["path"]?.Value<string>();
            if (!string.IsNullOrWhiteSpace(path))
            {
                gitArgs.Add("--");
                gitArgs.Add(path);
            }

            var result = await deps.GitRunner.RunAsync(repo, gitArgs, ct).ConfigureAwait(false);
            return GitRunText(result);
        }

        private static string GitRunText(GitResult result)
        {
            if (result == null)
                return "git command returned no result.";
            if (!result.Success)
                return "git failed" +
                    (string.IsNullOrWhiteSpace(result.StdErr) ? "." : ": " + result.StdErr.Trim());
            return string.IsNullOrWhiteSpace(result.StdOut) ? "(no output)" : result.StdOut.TrimEnd();
        }

        private static string EditFile(NativeToolHostDependencies deps, JObject args)
        {
            var path = args?["path"]?.Value<string>() ?? "";
            var newText = args?["new_text"]?.Value<string>() ?? "";
            var oldText = args?["old_text"]?.Value<string>();
            var insertLine = args?["insert_line"]?.Value<int>() ?? 0;

            deps.Logger?.Info("[read-policy] editor path=" + path + " insert_line=" + insertLine + " old_text=" + (oldText == null ? "null" : "set") + " new_text_len=" + newText.Length);

            if (string.IsNullOrWhiteSpace(path))
                return "editor: \"path\" is required.";
            var editorDecision = IsPathAllowed(deps, "editor", path);
            if (!editorDecision.Allowed)
                return "Access denied by write policy: " + path + " — " + editorDecision.Reason;

            try
            {
                if (!deps.FileWriter.FileExists(path))
                {
                    deps.FileWriter.WriteAllText(path, newText);
                    return "Created: " + path;
                }

                var content = deps.FileWriter.ReadAllText(path) ?? "";
                var normalized = content.Replace("\r\n", "\n");

                if (insertLine > 0)
                {
                    var lines = normalized.Split('\n').ToList();
                    if (insertLine > lines.Count + 1)
                        return "editor: insert_line " + insertLine + " is out of range (file has " + lines.Count + " lines).";
                    lines.Insert(insertLine - 1, newText);
                    deps.FileWriter.WriteAllText(path, string.Join("\n", lines));
                    return "Inserted at line " + insertLine + ": " + path;
                }

                if (!string.IsNullOrEmpty(oldText))
                {
                    if (normalized.IndexOf(oldText, StringComparison.Ordinal) < 0)
                        return "editor: old_text not found in " + path + ".";
                    var replaced = normalized.Replace(oldText, newText);
                    deps.FileWriter.WriteAllText(path, replaced);
                    return "Replaced in: " + path;
                }

                deps.FileWriter.WriteAllText(path, newText);
                return "Written: " + path;
            }
            catch (Exception ex)
            {
                return "editor failed: " + ex.Message;
            }
        }

        private static async Task<string> RunCommandsAsync(NativeToolHostDependencies deps, JObject args, CancellationToken ct)
        {
            var commands = StringArray(args?["commands"]);
            if (commands.Count == 0)
                return "run_commands: \"commands\" is missing or empty.";

            var sb = new StringBuilder();
            foreach (var command in commands)
            {
                sb.Append("$ ").AppendLine(command);
                var output = await deps.CommandRunner(command, ct).ConfigureAwait(false);
                sb.AppendLine(output);
            }
            return sb.ToString().TrimEnd();
        }

        private static async Task<string> FetchWebContentAsync(NativeToolHostDependencies deps, JObject args, CancellationToken ct)
        {
            var requests = args?["requests"] as JArray;
            if (requests == null || requests.Count == 0)
                return "fetch_web_content: \"requests\" is missing or empty.";

            var sb = new StringBuilder();
            foreach (var request in requests)
            {
                var url = request?["url"]?.Value<string>() ?? "";
                var prompt = request?["prompt"]?.Value<string>() ?? "";
                sb.Append("=== ").Append(url).AppendLine(" ===");
                if (string.IsNullOrWhiteSpace(url))
                {
                    sb.AppendLine("(empty url)");
                    continue;
                }

                try
                {
                    var text = await deps.WebFetcher(url, ct).ConfigureAwait(false);
                    sb.AppendLine(Truncate(text, 12000));
                }
                catch (Exception ex)
                {
                    sb.AppendLine("fetch failed: " + ex.Message);
                }
            }
            return sb.ToString().TrimEnd();
        }

        private static async Task<string> DownloadFileAsync(NativeToolHostDependencies deps, JObject args, CancellationToken ct)
        {
            var url = args?["url"]?.Value<string>() ?? "";
            var path = args?["path"]?.Value<string>() ?? "";

            deps.Logger?.Info("[read-policy] download_file path=" + path + " url_len=" + url.Length);

            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(path))
                return "download_file: \"url\" and \"path\" are required.";
            var downloadDecision = IsPathAllowed(deps, "download_file", path);
            if (!downloadDecision.Allowed)
                return "Access denied by write policy: " + path + " — " + downloadDecision.Reason;

            try
            {
                var text = await deps.FileDownloader(url, ct).ConfigureAwait(false);
                deps.FileWriter.WriteAllText(path, text ?? "");
                return "Downloaded " + url + " -> " + path + " (" + (text?.Length ?? 0) + " chars).";
            }
            catch (Exception ex)
            {
                return "download_file failed: " + ex.Message;
            }
        }

        private static async Task<string> AskQuestionAsync(NativeToolHostDependencies deps, JObject args, CancellationToken ct)
        {
            if (deps.AskQuestion == null)
                return "ask_question is not wired to a host question prompt; please answer directly.";

            return await deps.AskQuestion(args, ct).ConfigureAwait(false);
        }

        private static string ReadSkill(NativeToolHostDependencies deps, JObject args)
        {
            var command = args?["command"]?.Value<string>() ?? "";
            if (string.IsNullOrWhiteSpace(command))
                return "skills: \"command\" is required.";
            if (string.IsNullOrWhiteSpace(deps.SkillsPath))
                return "skills: no skills directory is configured.";

            var path = Path.Combine(deps.SkillsPath, command, "SKILL.md");
            if (!File.Exists(path))
                return "Skill not found: " + path;

            try
            {
                return File.ReadAllText(path, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                return "Failed to read skill " + path + ": " + ex.Message;
            }
        }

        private static string ReadMemoryBank(NativeToolHostDependencies deps, JObject args)
        {
            var root = deps.EffectiveMemoryBankRoot;
            if (string.IsNullOrWhiteSpace(root))
                return "No memory-bank root configured.";

            var fileName = args?["path"]?.Value<string>() ?? "";
            if (string.IsNullOrWhiteSpace(fileName))
            {
                var all = MemoryBankService.ReadAll(root);
                return string.IsNullOrWhiteSpace(all) ? "(empty memory bank)" : all;
            }

            if (!MemoryBankService.IsAllowed(fileName))
                return "Memory-bank file not allowed: " + fileName;

            var path = Path.Combine(MemoryBankService.DirectoryPath(root), fileName);
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "Memory-bank file not found: " + path;
        }

        private static string UpdateMemoryBank(NativeToolHostDependencies deps, JObject args)
        {
            var root = deps.EffectiveMemoryBankRoot;
            if (string.IsNullOrWhiteSpace(root))
                return "No memory-bank root configured.";

            var fileName = args?["path"]?.Value<string>() ?? "";
            var content = args?["content"]?.Value<string>() ?? "";

            try
            {
                MemoryBankService.WriteFile(root, fileName, content);
                return "Written memory-bank file: " + fileName;
            }
            catch (Exception ex)
            {
                return "update_memory failed: " + ex.Message;
            }
        }

        private static ReadPathPolicy.ReadPathDecision IsPathAllowed(NativeToolHostDependencies deps, string tool, string path)
        {
            var logger = deps.Logger;
            // Note: the native file tools enforce ReadPathPolicy.IsAllowed regardless of AgentMode.
            // The mode-aware ReadPathPolicy.IsReadAllowed is available for callers that hold the mode,
            // but the dependency-backed handlers do not receive it here.
            logger?.Info("[read-policy] " + tool + " path=" + (path ?? "") +
                " roots=[" + FormatRoots(deps.AllowedReadPaths) + "]" +
                " denyServiceDirectories=" + deps.DenyServiceDirectories +
                " denySensitiveFiles=" + deps.DenySensitiveFiles);

            var decision = ReadPathPolicy.Evaluate(path, deps.AllowedReadPaths, logger, deps.DenyServiceDirectories, deps.DenySensitiveFiles);
            logger?.Info("[read-policy] " + tool + " result=" + (decision.Allowed ? "allow" : "deny") + " path=" + path);
            if (!decision.Allowed)
                logger?.Warn("[read-policy] " + tool + " ACCESS-DENIED path=" + path + " reason=" + decision.ReasonCode);
            return decision;
        }

        private static string FormatRoots(IReadOnlyList<string> roots)
        {
            if (roots == null || roots.Count == 0)
                return "";
            return string.Join(" | ", roots);
        }

        private static List<string> StringArray(JToken token)
        {
            var result = new List<string>();
            if (token is JArray array)
            {
                foreach (var item in array)
                {
                    var value = item?.Value<string>();
                    if (!string.IsNullOrWhiteSpace(value))
                        result.Add(value);
                }
            }
            return result;
        }

        private static string Truncate(string text, int max)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= max)
                return text;
            return text.Substring(0, max) + "\n…(truncated)";
        }
    }
}
