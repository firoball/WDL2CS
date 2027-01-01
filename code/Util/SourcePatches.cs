using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WDL2CS
{
    /// <summary>Textual corrections of script errors which the original engine accepts, but the scanner
    /// cannot process. Applied to each source file before preprocessing.</summary>
    static class SourcePatches
    {
        private class Patch
        {
            private readonly string m_description;
            private readonly Regex m_regex;
            private readonly MatchEvaluator m_replace;

            public Patch(string description, string pattern, MatchEvaluator replace)
            {
                m_description = description;
                m_regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);
                m_replace = replace;
            }

            public string Apply(string source)
            {
                return m_regex.Replace(source, match =>
                {
                    string result = m_replace(match);
                    Console.WriteLine("(W) PREPROCESSOR " + m_description + ": " + result.Trim());
                    return result;
                });
            }
        }

        private static readonly List<Patch> s_patches = new List<Patch>
        {
            //SAVEDIR c:\\dir; -> SAVEDIR "c:\\dir";
            //a trailing backslash is removed, as it would escape the closing quotation mark
            new Patch("added missing quotes",
                @"(?<=(?:^|;)[ \t]*)(?<command>(?:SAVEDIR|PATH)[ \t]+)(?<path>[^""<;\s][^"";\r\n]*?[\\/:][^"";\r\n]*?|[\\/][^"";\r\n]*?)[ \t]*;",
                m => m.Groups["command"].Value + "\"" + m.Groups["path"].Value.TrimEnd('\\') + "\";")
        };

        public static string Apply(string source)
        {
            foreach (Patch patch in s_patches)
                source = patch.Apply(source);

            return source;
        }
    }
}
