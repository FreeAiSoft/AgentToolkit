using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Agent.Core.Services
{
    /// <summary>
    /// Resolves and reads the shipped user documentation (markdown files) that the
    /// Help chat mode loads into the context pipeline.
    /// </summary>
    public static class HelpDocumentation
    {
        /// <summary>Folder name that holds the user documentation next to the assemblies.</summary>
        public const string DocsFolderName = "Docs";

        /// <summary>
        /// Returns the deployed documentation directory. Candidates, in order:
        /// 1) next to this (Core) assembly, 2) next to the entry assembly,
        /// 3) %AppData%\AgentChat\&lt;version&gt;\Docs. Returns the first existing folder;
        /// otherwise the Core-adjacent path (best-effort default).
        /// </summary>
        public static string ResolveDocsDirectory()
        {
            var coreDir = Path.GetDirectoryName(typeof(HelpDocumentation).Assembly.Location);
            var candidates = new[]
            {
                CombineDir(coreDir),
                CombineDir(EntryAssemblyDir()),
                AppDataPaths.Resolve(DocsFolderName)
            };

            foreach (var candidate in candidates)
            {
                if (!string.IsNullOrWhiteSpace(candidate) && Directory.Exists(candidate))
                    return candidate;
            }

            return string.IsNullOrWhiteSpace(candidates[0]) ? candidates[2] : candidates[0];
        }

        /// <summary>
        /// Returns the concatenated content of every markdown documentation file in the
        /// docs directory, each prefixed with its file name. Returns "" when the directory
        /// is absent or empty.
        /// </summary>
        public static string ReadAll()
        {
            var dir = ResolveDocsDirectory();
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                return "";

            var files = new List<string>(Directory.GetFiles(dir, "*.md", SearchOption.AllDirectories));
            files.Sort(StringComparer.OrdinalIgnoreCase);

            var sb = new StringBuilder();
            foreach (var file in files)
            {
                try
                {
                    var relative = file;
                    if (file.StartsWith(dir, StringComparison.OrdinalIgnoreCase))
                        relative = file.Substring(dir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                    sb.Append("# ").Append(relative).AppendLine();
                    sb.AppendLine(File.ReadAllText(file, Encoding.UTF8).Trim());
                    sb.AppendLine();
                }
                catch
                {
                    // ignore unreadable files
                }
            }

            return sb.ToString().Trim();
        }

        /// <summary>
        /// Returns the individual markdown documentation files as a sorted list of entries
        /// (relative file name, display title derived from the first heading, and raw content).
        /// Returns an empty list when the docs directory is absent.
        /// </summary>
        public static IReadOnlyList<HelpDocumentEntry> ReadEntries()
        {
            var dir = ResolveDocsDirectory();
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                return new List<HelpDocumentEntry>();

            var files = new List<string>(Directory.GetFiles(dir, "*.md", SearchOption.AllDirectories));
            files.Sort(StringComparer.OrdinalIgnoreCase);

            var entries = new List<HelpDocumentEntry>();
            foreach (var file in files)
            {
                try
                {
                    var relative = file;
                    if (file.StartsWith(dir, StringComparison.OrdinalIgnoreCase))
                        relative = file.Substring(dir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                    var content = File.ReadAllText(file, Encoding.UTF8).Trim();
                    entries.Add(new HelpDocumentEntry
                    {
                        FileName = relative.Replace('\\', '/'),
                        Title = ExtractTitle(content, relative),
                        Content = content
                    });
                }
                catch
                {
                    // ignore unreadable files
                }
            }

            return entries;
        }

        private static string ExtractTitle(string content, string fileName)
        {
            if (!string.IsNullOrWhiteSpace(content))
            {
                using (var reader = new StringReader(content))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var trimmed = line.TrimStart();
                        if (trimmed.StartsWith("# ", StringComparison.Ordinal))
                        {
                            var title = trimmed.Substring(2).Trim();
                            if (!string.IsNullOrWhiteSpace(title))
                                return title;
                        }
                    }
                }
            }

            return Path.GetFileNameWithoutExtension(fileName);
        }

        private static string CombineDir(string baseDir)
        {
            return string.IsNullOrWhiteSpace(baseDir) ? "" : Path.Combine(baseDir, DocsFolderName);
        }

        private static string EntryAssemblyDir()
        {
            try
            {
                var entry = Assembly.GetEntryAssembly();
                if (entry == null) return "";
                return Path.GetDirectoryName(entry.Location);
            }
            catch
            {
                return "";
            }
        }
    }

    /// <summary>
    /// A single documentation file returned by <see cref="HelpDocumentation.ReadEntries"/>.
    /// </summary>
    public sealed class HelpDocumentEntry
    {
        /// <summary>Relative file name inside the Docs folder (uses '/' separators).</summary>
        public string FileName { get; set; }

        /// <summary>Display title: the first level-1 heading, or the file name when absent.</summary>
        public string Title { get; set; }

        /// <summary>Raw markdown content of the document (trimmed).</summary>
        public string Content { get; set; }
    }
}
