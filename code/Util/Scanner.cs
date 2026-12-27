using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;

namespace WDL2CS
{
    public partial class WDLParser
    {
        //token indices (into tList/rList) which can match at a given ASCII character, built on first use
        private readonly int[][] m_candidates = new int[128][];
        private Dictionary<int, string> m_startChars;

        public bool ScannerOpt(string Input)
        {
            Stopwatch watch = new Stopwatch();
            watch.Start();

            if (Input.Length == 0) return true;
            TokenList = new ArrayList();
            int pos = 0;
            while (true)
            {
                //whitespaces and commas never start a token
                while (pos < Input.Length && IsSeparator(Input[pos]))
                    pos++;

                if (Input.Length <= pos)
                {
                    Console.WriteLine("(I) PARSER scanning finished in " + watch.Elapsed);
                    return true;
                }

                AToken lasttoken = FindTokenOpt(Input, pos);
                if (lasttoken.token == 0) break;
                if (lasttoken.token != t_ignore) TokenList.Add(lasttoken);
                pos += lasttoken.val.Length;
            }
            Console.WriteLine(Input);
            Console.WriteLine();
            Console.WriteLine("No matching token found near: " + Input.Substring(pos));
            return false;
        }

        //longest match wins, the first token in tList wins a tie
        public AToken FindTokenOpt(string Rest, int startpos)
        {
            AToken ret = new AToken();
            int maxlength = 0;
            int best = -1;
            try
            {
                int[] candidates = GetCandidates(Rest[startpos]);
                for (int i = 0; i < candidates.Length; i++)
                {
                    int idx = candidates[i];
                    System.Text.RegularExpressions.Match m = rList[idx].Match(Rest, startpos);
                    if (m.Success && m.Length > maxlength)
                    {
                        maxlength = m.Length;
                        best = idx;
                    }
                }
            }
            catch { }

            if (best >= 0)
            {
                ret.token = tList[best];
                ret.val = Rest.Substring(startpos, maxlength);
            }
            return ret;
        }

        private static bool IsSeparator(char c)
        {
            return char.IsWhiteSpace(c) || c == ',' || c == '\0';
        }

        private int[] GetCandidates(char first)
        {
            bool cacheable = first < m_candidates.Length;
            if (cacheable && m_candidates[first] != null)
                return m_candidates[first];

            if (m_startChars == null)
                m_startChars = CreateStartChars();

            List<int> indices = new List<int>();
            for (int i = 0; i < tList.Count; i++)
            {
                //tokens without an entry are always tried
                if (!m_startChars.TryGetValue(tList[i], out string chars) || chars.IndexOf(first) >= 0)
                    indices.Add(i);
            }

            int[] result = indices.ToArray();
            if (cacheable)
                m_candidates[first] = result;
            return result;
        }

        //possible first characters of each token; must be kept in sync with the regular expressions in rList
        private Dictionary<int, string> CreateStartChars()
        {
            const string digits = "0123456789";
            const string identifier = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz_" + digits;

            return new Dictionary<int, string>
            {
                { t_Char59, ";" },
                { t_Char123, "{" },
                { t_Char125, "}" },
                { t_Char58, ":" },
                { t_Char124Char124, "|" },
                { t_Char38Char38, "&" },
                { t_Char124, "|" },
                { t_Char94, "^" },
                { t_Char38, "&" },
                { t_Char40, "(" },
                { t_Char41, ")" },
                { t_Char33Char61, "!" },
                { t_Char61Char61, "=" },
                { t_Char60, "<" },
                { t_Char60Char61, "<" },
                { t_Char62, ">" },
                { t_Char62Char61, ">" },
                { t_Char43, "+" },
                { t_Char45, "-" },
                { t_Char37, "%" },
                { t_Char42, "*" },
                { t_Char47, "/" },
                { t_Char33, "!" },
                { t_RULE, "R" },
                { t_Char42Char61, "*" },
                { t_Char43Char61, "+" },
                { t_Char45Char61, "-" },
                { t_Char47Char61, "/" },
                { t_Char61, "=" },
                { t_ELSE, "E" },
                { t_IF, "I" },
                { t_WHILE, "W" },
                { t_Char46, "." },
                { t_NULL, "N" },
                { t_asset, "BFMOS" },
                { t_object, "OPRSTVW" },
                { t_function, "AR" },
                { t_math, "ACEILST" },
                { t_list, "ELMP" },
                { t_ambigChar95objectChar95flag, "AT" },
                { t_ambigChar95mathChar95command, "AS" },
                { t_ambigChar95mathChar95skillChar95property, "R" },
                { t_integer, digits },
                { t_fixed, digits + "." },
                { t_identifier, identifier },
                { t_file, "<" },
                { t_string, "\"" },
                { t_ignore, ":#/" },
            };
        }
    }
}
