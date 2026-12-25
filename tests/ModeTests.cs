using Gk64Rgb;

public static class ModeTests
{
    public static void LiveShowsTheRunningEffect()
    {
        Check.Equal("Live: Rainbow", Mode.Describe(EngineState.Running, 5, EffectKind.Rainbow));
        Check.Equal("Live: Per-key", Mode.Describe(EngineState.Running, 5, EffectKind.PerKey));
    }
    public static void StoppedShowsTheKeyboardsOwnLayer()
    {
        Check.Equal("Standard", Mode.Describe(EngineState.Off, 1, EffectKind.Solid));
        Check.Equal("Layer 1", Mode.Describe(EngineState.LayerSwitched, 2, EffectKind.Solid));
        Check.Equal("Layer 3", Mode.Describe(EngineState.Off, 4, EffectKind.Solid));
    }
    public static void DoesNotGuessBeforeTheKeyboardHasSaid()
    {
        Check.Equal("Unknown", Mode.Describe(EngineState.Off, 0, EffectKind.Solid));
        Check.Equal("Not connected", Mode.Describe(EngineState.Searching, 1, EffectKind.Solid));
        Check.Equal("Not connected", Mode.Describe(EngineState.Failed, 5, EffectKind.Solid));
    }
}
