namespace WDL2CS.Transformers.WDL
{
    class WDLNodeTransformer : NodeTransformer
    {
        //WDL is case insensitive: identifiers and file names are written in lower case,
        //keywords in upper case, strings are copied over

        //references to objects declared later have no specific type
        protected override string TransformDefault(string input) =>
            Registry.Identify(out _, input) ? input.ToLowerInvariant() : input.ToUpperInvariant();

        protected override string TransformFile(string input)
        {
            input = input.ToLowerInvariant();
            if (!input.StartsWith("<")) input = "<" + input;
            if (!input.EndsWith(">")) input += ">";

            return input;
        }

        protected override string TransformList(string input) => input.ToUpperInvariant();

        protected override string TransformSkill(string input) => input.ToUpperInvariant();

        protected override string TransformSkillType(string input) => input.ToUpperInvariant();

        protected override string TransformGlobal(string input) => input.ToUpperInvariant();

        protected override string TransformEvent(string input) => input.ToUpperInvariant();

        protected override string TransformLocalSynonym(string input) => input.ToUpperInvariant();

        protected override string TransformGlobalSynonym(string input) => input.ToUpperInvariant();

        protected override string TransformMath(string input) => input.ToUpperInvariant();

        protected override string TransformNull(string input) => "NULL";

        protected override string TransformProperty(string input)
        {
            //the VAL property of skills is added by the parser and not part of the syntax
            if (input.Equals("val", System.StringComparison.OrdinalIgnoreCase))
                return string.Empty;

            return "." + input.ToUpperInvariant();
        }

        protected override string TransformFlag(string input) => input.ToUpperInvariant();

        protected override string TransformIdentifier(string input) => input.ToLowerInvariant();

        protected override string TransformReserved(string input) => input.ToUpperInvariant();

        protected override string TransformActorTarget(string input) => input.ToUpperInvariant();

        protected override string TransformGotoLabel(string input) => input.ToLowerInvariant() + ":";
    }
}
