using System.Collections.Generic;
using System.Text;

namespace WDL2CS.Transformers.WDL
{
    class WDLPropertyTransformer : PropertyTransformer
    {
        public override void Transform(object obj, Node name, List<Node> values, Node owner)
        {
            StringBuilder sb = (StringBuilder)obj;

            sb.Append($"{name} {string.Join(", ", values)};");
        }
    }
}
