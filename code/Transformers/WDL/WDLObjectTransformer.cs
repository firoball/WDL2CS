using System.Collections.Generic;
using System.Text;

namespace WDL2CS.Transformers.WDL
{
    class WDLObjectTransformer : ObjectTransformer
    {
        public override void Transform(object obj, Node name, Node type, Node str, List<Property> properties, bool isInitialized)
        {
            StringBuilder sb = (StringBuilder)obj;

            sb.Append($"{type} {name}");
            if (str != null)
            {
                sb.Append($", {str};");
            }
            else if (properties.Count == 0)
            {
                sb.Append(";");
            }
            else
            {
                sb.AppendLine(" {");
                foreach (Property property in properties)
                {
                    sb.Append("\t");
                    property.Transform(sb, type);
                    sb.AppendLine();
                }
                sb.Append("}");
            }
        }
    }
}
