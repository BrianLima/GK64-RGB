using Gk64Rgb;

public static class LayerWatchTests
{
    public static void LeavingLiveModeIsNoticed()
    {
        LayerWatch w = new LayerWatch();
        w.Reported(3, true);
        Check.Equal(3, w.Left); Check.True(!w.LiveWanted, "not wanted");
    }
    public static void GoingToTheLiveLayerAsksForLiveMode()
    {
        LayerWatch w = new LayerWatch();
        w.Reported(5, false);
        Check.True(w.LiveWanted, "wanted");
    }
    public static void LeavingAndComingRightBackAsksForLiveMode()
    {
        LayerWatch w = new LayerWatch();
        w.Reported(2, true); w.Reported(5, true); // before the app has reacted to the first switch
        Check.True(w.LiveWanted, "wanted");
    }
    public static void PassingThroughTheLiveLayerDoesNot()
    {
        LayerWatch w = new LayerWatch();
        w.Reported(5, false); w.Reported(1, false);
        Check.True(!w.LiveWanted, "moved on");
    }
    public static void RepeatedReportWhileAlreadyLiveIsIgnored()
    {
        LayerWatch w = new LayerWatch();
        w.Reported(5, true);
        Check.True(!w.LiveWanted && w.Left == 0, "nothing happened");
    }
    public static void ResetForgetsEarlierSwitches()
    {
        LayerWatch w = new LayerWatch();
        w.Reported(2, true); w.Reported(5, true); w.Reset();
        Check.True(!w.LiveWanted && w.Left == 0, "forgotten");
    }
}
