using System;
using System.Collections.Generic;
using System.IO;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// The saved game on disk: one small JSON file that says what was saved, and one binary file per world. World files
    /// are written first and under a new name each time, and the previous save is kept as a backup, so being closed
    /// halfway through a save never costs the player their village.
    /// </summary>
    public sealed class SaveStore
    {
        const int Generations = 3; // the one being written, the current save and the backup never share a name
        readonly string _dir;

        public SaveStore(string dir) { _dir = dir; }

        string Main => Path.Combine(_dir, "goa_save.json");
        string Backup => Path.Combine(_dir, "goa_save_backup.json");
        static string WorldName(int generation, int index) => $"goa_world_{generation}_{index}.bin";

        public bool Exists => File.Exists(Main) || File.Exists(Backup);

        public void Write(SaveFile f, IList<byte[]> worlds, int previousGeneration)
        {
            Directory.CreateDirectory(_dir);
            f.generation = (previousGeneration + 1) % Generations;
            for (int i = 0; i < f.timelines.Count; i++)
            {
                f.timelines[i].worldFile = WorldName(f.generation, i);
                File.WriteAllBytes(Path.Combine(_dir, f.timelines[i].worldFile), worlds[i]);
            }
            string json = JsonUtility.ToJson(f);
            if (File.Exists(Main)) File.Copy(Main, Backup, true);
            File.WriteAllText(Main, json);
            // the oldest generation is no longer used by either file
            int oldest = (f.generation + 1) % Generations;
            foreach (var path in Directory.GetFiles(_dir, $"goa_world_{oldest}_*.bin")) File.Delete(path);
        }

        /// <summary>The generation of what is there now; the next save must be told, so that it never writes over it.</summary>
        public int Generation => Read()?.generation ?? 0;

        /// <summary>The latest save that can be read (the backup if the main file is damaged), or null.</summary>
        public SaveFile Read()
        {
            foreach (var path in new[] { Main, Backup })
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    var f = JsonUtility.FromJson<SaveFile>(File.ReadAllText(path));
                    if (f != null && f.timelines != null && f.timelines.Count > 0) return f;
                }
                catch (Exception ex) { Debug.LogWarning($"[GOA] could not read {Path.GetFileName(path)}: {ex.Message}"); }
            }
            return null;
        }

        /// <summary>A world file's bytes, or null if there is none (the history is then lived again from the start).</summary>
        public byte[] ReadWorld(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            try
            {
                var path = Path.Combine(_dir, Path.GetFileName(name));
                return File.Exists(path) ? File.ReadAllBytes(path) : null;
            }
            catch (Exception ex) { Debug.LogWarning($"[GOA] could not read {name}: {ex.Message}"); return null; }
        }
    }
}
