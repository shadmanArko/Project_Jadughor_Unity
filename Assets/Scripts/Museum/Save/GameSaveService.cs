using System;
using System.IO;
using ProjectMuseum.Data;
using ProjectMuseum.Narrative;
using UnityEngine;

namespace ProjectMuseum.Save
{
    /// <summary>
    /// The whole game save, as one JSON file. Port of Godot's <c>SaveData</c> +
    /// <c>SaveLoadService</c> (no HTTP): Godot kept PlayerInfo, Museum, tiles, exhibits,
    /// artifact storage, display artifacts and time in one object, and so does this.
    /// In Unity the museum-side parts already live together in <see cref="MuseumData"/>
    /// (tiles, placed objects, exhibits, artifacts, walls, clock, trash), so the save is
    /// <c>{ PlayerInfo, Museum }</c> plus a version for future migrations.
    /// Mine data is deliberately not part of this save.
    /// </summary>
    [Serializable]
    public class SaveData
    {
        public int Version = GameSaveService.CurrentVersion;
        /// <summary>UTC ISO-8601 time of the last write (for a future save-slot UI).</summary>
        public string SavedAtUtc;
        public PlayerInfo PlayerInfo = new PlayerInfo();
        public MuseumData Museum;
    }

    /// <summary>
    /// Reads and writes <see cref="SaveData"/> at <see cref="SavePath"/>.
    ///
    /// - Each section has an owner that keeps it current in memory (<c>MuseumDataModel</c> for
    ///   Museum, <c>PlayerInfoProvider</c> for PlayerInfo). They hand their section here and the
    ///   whole file is rewritten, so the two halves can never drift apart on disk.
    /// - Writes go to a temp file first and the previous save is kept as <c>save.json.bak</c>, so
    ///   a crash mid-write can't destroy the only save. Load falls back to the backup.
    /// - First run after updating: the older separate files (<c>museumData.json</c>,
    ///   <c>playerInfo.json</c>) are folded into <c>save.json</c> automatically.
    /// </summary>
    public static class GameSaveService
    {
        public const int CurrentVersion = 1;

        public static string SaveFolder => Path.Combine(Application.persistentDataPath, "Saves");
        public static string SavePath => Path.Combine(SaveFolder, "save.json");
        private static string BackupPath => SavePath + ".bak";
        private static string TempPath => SavePath + ".tmp";

        // Pre-SaveData files written by earlier builds of this project.
        private static string LegacyMuseumPath => Path.Combine(Application.persistentDataPath, "museumData.json");
        private static string LegacyPlayerPath => Path.Combine(Application.persistentDataPath, "playerInfo.json");

        private static SaveData _cache;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => _cache = null;

        /// <summary>True when there's a game to continue.</summary>
        public static bool HasSave
        {
            get
            {
                var data = Load();
                return data != null && data.Museum != null &&
                       data.Museum.DevelopedChunks != null && data.Museum.DevelopedChunks.Count > 0;
            }
        }

        /// <summary>
        /// The current save (cached after the first read), or null if there is none.
        /// <paramref name="fromDisk"/> re-reads the file, discarding unsaved in-memory changes
        /// (what "Load" in a debug menu means).
        /// </summary>
        public static SaveData Load(bool fromDisk = false)
        {
            if (fromDisk) _cache = null;
            if (_cache != null) return _cache;

            _cache = ReadFile(SavePath) ?? ReadFile(BackupPath);
            if (_cache == null && TryMigrateLegacy(out var migrated))
            {
                _cache = migrated;
                Write(_cache);
            }

            if (_cache != null) Upgrade(_cache);
            return _cache;
        }

        /// <summary>Store the museum section (and the live player profile) and write the file.</summary>
        public static void SaveMuseum(MuseumData museum)
        {
            var data = Load() ?? new SaveData();
            data.Museum = museum;
            data.PlayerInfo = PlayerInfoProvider.Current ?? data.PlayerInfo;
            Write(data);
        }

        /// <summary>Store the player profile. The museum section stays as last saved.</summary>
        public static void SavePlayerInfo(PlayerInfo info)
        {
            if (info == null) return;
            var data = Load() ?? new SaveData();
            data.PlayerInfo = info;
            Write(data);
        }

        /// <summary>Start over: removes the save, its backup and any legacy files.</summary>
        public static void DeleteSave()
        {
            foreach (var path in new[] { SavePath, BackupPath, TempPath, LegacyMuseumPath, LegacyPlayerPath })
                TryDelete(path);
            _cache = null;
            Debug.Log("[GameSaveService] Save deleted.");
        }

        // ── Internals ──────────────────────────────────────────────────────

        private static void Write(SaveData data)
        {
            try
            {
                Directory.CreateDirectory(SaveFolder);
                data.Version = CurrentVersion;
                data.SavedAtUtc = DateTime.UtcNow.ToString("o");

                File.WriteAllText(TempPath, JsonUtility.ToJson(data, true));
                if (File.Exists(SavePath)) File.Copy(SavePath, BackupPath, true);
                if (File.Exists(SavePath)) File.Delete(SavePath);
                File.Move(TempPath, SavePath);

                _cache = data;
            }
            catch (Exception e)
            {
                Debug.LogError($"[GameSaveService] Save failed: {e.Message}");
            }
        }

        private static SaveData ReadFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                if (data == null) return null;
                if (path != SavePath) Debug.LogWarning($"[GameSaveService] Main save unreadable — loaded backup {path}.");
                return data;
            }
            catch (Exception e)
            {
                Debug.LogError($"[GameSaveService] Could not read {path}: {e.Message}");
                return null;
            }
        }

        private static bool TryMigrateLegacy(out SaveData data)
        {
            data = null;
            var hasMuseum = File.Exists(LegacyMuseumPath);
            var hasPlayer = File.Exists(LegacyPlayerPath);
            if (!hasMuseum && !hasPlayer) return false;

            try
            {
                data = new SaveData();
                if (hasMuseum) data.Museum = JsonUtility.FromJson<MuseumData>(File.ReadAllText(LegacyMuseumPath));
                if (hasPlayer) data.PlayerInfo = JsonUtility.FromJson<PlayerInfo>(File.ReadAllText(LegacyPlayerPath)) ?? new PlayerInfo();
                TryDelete(LegacyMuseumPath);
                TryDelete(LegacyPlayerPath);
                Debug.Log("[GameSaveService] Migrated museumData.json + playerInfo.json → Saves/save.json.");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[GameSaveService] Legacy migration failed: {e.Message}");
                data = null;
                return false;
            }
        }

        /// <summary>Hook for future format changes (version 1 is the first).</summary>
        private static void Upgrade(SaveData data)
        {
            data.PlayerInfo ??= new PlayerInfo();
            if (data.Museum != null)
            {
                data.Museum.Trash ??= new System.Collections.Generic.List<TrashData>();
                data.Museum.Clock ??= new MuseumTimeData();
            }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception e) { Debug.LogWarning($"[GameSaveService] Could not delete {path}: {e.Message}"); }
        }
    }
}
