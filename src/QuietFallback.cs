using System;

namespace Gk64Rgb
{
    /// Fades a sound effect into another effect while nothing is playing.
    public sealed class QuietFallback
    {
        public const double WaitSeconds = 5, FadeInSeconds = 1, FadeOutSeconds = 0.2;
        public static readonly EffectKind[] Choices = { EffectKind.Wave, EffectKind.Rainbow, EffectKind.Cycle, EffectKind.Breathing, EffectKind.Twinkle, EffectKind.Rain, EffectKind.Fire, EffectKind.Solid };
        static readonly Press[] None = new Press[0];

        double quiet = WaitSeconds; // with nothing playing at the start there is nothing to wait for
        double shown, phase;

        /// Call once per frame with the sound effect already drawn and the time since the previous call.
        public Rgb[] Apply(Profile p, Rgb[] frame, SoundLevels sound, double elapsed)
        {
            if (!Effects.UsesSound(p.Effect) || p.QuietNow == null) return frame;
            quiet = sound != null && sound.Playing ? 0 : quiet + elapsed;
            shown = Math.Max(0, Math.Min(1, shown + (quiet >= WaitSeconds ? elapsed / FadeInSeconds : -elapsed / FadeOutSeconds)));

            Profile other = p.Showing(p.QuietNow.Value);
            phase += elapsed * Effects.CyclesPerSecond(other.Speed);
            if (shown <= 0) return frame;
            Rgb[] result = Effects.Render(other, phase, None);
            for (int i = 0; i < result.Length; i++) result[i] = Colour.Mix(frame[i], result[i], shown);
            return result;
        }
    }
}
