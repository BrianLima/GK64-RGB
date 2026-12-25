namespace Gk64Rgb
{
    /// What the keyboard can do by itself. The shortcuts come from the Fn key table in its firmware, the effect names from its instruction sheet.
    public static class KeyboardGuide
    {
        public sealed class Shortcut { public string Keys, Does; }
        public sealed class Group { public string Title, Note; public Shortcut[] Shortcuts; }

        static Shortcut On(string key, string does) { return new Shortcut { Keys = "Fn + " + key, Does = does }; }

        public static string NameOf(EffectKind e)
        {
            switch (e)
            {
                case EffectKind.BuiltInSingleKey: return "Single key";
                case EffectKind.BuiltInAurora: return "Aurora";
                case EffectKind.BuiltInRipple: return "Ripple";
                default: return Mode.EffectNames[(int)e];
            }
        }

        public static readonly Group[] Groups =
        {
            new Group { Title = "Choose a built-in effect", Note = "These two work only on the Standard layer. To get there, press the shortcut of the layer you are on once more.", Shortcuts = new[]
            {
                On("]", "Next preset: Green, RGB gradient, Rainbow waves, Windmill, Spectrum cycle"),
                On("\\", "Next effect: Single key, Aurora, Ripple, Music (the keyboard mic)")
            } },
            new Group { Title = "Adjust the lighting", Shortcuts = new[]
            {
                On("Backspace", "Lights on or off"), On("P", "Dimmer"), On("[", "Brighter"), On(";", "Slower"), On("'", "Faster")
            } },
            new Group { Title = "Switch layers", Note = "Pressing the shortcut of the layer you are on returns to the Standard layer.", Shortcuts = new[]
            {
                On("Q", "Live layer, which this app uses (\"online mode\")"), On("W", "Layer 1"), On("E", "Layer 2"), On("R", "Layer 3")
            } },
            new Group { Title = "Keys the GK64 leaves out", Note = "This is the Standard layer. Layers 1-3 can have their own keys, set with the original software.", Shortcuts = new[]
            {
                On("Esc", "` (add Shift for ~)"), On("1 to 0, -, =", "F1 to F12"), On("U", "Print Screen"), On("I", "Scroll Lock"), On("O", "Pause"),
                On("J", "Insert"), On("K", "Home"), On("L", "Page Up"), On(",", "End"), On(".", "Page Down"), On("Left Win", "Lock or unlock the Windows key")
            } }
        };
    }
}
