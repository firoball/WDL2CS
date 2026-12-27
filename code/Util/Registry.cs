using System;
using System.Collections.Generic;
using System.Text;

namespace WDL2CS
{
    static class Registry
    {
        //order defines the precedence of Identify() for names registered with several types
        private static readonly string[] s_types =
        {
            "Model", "Sound", "Music", "Flic", "Bmap", "Ovly", "Font", "Synonym", "String", "Skill", "Palette",
            "Texture", "Wall", "Region", "Thing", "Actor", "Way", "Text", "Overlay", "Panel", "View", "Action"
        };
        private static readonly Dictionary<string, int> s_typeIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        //names per type, case-insensitive
        private static readonly HashSet<string>[] s_names = new HashSet<string>[s_types.Length];
        //type of highest precedence per name, case-sensitive
        private static readonly Dictionary<string, int> s_owner = new Dictionary<string, int>(StringComparer.Ordinal);

        static Registry()
        {
            for (int i = 0; i < s_types.Length; i++)
            {
                s_typeIndex.Add(s_types[i], i);
                s_names[i] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        public static bool Is(string obj, string name)
        {
            return s_typeIndex.TryGetValue(obj, out int type) && s_names[type].Contains(name);
        }

        public static bool Identify(out string obj, string name)
        {
            if (s_owner.TryGetValue(name, out int type))
            {
                obj = s_types[type];
                return true;
            }
            obj = string.Empty;
            return false;
        }

        public static void Register(string type, string name)
        {
            /* Identifiers are registered for later identification as required by Defines and some Instructions
             * The identifier registry does not consider preprocessor directives, this leads to following limits:
             * 
             * - Identifiers created with certain preprocessor directives only are always identified
             * 
             * - Ambiguous identifier name identification (same name could be used for different identifiers in 
             *   different preprocessor directives) will be resolved with first come, first serve.
             *   This can lead to wrong identification results, but this case should be very rare to non-existent
             *   out in the wild.
             */
            if (s_typeIndex.TryGetValue(type, out int index))
            {
                s_names[index].Add(name);
                if (!s_owner.TryGetValue(name, out int owner) || index < owner)
                    s_owner[name] = index;
            }
        }

        public static void Clear()
        {
            foreach (HashSet<string> names in s_names)
                names.Clear();
            s_owner.Clear();
        }
        
    }
}
