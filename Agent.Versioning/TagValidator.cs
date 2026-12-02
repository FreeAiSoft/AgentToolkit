using System;
using System.Text.RegularExpressions;

namespace Agent.Versioning
{
    /// <summary>Verdict returned by <see cref="TagValidator.Validate"/>.</summary>
    public enum TagValidationResult
    {
        /// <summary>The tag is valid and newer than the latest existing tag.</summary>
        Valid,

        /// <summary>The tag already exists; creation should be skipped idempotently.</summary>
        SkipAlreadyExists,

        /// <summary>The tag does not match the required <c>vMAJOR.MINOR.PATCH</c> shape.</summary>
        InvalidFormat,

        /// <summary>The tag does not equal <c>v + Directory.Build.props.Version</c>.</summary>
        MismatchWithVersion,

        /// <summary>The tag is not newer than the latest existing tag (downgrade).</summary>
        NotNewerThanLatest,
    }

    /// <summary>Validates Git release tags against the rules from the versioning plan.</summary>
    public static class TagValidator
    {
        private static readonly Regex TagPattern = new Regex(
            @"^v(?<major>0|[1-9]\d*)\.(?<minor>0|[1-9]\d*)\.(?<patch>0|[1-9]\d*)$",
            RegexOptions.Compiled);

        /// <summary>
        /// Checks the <c>vMAJOR.MINOR.PATCH</c> shape: three numeric components, no leading
        /// zeros, no prerelease and no build metadata.
        /// </summary>
        public static bool IsValidTagFormat(string tag)
        {
            return tag != null && TagPattern.IsMatch(tag);
        }

        /// <summary>Checks that <paramref name="tag"/> equals <c>v + version</c>.</summary>
        public static bool IsTagMatchingVersion(string tag, string versionFromDirectoryBuildProps)
        {
            if (tag == null || string.IsNullOrWhiteSpace(versionFromDirectoryBuildProps))
            {
                return false;
            }

            try
            {
                return string.Equals(
                    tag,
                    TagNameBuilder.BuildTagFromVersion(versionFromDirectoryBuildProps),
                    StringComparison.Ordinal);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>True when <paramref name="candidateTag"/> is strictly newer than <paramref name="latestTag"/>.</summary>
        public static bool IsTagNewerThan(string candidateTag, string latestTag)
        {
            var candidate = ParseComponents(candidateTag);
            var latest = ParseComponents(latestTag);
            if (candidate == null || latest == null)
            {
                return false;
            }

            for (var i = 0; i < candidate.Length; i++)
            {
                if (candidate[i] > latest[i])
                {
                    return true;
                }
                if (candidate[i] < latest[i])
                {
                    return false;
                }
            }

            return false;
        }

        /// <summary>
        /// Applies all tag rules: format, equality with the version file, and monotonicity
        /// against the latest existing tag.
        /// </summary>
        public static TagValidationResult Validate(
            string tag,
            string versionFromDirectoryBuildProps,
            string latestExistingTag)
        {
            if (!IsValidTagFormat(tag))
            {
                return TagValidationResult.InvalidFormat;
            }

            if (!IsTagMatchingVersion(tag, versionFromDirectoryBuildProps))
            {
                return TagValidationResult.MismatchWithVersion;
            }

            if (!string.IsNullOrWhiteSpace(latestExistingTag))
            {
                if (string.Equals(tag, latestExistingTag, StringComparison.Ordinal))
                {
                    return TagValidationResult.SkipAlreadyExists;
                }

                if (!IsTagNewerThan(tag, latestExistingTag))
                {
                    return TagValidationResult.NotNewerThanLatest;
                }
            }

            return TagValidationResult.Valid;
        }

        private static int[] ParseComponents(string tag)
        {
            var match = TagPattern.Match(tag ?? string.Empty);
            if (!match.Success)
            {
                return null;
            }

            return new[]
            {
                int.Parse(match.Groups["major"].Value),
                int.Parse(match.Groups["minor"].Value),
                int.Parse(match.Groups["patch"].Value),
            };
        }
    }
}
