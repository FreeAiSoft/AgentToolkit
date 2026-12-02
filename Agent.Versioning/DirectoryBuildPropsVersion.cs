using System;
using System.Text.RegularExpressions;

namespace Agent.Versioning
{
    /// <summary>Reads the canonical release version from <c>Directory.Build.props</c>.</summary>
    public static class DirectoryBuildPropsVersion
    {
        private static readonly Regex VersionElement = new Regex(
            @"<Version\s*>\s*(?<version>[^<\s]+)\s*</Version\s*>",
            RegexOptions.Compiled);

        /// <summary>Parses the <c>&lt;Version&gt;</c> value from the file text, or null when absent.</summary>
        public static string ReadFromText(string propsXml)
        {
            if (propsXml == null)
            {
                throw new ArgumentNullException(nameof(propsXml));
            }

            var match = VersionElement.Match(propsXml);
            return match.Success ? match.Groups["version"].Value : null;
        }
    }
}
