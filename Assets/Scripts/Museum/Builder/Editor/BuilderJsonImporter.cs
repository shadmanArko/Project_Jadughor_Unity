using System.Collections.Generic;
using System.IO;
using ProjectMuseum.Narrative; // JsonHelper
using UnityEditor;
using UnityEngine;

namespace ProjectMuseum.Builder.EditorTools
{
    /// <summary>
    /// Reads the placeable-object JSON (copied from the Godot project into
    /// <c>Assets/GameData/Source/</c>) and writes/refreshes a single
    /// <see cref="BuilderDatabase"/> asset. For each entry it resolves the icon
    /// texture by exact filename in the matching <c>Assets/2D/Museum/&lt;Category&gt;</c>
    /// folder and logs anything it can't find.
    ///
    /// Run from <c>Tools ▸ Project Museum ▸ Import Builder JSON</c>. Flooring has no
    /// JSON here — those cards come from the live tileset at runtime.
    /// </summary>
    public static class BuilderJsonImporter
    {
        private const string SourceFolder = "Assets/GameData/Source";
        private const string OutputFolder = "Assets/GameData";
        private const string AssetPath = OutputFolder + "/BuilderDatabase.asset";
        private const string SpriteRoot = "Assets/2D/Museum";

        [MenuItem("Tools/Project Museum/Import Builder JSON")]
        public static void Import()
        {
            EnsureFolder(OutputFolder);
            BuilderDatabase db = LoadOrCreate(AssetPath);

            int exhibits = 0, shops = 0, others = 0, sanit = 0, walls = 0;

            // Exhibit
            var exList = new List<BuilderDatabase.ExhibitEntry>();
            foreach (var v in Read<ExhibitVariation>("exhibitVariations.json"))
            {
                var icon = ResolveIcon("Exhibits", Pick(v.IconFile, v.VariationName));
                exList.Add(new BuilderDatabase.ExhibitEntry { Data = v, Icon = icon, Frames = Slices(icon, v.NumberOfFrames) });
            }
            db.SetExhibits(exList); exhibits = exList.Count;

            // DecorationShop
            var shopList = new List<BuilderDatabase.DecorationShopEntry>();
            foreach (var v in Read<DecorationShopVariation>("decorationShopVariations.json"))
            {
                var icon = ResolveIcon("DecorationShops", Pick(v.IconFile, v.VariationName));
                shopList.Add(new BuilderDatabase.DecorationShopEntry { Data = v, Icon = icon, Frames = Slices(icon, v.NumberOfFrames) });
            }
            db.SetDecorationShops(shopList); shops = shopList.Count;

            // DecorationOther
            var otherList = new List<BuilderDatabase.DecorationOtherEntry>();
            foreach (var v in Read<DecorationOtherVariation>("decorationOtherVariations.json"))
            {
                var icon = ResolveIcon("DecorationOthers", Pick(v.IconFile, v.VariationName), "Decorations");
                otherList.Add(new BuilderDatabase.DecorationOtherEntry { Data = v, Icon = icon, Frames = Slices(icon, v.NumberOfFrames) });
            }
            db.SetDecorationOthers(otherList); others = otherList.Count;

            // Sanitation (name field is SanitationId)
            var sanitList = new List<BuilderDatabase.SanitationEntry>();
            foreach (var v in Read<SanitationVariation>("sanitationVariations.json"))
            {
                var icon = ResolveIcon("Sanitations", Pick(v.IconFile, v.SanitationId));
                sanitList.Add(new BuilderDatabase.SanitationEntry { Data = v, Icon = icon, Frames = Slices(icon, v.NumberOfFrames) });
            }
            db.SetSanitations(sanitList); sanit = sanitList.Count;

            // Wallpaper
            var wallList = new List<BuilderDatabase.WallpaperEntry>();
            foreach (var v in Read<WallpaperVariation>("wallpaperVariations.json"))
                wallList.Add(new BuilderDatabase.WallpaperEntry
                { Data = v, Icon = ResolveIcon("Wallpapers", v.VariationName) });
            db.SetWallpapers(wallList); walls = wallList.Count;

            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[BuilderJsonImporter] Imported → {AssetPath}: " +
                      $"{exhibits} exhibit(s), {shops} shop(s), {others} other(s), " +
                      $"{sanit} sanitation(s), {walls} wallpaper(s).");
        }

