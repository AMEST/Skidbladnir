using System;
using System.Collections.Generic;
using System.IO;

namespace Skidbladnir.Storage.Abstractions
{
    public static class Extensions
    {
        /// <summary>
        ///     Normalizes a storage path and removes path traversal segments so the result stays relative.
        /// </summary>
        public static string EscapePath(this string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;

            var normalizedPath = path.Replace('\\', '/');
            // Remove Windows drive prefix (e.g. "C:") so absolute Windows paths don't bypass the root check.
            if (normalizedPath.Length >= 2 && char.IsLetter(normalizedPath[0]) && normalizedPath[1] == ':')
                normalizedPath = normalizedPath.Substring(2);

            var segments = new Stack<string>();
            foreach (var segment in normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                if (segment == ".")
                    continue;

                if (segment == "..")
                {
                    if (segments.Count > 0)
                        segments.Pop();
                    continue;
                }

                segments.Push(segment);
            }

            var normalized = new List<string>(segments);
            normalized.Reverse();
            return string.Join(Path.DirectorySeparatorChar, normalized);
        }

        public static string StripPath(this string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;

            if (path.StartsWith("\\") || path.StartsWith("/"))
                return path.Substring(1);
            return path;
        }
    }
}
