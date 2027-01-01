using System.Collections.Generic;
using System.Text;

namespace WDL2CS.Transformers.WDL
{
    class WDLGlobalTransformer : GlobalTransformer
    {
        public override void Transform(object obj, Node name, List<Node> parameters)
        {
            StringBuilder sb = (StringBuilder)obj;

            //arrays are padded with NULL by the parser
            int count = parameters.Count;
            while (count > 1 && parameters[count - 1].NodeType == NodeType.Null)
                count--;

            sb.Append(name.ToString());
            if (count > 0)
                sb.Append(" " + string.Join(", ", parameters.GetRange(0, count)));
            sb.Append(";");
        }
    }
}
