using UnityEngine;

namespace GOA.Game
{
    /// <summary>The size of the picture being made: the screen, or whatever size an automatic picture test asks for.</summary>
    public static class Frame
    {
        public static Vector2Int? Asked;
        public static int Width => Asked?.x ?? Screen.width;
        public static int Height => Asked?.y ?? Screen.height;
        public static Rect SafeArea => Asked.HasValue ? new Rect(0, 0, Asked.Value.x, Asked.Value.y) : Screen.safeArea;
    }
}
