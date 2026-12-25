namespace Gk64Rgb
{
    /// Lets another effect color the keys of a sound effect, while the sound sets how bright each key is.
    public sealed class ColourLayer
    {
        public static readonly EffectKind[] Choices = { EffectKind.Rainbow, EffectKind.Wave, EffectKind.Cycle, EffectKind.Breathing, EffectKind.Twinkle, EffectKind.Rain, EffectKind.Fire, EffectKind.PerKey };

        static readonly Press[] None = new Press[0];
        double phase;

        /// Call once per frame with the sound effect in its own colors and the time since the previous call.
        public Rgb[] Apply(Profile p, Rgb[] frame, SoundLevels sound, double elapsed)
        {
            if (!Effects.UsesSound(p.Effect) || p.ColoursNow == null) return frame;
            Profile other = p.Showing(p.ColoursNow.Value);
            phase += elapsed * Effects.CyclesPerSecond(other.Speed);
            Rgb[] result = Effects.Render(other, phase, None);
            foreach (Key k in Layout.Keys) result[k.Led] = Colour.Mix(new Rgb(), result[k.Led], Effects.SoundBrightness(p, k, sound));
            return result;
        }
    }
}
