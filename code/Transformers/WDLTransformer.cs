using System.Text;
using WDL2CS.Transformers.WDL;

namespace WDL2CS
{
    /// <summary>Writes the parsed script as WDL. Preprocessor directives and comments are not restored.</summary>
    public class WDLTransformer : Transformer
    {
        protected override void Activate()
        {
            Node.Transformer = new WDLNodeTransformer();
            Global.Transformer = new WDLGlobalTransformer();
            Instruction.Transformer = new WDLInstructionTransformer();
            Property.Transformer = new WDLPropertyTransformer();
            Action.Transformer = new WDLActionTransformer();
            Asset.Transformer = new WDLAssetTransformer();
            Object.Transformer = new WDLObjectTransformer();
        }

        protected override void Transform()
        {
            StringBuilder sb = new StringBuilder();

            //PATH and BIND must precede the definitions relying on them
            foreach (Global directive in Globals.Directives)
            {
                directive.Transform(sb);
                sb.AppendLine();
            }

            if (Globals.Directives.Count > 0)
                sb.AppendLine();

            //definitions are separated by blank lines
            foreach (ISection section in Sections.List)
            {
                section.Transform(sb);
                sb.AppendLine();
                sb.AppendLine();
            }

            //the engine is a DOS/Windows program: CRLF line breaks on every OS
            m_result = sb.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n");
        }
    }
}
