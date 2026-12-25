namespace Gk64Rgb
{
    /// Works out what the user did with the keyboard's own layer shortcuts from the layers it reports unasked.
    public sealed class LayerWatch
    {
        volatile int left;
        volatile bool liveWanted;

        /// Layer the user left live mode for, or 0.
        public int Left { get { return left; } }
        /// True when the user went to the live layer while the app was not lighting it.
        public bool LiveWanted { get { return liveWanted; } }

        public void Reported(int layer, bool live)
        {
            if (layer != Protocol.LayerLive) { liveWanted = false; if (live) left = layer; }
            else if (!live || left != 0) liveWanted = true;
        }

        /// The app itself has just started or stopped live mode, so earlier switches no longer count.
        public void Reset() { left = 0; liveWanted = false; }
    }
}
