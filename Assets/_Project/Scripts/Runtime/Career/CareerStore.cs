using System;
using System.IO;
using UnityEngine;

namespace GTR.Career
{
    /// <summary>
    /// Loads and saves the career as JSON at &lt;persistent data&gt;/Career/career.json, keeping the
    /// previous save as career.bak. A broken save falls back to the backup.
    /// </summary>
    public static class CareerStore
    {
        private static CareerProfile _current;
        private static bool _loaded;

        /// <summary>Use another file (tests and automated screenshots keep the player's career untouched).</summary>
        public static string PathOverride
        {
            get => _pathOverride;
            set { _pathOverride = value; _current = null; _loaded = false; }
        }
        private static string _pathOverride;

        public static string SavePath =>
            !string.IsNullOrEmpty(_pathOverride) ? _pathOverride
                : Path.Combine(Application.persistentDataPath, "Career", "career.json");

        private static string BackupPath => Path.ChangeExtension(SavePath, ".bak");

        public static bool HasCareer => Current != null;

        /// <summary>The loaded career, or null if there isn't one yet.</summary>
        public static CareerProfile Current
        {
            get
            {
                if (!_loaded)
                {
                    _loaded = true;
                    _current = Read(SavePath) ?? Read(BackupPath);
                    _current?.Repair();
                }
                return _current;
            }
        }

        public static CareerProfile StartNew(string starterCarId)
        {
            _current = CareerProfile.New(starterCarId);
            _loaded = true;
            Save();
            return _current;
        }

        /// <summary>Removes the career (and its backup).</summary>
        public static void Delete()
        {
            TryDelete(SavePath);
            TryDelete(BackupPath);
            _current = null;
            _loaded = true;
        }

        public static void Save()
        {
            if (_current == null) return;
            try
            {
                string path = SavePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(_current, true));
                if (File.Exists(path)) File.Copy(path, BackupPath, true);
                File.Copy(temp, path, true);
                File.Delete(temp);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"GTR: couldn't save the career: {e.Message}");
            }
        }

        /// <summary>Forgets the loaded career so the next read comes from disk.</summary>
        public static void Reload()
        {
            _current = null;
            _loaded = false;
        }

        private static CareerProfile Read(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var profile = JsonUtility.FromJson<CareerProfile>(File.ReadAllText(path));
                if (profile == null || profile.garage == null || profile.garage.Count == 0) return null;
                return profile;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"GTR: couldn't read {path}: {e.Message}");
                return null;
            }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception e) { Debug.LogWarning($"GTR: couldn't delete {path}: {e.Message}"); }
        }
    }
}
