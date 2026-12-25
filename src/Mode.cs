namespace Gk64Rgb
{
    /// Wording for the mode indicator.
    public static class Mode
    {
        public static readonly string[] EffectNames = { "Solid", "Breathing", "Rainbow", "Ripple", "Per-key", "Color cycle", "Wave", "Twinkle", "Rain", "Fire", "Reactive", "Sound bars", "Sound pulse", "Keyboard mic", "Built-in single key", "Built-in aurora", "Built-in ripple", "Controller" };

        /// layer is the number last reported by the keyboard, or 0 if it has not reported one yet.
        public static string Describe(EngineState state, int layer, EffectKind effect)
        {
            if (state == EngineState.Running) return "Live: " + EffectNames[(int)effect];
            if (state != EngineState.Off && state != EngineState.LayerSwitched) return "Not connected";
            if (layer == Protocol.LayerBase) return "Standard";
            if (layer == Protocol.LayerLive) return "Live layer";
            return layer >= 2 && layer <= 4 ? "Layer " + (layer - 1) : "Unknown";
        }
    }
}
