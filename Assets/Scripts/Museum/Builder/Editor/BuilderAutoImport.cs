using System.IO;
using UnityEditor;

namespace ProjectMuseum.Builder.EditorTools
{
    /// <summary>
    /// Keeps <c>BuilderDatabase.asset</c> in step with <c>Assets/GameData/Source/*Variations.json</c>
    /// without anyone remembering to run Tools ▸ Project Museum ▸ Import Builder JSON:
    /// - a variation JSON is (re)imported → rebuild;
    /// - on editor load, any variation JSON newer than the database → rebuild.
    /// </summary>
    [InitializeOnLoad]
    public class BuilderAutoImport : AssetPostprocessor
    {
        private const string SourceFolder = "Assets/GameData/Source/";
        private const string DatabasePath = "Assets/GameData/BuilderDatabase.asset";

        static BuilderAutoImport()
        {
            EditorApplication.delayCall += () =>
            {
                if (SourcesNewerThanDatabase()) Rebuild("variation JSON is newer than the database");
            };
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (var path in imported)
                if (IsVariationJson(path))
                {
                    // Defer: importing creates/saves assets, which isn't allowed mid-postprocess.
                    EditorApplication.delayCall += () => Rebuild($"{Path.GetFileName(path)} changed");
                    return;
                }
        }

        private static bool IsVariationJson(string path) =>
            path.StartsWith(SourceFolder) && path.EndsWith("Variations.json");

        private static bool SourcesNewerThanDatabase()
        {
            if (!Directory.Exists(SourceFolder)) return false;
            if (!File.Exists(DatabasePath)) return true;
            var dbTime = File.GetLastWriteTimeUtc(DatabasePath);
            foreach (var f in Directory.GetFiles(SourceFolder, "*Variations.json"))
                if (File.GetLastWriteTimeUtc(f) > dbTime) return true;
            return false;
        }

        private static bool _running;

        private static void Rebuild(string reason)
        {
            if (_running || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _running = true;
            try
            {
                UnityEngine.Debug.Log($"[BuilderAutoImport] Rebuilding BuilderDatabase ({reason}).");
                BuilderJsonImporter.Import();
            }
            finally { _running = false; }
        }
    }
}
