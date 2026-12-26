namespace WDL2CS
{
    /// <summary>Clears the static state a parse leaves behind, so the next parse in the same process
    /// starts clean.</summary>
    public static class ParserState
    {
        public static void Reset()
        {
            Sections.Clear();
            Registry.Clear();
            Objects.Clear();
            Assets.Clear();
            Globals.Clear();
            Actions.Clear();
        }
    }
}