using UnityEngine;

namespace SkyForge.Core
{
    /// <summary>
    /// Phone and tablet settings, applied once when the game starts:
    /// 60 frames per second (phones default to 30) and no screen dimming while you play.
    /// (Landscape-only is set in Player Settings.)
    /// </summary>
    public static class MobileSettings
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            if (!Application.isMobilePlatform) return;
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }
    }
}
