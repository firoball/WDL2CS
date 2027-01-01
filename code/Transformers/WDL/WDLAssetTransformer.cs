using System.Collections.Generic;
using System.Text;

namespace WDL2CS.Transformers.WDL
{
    class WDLAssetTransformer : AssetTransformer
    {
        public override void Transform(object obj, Node name, Node type, Node file, List<Node> parameters)
        {
            StringBuilder sb = (StringBuilder)obj;

            sb.Append($"{type} {name}, {file}");
            if (parameters != null && parameters.Count > 0)
                sb.Append($", {string.Join(", ", parameters)}");
            sb.Append(";");
        }
    }
}
