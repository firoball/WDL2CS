using System;
using System.Collections.Generic;

namespace WDL2CS
{
    static class Globals
    {
        static List<Node> s_eventPars = new List<Node>();
        static List<Global> s_directives = new List<Global>();

        /// <summary>BIND and PATH statements in order of appearance.</summary>
        public static IReadOnlyList<Global> Directives { get => s_directives; }

        public static Node AddGlobal(Node name)
        {
            Node g = new Global(name, s_eventPars);

            //Clean up
            s_eventPars.Clear();

            return g;
        }

        public static Node AddGlobal(Node name, Node parameter)
        {
            Node g;
            //Bind and Path statements are no sections
            switch (name.Data.ToLower())
            {
                case "bind":
                case "path":
                    g = new Node();
                    s_directives.Add(new Global(name, parameter));
                    break;

                default:
                    g = new Global(name, parameter);
                    break;
            }
            return g;
        }

        public static Node AddParameter(Node parameter)
        {
            //due to grammar shift/reduce issues single parameters of Events are treated as single-item list
            //NodeType for Event parameters is always Identifier, therefore set it as default here
            if (parameter.NodeType != NodeType.Null)
                parameter.NodeType = NodeType.Identifier;
            s_eventPars.Insert(0, parameter);
            return null;
        }
        
        public static void Clear()
        {
            s_eventPars.Clear();
            s_directives.Clear();
        }
        
    }
}
