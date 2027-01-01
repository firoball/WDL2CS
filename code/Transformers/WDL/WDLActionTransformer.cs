using System;
using System.Collections.Generic;
using System.Text;

namespace WDL2CS.Transformers.WDL
{
    class WDLActionTransformer : ActionTransformer
    {
        public override void Transform(object obj, Node name, List<Instruction> instructions)
        {
            StringBuilder sb = (StringBuilder)obj;
            List<Instruction> code = InstructionModernizer.Modernize(name.Data, instructions, ModernizeOptions.Tidy);
            int indent = 1;

            sb.AppendLine($"ACTION {name} {{");
            for (int i = 0; i < code.Count; i++)
            {
                Instruction instruction = code[i];
                if (instruction.Command == "}")
                    indent = Math.Max(1, indent - 1);

                sb.Append('\t', indent);
                sb.Append(instruction.Format(name.Data));

                if (instruction.Command == "{")
                    indent++;
                else if (instruction.Command != "}" && instruction.CommandType != NodeType.GotoLabel && !OpensBlock(code, i))
                    sb.Append(';');

                sb.AppendLine();
            }
            sb.Append("}");
        }

        //IF, WHILE and ELSE followed by a block are not terminated
        private static bool OpensBlock(List<Instruction> code, int i)
        {
            if (i >= code.Count - 1 || code[i + 1].Command != "{")
                return false;

            string command = code[i].Command;
            return command.Equals("if", StringComparison.OrdinalIgnoreCase)
                || command.Equals("while", StringComparison.OrdinalIgnoreCase)
                || command.Equals("else", StringComparison.OrdinalIgnoreCase);
        }
    }
}
