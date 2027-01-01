using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WDL2CS
{
    class Action : Node, ISection
    {
        private static ActionTransformer s_transformer = null;

        private Node m_name;
        private List<Instruction> m_instructions;

        public static new ActionTransformer Transformer { get => s_transformer; set => s_transformer = value; }
        public string Name { get => m_name.Data; }
        public string Type { get => "ACTION"; }

        public Action(Node name, Node instructions)
        {
            m_name = name;
            if (instructions != null)
            {
                List<Node> nodes = instructions.GetAll();
                m_instructions = nodes.Where(x => x is Instruction).Select(x => x as Instruction).ToList();
            }
        }

        public Action() : this(new Node(), null) { }

        public bool IsInitialized()
        {
            return false;
        }

        public void Transform(object obj)
        {
            s_transformer?.Transform(obj, m_name, m_instructions);
        }
    }
}
