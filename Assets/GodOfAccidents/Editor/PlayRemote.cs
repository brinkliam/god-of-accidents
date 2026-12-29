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
    /// With -goaNewer [folder] the command "reimport" takes style sheets and shaders from there first, and "renew" takes
    /// everything that has changed there, compiles it and starts the game again without starting the whole editor again.
    /// </summary>
    public static class PlayRemote
    {
        const string Key = "goa.remote", Again = Key + ".again", Read = Key + ".read";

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
            GOA.Game.Remote.Renew = () => { SessionState.SetInt(Again, 1); EditorApplication.ExitPlaymode(); };
            EditorApplication.update += Step;
            GOA.Game.GameSession.SaveFolder = Path.Combine(folder, "save"); // never the player's own save
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.EnteredPlayMode)
                {
                    var remote = new GameObject("Remote").AddComponent<GOA.Game.Remote>();
                    remote.Folder = folder; remote.Newer = SessionState.GetString(Key + ".newer", "");
                    remote.From(SessionState.GetInt(Read, 0));
                }
                if (s == PlayModeStateChange.EnteredEditMode && SessionState.GetInt(Again, 0) == 0) EditorApplication.Exit(0);
            };
        }

        static double _from;

        /// <summary>Between two games: 1 = take what is newer, 2 = wait until it is compiled, 3 = it could not be; wait for the next try.</summary>
        static void Step()
        {
            int again = SessionState.GetInt(Again, 0);
            if (again == 0 || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.timeSinceStartup < _from) return;
            string folder = SessionState.GetString(Key, ""), commands = Path.Combine(folder, "commands.txt");
            if (again == 3)
            {
                _from = EditorApplication.timeSinceStartup + 2;
                var said = File.ReadAllText(commands); int old = SessionState.GetInt(Read, 0);
                if (said.Length <= old) return;
                SessionState.SetInt(Read, said.Length);
                if (said.Substring(old).Contains("quit")) EditorApplication.Exit(1);
                else if (said.Substring(old).Contains("renew")) SessionState.SetInt(Again, 1);
                return;
            }
            if (again == 1)
            {
                SessionState.SetInt(Again, 2);
                SessionState.SetInt(Read, File.Exists(commands) ? (int)new FileInfo(commands).Length : 0);
                int n = 0; string newer = SessionState.GetString(Key + ".newer", "");
                if (newer.Length > 0)
                    foreach (var f in Directory.GetFiles(newer, "*", SearchOption.AllDirectories))
                    {
                        string to = Path.Combine("Assets/GodOfAccidents", Path.GetRelativePath(newer, f));
                        if (File.Exists(to) && File.ReadAllBytes(to).AsSpan().SequenceEqual(File.ReadAllBytes(f))) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        File.Copy(f, to, true); n++;
                    }
                Say(folder, $"{n} newer files");
                _from = EditorApplication.timeSinceStartup + 3;
                AssetDatabase.Refresh();
                return;
            }
            if (EditorUtility.scriptCompilationFailed) { SessionState.SetInt(Again, 3); Say(folder, "it does not compile: see the log, then renew once more"); return; }
            SessionState.SetInt(Again, 0);
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            EditorApplication.EnterPlaymode();
        }

        static void Say(string folder, string what) => File.AppendAllText(Path.Combine(folder, "answers.txt"), $"[editor] {what}\n");
    }
}
