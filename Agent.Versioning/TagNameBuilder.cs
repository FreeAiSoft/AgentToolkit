using System;
using System.Text.RegularExpressions;

namespace Agent.Versioning
{
    /// <summary>
    /// Builds Git tag names from canonical three-component SemVer versions stored in
    /// <c>Directory.Build.props</c>.
    /// </summary>
    public static class TagNameBuilder
    {
        private static readonly Regex ThreeComponentVersion = new Regex(
            @"^(?<major>0|[1-9]\d*)\.(?<minor>0|[1-9]\d*)\.(?<patch>0|[1-9]\d*)$",
            RegexOptions.Compiled);

        /// <summary>Returns <c>v1.25.0</c> for input <c>1.25.0</c>.</summary>
        public static string BuildTagFromVersion(string version)
        {
            if (string.IsNullOrWhiteSpace(version))
            {
                throw new ArgumentException("Version must not be empty.", nameof(version));
            }

            var trimmed = version.Trim();
            if (!ThreeComponentVersion.IsMatch(trimmed))
            {
                throw new ArgumentException(
                    $"Version '{version}' is not a three-component SemVer.", nameof(version));
            }

            return "v" + trimmed;
        }
    }
}
