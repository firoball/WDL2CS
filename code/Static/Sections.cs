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

        //slots of moved sections are null
        public static IEnumerable<ISection> List { get => s_sections.Where(x => x != null); }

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

            int existing = positions.FindIndex(x => s_sections[x].Type == section.Type);
            if (existing >= 0)
            {
                Console.WriteLine("(W) SECTIONS ignore double definition: " + section.Name + " (" + section.Type + ")");
                //the later definition replaces the earlier one
                if (section.Type == "ACTION")
                {
                    //moved to its own position, as it may rely on definitions preceding it
                    s_sections[positions[existing]] = null;
                    positions.RemoveAt(existing);
                    positions.Add(s_sections.Count);
                    s_sections.Add(section);
                }
                else
                {
                    //stays in place, as references may precede the later definition
                    s_sections[positions[existing]] = section;
                }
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
    }
}