        // ── Helpers ─────────────────────────────────────────────────────

        private static T[] Read<T>(string fileName)
        {
            string path = Path.Combine(SourceFolder, fileName);
            if (!File.Exists(path))
            {
                Debug.LogError($"[BuilderJsonImporter] Source JSON not found: {path}");
                return System.Array.Empty<T>();
            }
            return JsonHelper.FromJsonArray<T>(File.ReadAllText(path));
        }

        /// <summary>
        /// The sheet's imported sprite slices in frame order (name_0, name_1, …) — the exact art
        /// rects the sheet was sliced with. Null unless there's exactly one slice per frame, so
        /// placement falls back to cutting equal-width frames.
        /// </summary>
        private static Sprite[] Slices(Texture2D sheet, int numberOfFrames)
        {
            if (sheet == null) return null;
            var path = AssetDatabase.GetAssetPath(sheet);
            var sprites = new List<Sprite>();
            foreach (var asset in AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
                if (asset is Sprite sp) sprites.Add(sp);
            int frames = Mathf.Max(1, numberOfFrames);
            if (sprites.Count != frames) return null;
            sprites.Sort((a, b) => SliceIndex(a.name).CompareTo(SliceIndex(b.name)));
            return sprites.ToArray();
        }

        private static int SliceIndex(string spriteName)
        {
            int u = spriteName.LastIndexOf('_');
            return u >= 0 && int.TryParse(spriteName.Substring(u + 1), out int i) ? i : 0;
        }

        private static string Pick(string iconFile, string name) =>
            string.IsNullOrWhiteSpace(iconFile) ? name : iconFile;

        /// <summary>
        /// Find a Texture2D whose filename exactly (trimmed, ci) matches name — in the category
        /// folder, then in any <paramref name="fallbackFolders"/> (e.g. benches and the ticket
        /// counter live in Decorations/ but are DecorationOther placeables).
        /// </summary>
        private static Texture2D ResolveIcon(string categoryFolder, string name, params string[] fallbackFolders)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Texture2D found = ResolveIconIn(categoryFolder, name, warnIfMissing: fallbackFolders.Length == 0);
            for (int i = 0; found == null && i < fallbackFolders.Length; i++)
                found = ResolveIconIn(fallbackFolders[i], name, warnIfMissing: i == fallbackFolders.Length - 1);
            return found;
        }

        private static Texture2D ResolveIconIn(string categoryFolder, string name, bool warnIfMissing)
        {
            string folder = $"{SpriteRoot}/{categoryFolder}";
            if (!AssetDatabase.IsValidFolder(folder))
            {
                Debug.LogWarning($"[BuilderJsonImporter] Sprite folder missing: {folder}");
                return null;
            }

            string wanted = name.Trim();
            string[] guids = AssetDatabase.FindAssets($"{wanted} t:Texture2D", new[] { folder });
            var matches = new List<string>();
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path).Trim();
                if (string.Equals(file, wanted, System.StringComparison.OrdinalIgnoreCase))
                    matches.Add(path);
            }

            if (matches.Count == 0)
            {
                if (!warnIfMissing) return null;
                Debug.LogWarning($"[BuilderJsonImporter] No icon '{wanted}' in {folder} — card will use a placeholder.");
                return null;
            }
            if (matches.Count > 1)
                Debug.LogWarning($"[BuilderJsonImporter] Multiple icons named '{wanted}' in {folder}; using {matches[0]}.");

            return AssetDatabase.LoadAssetAtPath<Texture2D>(matches[0]);
        }

        private static BuilderDatabase LoadOrCreate(string assetPath)
        {
            var asset = AssetDatabase.LoadAssetAtPath<BuilderDatabase>(assetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<BuilderDatabase>();
                AssetDatabase.CreateAsset(asset, assetPath);
            }
            return asset;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace("\\", "/");
            string leaf = Path.GetFileName(folder);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
