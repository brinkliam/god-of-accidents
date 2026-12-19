using System.Runtime.InteropServices;

namespace GOA.Game
{
    /// <summary>Tells the web page around the game what is on screen. Does nothing outside a WebGL build.</summary>
    public static class PageBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void GOA_SetOverlay(int open);
#endif
        static int _last = -1;

        public static void SetOverlay(bool open)
        {
            int v = open ? 1 : 0;
            if (v == _last) return;
            _last = v;
#if UNITY_WEBGL && !UNITY_EDITOR
            try { GOA_SetOverlay(v); } catch { }
#endif
        }
    }
}
