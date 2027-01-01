using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WDL2CS
{
    class Instruction : Node 
    {
        private static InstructionTransformer s_transformer = null;
        private Node m_command;
        private readonly bool m_count;
        private List<Node> m_parameters;

        public static new InstructionTransformer Transformer { get => s_transformer; set => s_transformer = value; }
        public NodeType CommandType { get => m_command.NodeType; }
        public string Command { get => m_command.Data; }
        public bool Count { get => m_count; }
        public List<Node> Parameters { get => m_parameters; }

        public Instruction()
        {
            m_command = new Node();
            m_count = false;
            m_parameters = new List<Node>();
        }

        public Instruction(Node command, List<Node> parameters, bool count) : this()
        {
            m_command = command;
            if (parameters != null)
                m_parameters.AddRange(parameters);
            m_count = count;
            Setup();
        }

        public Instruction(Node command, List<Node> parameters) : this(command, parameters, true) { }

        public Instruction(Node command, bool count) : this(command, new List<Node>(), count) { }
        public Instruction(Node command) : this(command, true) { }

        public Instruction(Node command, Node parameter, bool count) : this(command, new[] { parameter }.ToList(), count) { }
        public Instruction(Node command, Node parameter) : this(command, parameter, true) { }


        //copy without parameter setup
        private Instruction(Instruction source) : this()
        {
            m_command = source.m_command;
            m_count = source.m_count;
            m_parameters.AddRange(source.m_parameters);
        }

        /// <summary>Copy of the instruction with the parameter at index replaced, or appended.</summary>
        public Instruction WithParameter(int index, Node value)
        {
            Instruction copy = new Instruction(this);
            if (index < copy.m_parameters.Count)
                copy.m_parameters[index] = value;
            else
                copy.m_parameters.Add(value);
            return copy;
        }

        public string Format(string nul)
        {
            //TEMP
            StringBuilder sb = new StringBuilder();
            Transform(sb);

            return sb.ToString();
        }

        private void Setup()
        {

            try
            {
                string command = m_command.Data.ToLower();
                /* don't format any parameter of IFs, RULEs or GOTOs
                    * detect RULEs either by command or by assignment operator in expression
                    * IFs and RULEs already have their expression parameter formatted
                    * GOTO requires unformatted marker - ambiguous definition might result in wrong formatting otherwise
                    */

                switch (command)
                {
                    case "goto":
                        m_parameters[0] = Util.RemoveProperty(m_parameters[0]);
                        m_parameters[0].NodeType = NodeType.Identifier;
                        break;

                    case "if_above":
                        if (m_parameters.Count > 2 && m_parameters[2].NodeType != NodeType.Number) //third parameter - if not numeric - is goto label
                        {
                            m_parameters[2] = Util.RemoveProperty(m_parameters[2]);
                            m_parameters[2].NodeType = NodeType.Identifier;
                        }
                        break;

                    case "if_below":
                        if (m_parameters.Count > 2 && m_parameters[2].NodeType != NodeType.Number) //third parameter - if not numeric - is goto label
                        {
                            m_parameters[2] = Util.RemoveProperty(m_parameters[2]);
                            m_parameters[2].NodeType = NodeType.Identifier;
                        }
                        break;

                    case "if_equal":
                        if (Util.HasProperty(m_parameters[0], "target"))
                        {
                            m_parameters[1] = Util.UpdateActorTarget(m_parameters[1]);
                        }
                        if (m_parameters.Count > 2 && m_parameters[2].NodeType != NodeType.Number) //third parameter - if not numeric - is goto label
                        {
                            m_parameters[2] = Util.RemoveProperty(m_parameters[2]);
                            m_parameters[2].NodeType = NodeType.Identifier;
                        }
                        break;

                    case "if_nequal":
                        if (Util.HasProperty(m_parameters[0], "target"))
                        {
                            m_parameters[1] = Util.UpdateActorTarget(m_parameters[1]);
                        }
                        if (m_parameters.Count > 2 && m_parameters[2].NodeType != NodeType.Number) //third parameter - if not numeric - is goto label
                        {
                            m_parameters[2] = Util.RemoveProperty(m_parameters[2]);
                            m_parameters[2].NodeType = NodeType.Identifier;
                        }
                        break;

                    case "if_max":
                    case "if_min":
                        //matches e.g. "IF_MIN Geld 5;", which likely was meant to be "IF_MIN Geld5;"
                        //the engine reads the number as jump parameter: SKIP 5 if the condition is true
                        if (m_parameters.Count > 1 && m_parameters[1].NodeType == NodeType.Number)
                        {
                            Console.WriteLine("(W) INSTRUCTION number is used as SKIP, check for split identifier: " +
                                command + " " + string.Join(" ", m_parameters.Select(x => x.Data)));
                        }

                        if (m_parameters.Count > 1 && m_parameters[1].NodeType != NodeType.Number) //second parameter - if not numeric - is goto label
                        {
                            m_parameters[1] = Util.RemoveProperty(m_parameters[1]);
                            m_parameters[1].NodeType = NodeType.Identifier;
                        }
                        break;

                    case "level":
                        //patch very old WDL syntax
                        //it allowed map/level names without "", which therefore are captured as container node: identifier.property
                        if (m_parameters[0].NodeType == NodeType.Container && m_parameters[0].Children.Count == 2)
                        {
                            string levelfile = m_parameters[0].Children[0].Data + "." + m_parameters[0].Children[1].Data;
                            m_parameters[0] = new Node(levelfile, NodeType.File);
                        }
                        break;

                    case "map":
                        if (m_parameters.Count > 0)
                        {
                            //patch very old WDL syntax
                            //it allowed map/level names without "", which therefore are captured as container node: identifier.property
                            if (m_parameters[0].NodeType == NodeType.Container && m_parameters[0].Children.Count == 2)
                            {
                                string levelfile = m_parameters[0].Children[0].Data + "." + m_parameters[0].Children[1].Data;
                                m_parameters[0] = new Node(levelfile, NodeType.File);
                            }
                        }
                        break;

                    case "set":
                        //Special case "Target" property
                        if (Util.HasProperty(m_parameters[0], "target"))
                        {
                            m_parameters[1] = Util.UpdateActorTarget(m_parameters[1]);
                        }

                        //Not sure if special casing with 'if' is required...
                        /*if (
                            string.Equals(m_parameters[0].Data, "each_tick", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(m_parameters[0].Data, "each_sec", StringComparison.OrdinalIgnoreCase)
                            )
                        {

                        }
                        //special case: function assignments to each_tick and each_sec (not applicable for Set_all)
                        else if (m_parameters[0].StartsWith(Formatter.FormatGlobal("Each_")))
                        {
                            string p = Formatter.FormatIdentifier(m_parameters[1]);
                            //if function assigns itself, use existing instance
                            if (string.Compare(function, p) == 0)
                                o = $"{m_parameters[0]} = this;";
                            else
                                o = $"{m_parameters[0]} = {m_parameters[1]};";
                        }*/
                        break;

                    case "set_all":
                        //Special case "Target" property
                        if (Util.HasProperty(m_parameters[0], "target"))
                        {
                            m_parameters[1] = Util.UpdateActorTarget(m_parameters[1]);
                        }
                        break;

                    default:
                        break;
                }
            }
            catch
            { 
                Console.WriteLine("(E) INSTRUCTION discard malformed instruction: " + m_command + " " + string.Join(", ", m_parameters.Select(x => x.Data)));
            }
        }

        private void Transform(StringBuilder sb)
        {
            s_transformer?.Transform(sb, m_command, m_parameters);
        }

    }
}
