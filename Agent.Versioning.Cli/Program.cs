using System;
using System.IO;
using Agent.Versioning;

namespace Agent.Versioning.Cli
{
    /// <summary>
    /// Thin CLI over <c>Agent.Versioning</c> so CI reuses the exact same validation rules
    /// instead of duplicating them in PowerShell.
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                PrintUsage();
                return 2;
            }

            try
            {
                switch (args[0].ToLowerInvariant())
                {
                    case "version":
                        Console.WriteLine(ReadVersion());
                        return 0;

                    case "tag":
                        Console.WriteLine(TagNameBuilder.BuildTagFromVersion(ReadVersion()));
                        return 0;

                    case "validate":
                        if (args.Length < 2)
                        {
                            PrintUsage();
                            return 2;
                        }

                        return ValidateTag(args[1], args.Length > 2 ? args[2] : null);

                    case "help":
                        PrintUsage();
                        return 0;

                    default:
                        Console.Error.WriteLine("Unknown command: " + args[0]);
                        PrintUsage();
                        return 2;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Error: " + ex.Message);
                return 1;
            }
        }

        private static int ValidateTag(string tag, string latestTag)
        {
            var version = ReadVersion();
            var result = TagValidator.Validate(tag, version, latestTag);

            switch (result)
            {
                case TagValidationResult.Valid:
                    Console.WriteLine("VALID " + tag);
                    return 0;

                case TagValidationResult.SkipAlreadyExists:
                    Console.WriteLine("SKIP " + tag + " (already exists)");
                    return 0;

                case TagValidationResult.InvalidFormat:
                    Console.Error.WriteLine("INVALID_FORMAT " + tag);
                    return 1;

                case TagValidationResult.MismatchWithVersion:
                    Console.Error.WriteLine(
                        "MISMATCH " + tag + " != v" + version +
                        " (Directory.Build.props)");
                    return 1;

                case TagValidationResult.NotNewerThanLatest:
                    Console.Error.WriteLine(
                        "NOT_NEWER " + tag + " <= " + latestTag);
                    return 1;

                default:
                    Console.Error.WriteLine("UNKNOWN_RESULT " + result);
                    return 1;
            }
        }

        private static string ReadVersion()
        {
            var root = FindRepoRoot();
            var propsPath = Path.Combine(root, "Directory.Build.props");
            var version = DirectoryBuildPropsVersion.ReadFromText(File.ReadAllText(propsPath));

            if (string.IsNullOrWhiteSpace(version))
            {
                throw new InvalidOperationException(
                    "Could not read <Version> from " + propsPath + ".");
            }

            return version;
        }

        private static string FindRepoRoot()
        {
            var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException(
                "Could not locate Directory.Build.props from " +
                Directory.GetCurrentDirectory() + ".");
        }

        private static void PrintUsage()
        {
            Console.Error.WriteLine("Usage: Agent.Versioning.Cli <command> [args]");
            Console.Error.WriteLine("Commands:");
            Console.Error.WriteLine("  version                    Print <Version> from Directory.Build.props.");
            Console.Error.WriteLine("  tag                        Print v<Version>.");
            Console.Error.WriteLine("  validate <tag> [<latest>]  Validate tag; exit 0 = valid/skip, 1 = rejected.");
        }
    }
}
