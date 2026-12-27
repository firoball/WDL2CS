using System;
using System.Collections.Generic;
using System.Linq;

namespace WDL2CS
{
    static class Sections
    {
        private static List<ISection> s_sections = new List<ISection>(10000);
        //positions in s_sections for each section name, in ascending order
        private static Dictionary<string, List<int>> s_index = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        public static List<ISection> List { get => s_sections; }

        public static Node AddSection(Node section)
        {
            if (section is ISection)
                TryAddSection(section as ISection);
            return null;
        }

        public static Node AddDummySection(Node section)
        {
            Console.WriteLine("(W) SECTIONS ignore invalid section: " + section);
            return null;
        }

        public static void Clear()
        {
            s_sections.Clear();
            s_index.Clear();
        }
        
        private static void TryAddSection(ISection section)
        {
            if (!s_index.TryGetValue(section.Name, out List<int> positions))
            {
                positions = new List<int>(1);
                s_index.Add(section.Name, positions);
            }

            if (ContainsType(positions, section.Type))
            {
                //replace the first section of identical name with the new section
                s_sections[positions[0]] = section;
                Console.WriteLine("(W) SECTIONS ignore double definition: " + section.Name + " (" + section.Type + ")");
                return;
            }

            if (positions.Count > 0)
            {
                string collisions = string.Join(", ", positions.Select(x => s_sections[x].Type).Reverse());
                //TODO: resolve ambiguous namings
                Console.WriteLine("(W) SECTIONS ambiguous definition: " + section.Name + " (" + section.Type + ", " + collisions + ")");
            }

            positions.Add(s_sections.Count);
            s_sections.Add(section);
        }

        private static bool ContainsType(List<int> positions, string type)
        {
            foreach (int position in positions)
            {
                if (s_sections[position].Type == type)
                    return true;
            }
            return false;
        }
    }
}
