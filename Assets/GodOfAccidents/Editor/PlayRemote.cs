using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GOA.EditorTools
{
    /// <summary>
    /// Plays the game inside the editor without a window and lets a text file hold the controls (see GOA.Game.Remote):
    ///   Unity -batchmode -projectPath . -executeMethod GOA.EditorTools.PlayRemote.Run -goaRemote [folder]
    /// Then add lines to [folder]/commands.txt and read [folder]/answers.txt. Its saves go to that folder too.
    /// With -goaNewer [folder] the command "reimport" takes style sheets and shaders from there first.
    /// </summary>
    public static class PlayRemote
    {
        const string Key = "goa.remote";

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-goaRemote");
            if (Array.IndexOf(args, "-goaBenchOut") >= 0) SimBench.Run();
            string folder = Path.GetFullPath(i >= 0 && i + 1 < args.Length ? args[i + 1] : "Logs/remote");
            Directory.CreateDirectory(Path.Combine(folder, "save"));
            SessionState.SetString(Key, folder);
            int j = Array.IndexOf(args, "-goaNewer");
            SessionState.SetString(Key + ".newer", j >= 0 && j + 1 < args.Length ? args[j + 1] : "");
            Hook();   // this project enters play mode without reloading its code, so nothing else would call it
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            EditorApplication.EnterPlaymode();
        }

        static bool _hooked;

        [InitializeOnLoadMethod]
        static void Hook()
        {
            string folder = SessionState.GetString(Key, "");
            if (folder.Length == 0 || _hooked) return;
            _hooked = true;
            GOA.Game.GameSession.SaveFolder = Path.Combine(folder, "save"); // never the player's own save
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.EnteredPlayMode)
                {
                    var remote = new GameObject("Remote").AddComponent<GOA.Game.Remote>();
                    remote.Folder = folder; remote.Newer = SessionState.GetString(Key + ".newer", "");
                }
                if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.Exit(0);
            };
        }
    }
}
