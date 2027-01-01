using System.Collections.Generic;
using System.Text;

namespace WDL2CS.Transformers.WDL
{
    class WDLInstructionTransformer : InstructionTransformer
    {
        public override void Transform(object obj, Node command, List<Node> parameters)
        {
            StringBuilder sb = (StringBuilder)obj;

            sb.Append(command.ToString());
            if (parameters.Count > 0)
                sb.Append(" " + string.Join(", ", parameters));
        }
    }
}
