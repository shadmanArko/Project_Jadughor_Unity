using System.Collections.Generic;
using System.IO;
using Museum.Artifacts.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectMuseum.Builder.EditorTools
{
    /// <summary>
    /// Applies the "New Exhibit Editor UI" art (Assets/2D/UI/Museum Ui/New Exhibit Editor UI) to the
    /// exhibit editor prefabs, laid out from the mockup "inventory UI.png" inside the old window size (see KX/KY)
    /// The behaviour (ExhibitEditorUI / ArtifactCard / ArtifactSlot / ArtifactTagChip) is
    /// unchanged — only visuals are rebuilt and the same fields re-wired, plus the new header,
    /// Move / Delete / Glass and tab/search fields.
    ///
    /// Kept as-is: prefab GUIDs (scene + references keep working), the canvas root, the
    /// ExhibitEditor object, Dimmer and Drag Layer. Rebuilt: "Window", and the insides of the card,
    /// slot and tag-chip prefabs. After it runs the prefabs are ordinary prefabs — tweak by hand.
    ///
    /// Runs once automatically (per machine) and from Tools ▸ Project Museum ▸ Exhibit Editor ▸
    /// Apply New UI Skin. Running it again rebuilds from scratch (hand tweaks to those parts are lost).
    /// </summary>
    [InitializeOnLoad]
    public static class ExhibitEditorSkinTool
    {
        // The window keeps the size the old editor had: 843.75×500 inside Panel (which the Museum
        // scene scales 1.5× → ~1266×750 on screen). The mockup (273×186) is mapped into that box,
        // so one art pixel is KX wide and KY tall. Bordered art is 9-sliced with the same border
        // scale on both axes (KY), so frames stay even and only flat interiors stretch.
        // Uniform scale (no stretching): the old window's HEIGHT (500) sets the art scale and the
        // width follows the art's own 273:186 proportions.
        private const float WindowHeight = 500f;
        private const float KY = WindowHeight / 186f, KX = KY;
        private const float WindowWidth = 273f * KX;
        private const float OutlinePx = 1.5f; // group outline thickness, in art pixels
        private const float FontScale = KY / 4f; // font sizes below were authored for 4 px per art pixel
        private const string ArtFolder = "Assets/2D/UI/Museum Ui/New Exhibit Editor UI";
        private const string PrefabFolder = "Assets/Prefabs/Exhibit Editor";
        private const string CanvasPrefab = PrefabFolder + "/Exhibit Editor Canvas.prefab";
        private const string CardPrefab = PrefabFolder + "/ArtifactCard.prefab";
        private const string SlotPrefab = PrefabFolder + "/ArtifactSlot.prefab";
        private const string ChipPrefab = PrefabFolder + "/Tag Chip.prefab";
        private const string AutoRunKey = "ProjectMuseum.ExhibitEditorSkin.v4"; // v4: card/chip text fits its box

        // 9-slice borders (left, bottom, right, top) in art pixels — only for pieces that stretch.
        private static readonly Dictionary<string, Vector4> Borders = new Dictionary<string, Vector4>
        {
            { "inside_box", new Vector4(4, 4, 4, 4) },        // grid cell
            { "info_box_1", new Vector4(3, 3, 3, 3) },        // card icon box
            { "info_box_2", new Vector4(2, 2, 2, 2) },        // card name bar
            { "info_box_3", new Vector4(2, 2, 2, 2) },        // tag chip
            { "info_box_4", new Vector4(3, 3, 3, 3) },        // card pill
            { "bg_1", new Vector4(4, 4, 4, 4) },
            { "bg_2", new Vector4(4, 4, 4, 4) },
            { "header", new Vector4(6, 4, 6, 4) },
            { "inside_box_header", new Vector4(5, 5, 5, 5) },
            { "bellow_box", new Vector4(3, 3, 3, 3) },
            { "on_button_outline", new Vector4(4, 4, 4, 4) },
            { "serach_bar_1", new Vector4(3, 3, 3, 3) },
            { "serach_bar_2", new Vector4(3, 3, 3, 3) },
            { "scroll_bar", new Vector4(0, 3, 0, 3) },
        };

        // Small icons keep their aspect instead of stretching with KX ≠ KY.
        private static readonly HashSet<string> Icons = new HashSet<string>
        {
            "cancel", "serach", "scroll_button", "on_button", "off_button"
        };

        private static readonly Color Cream = new Color(0.996f, 0.953f, 0.886f);
        private static readonly Color Brown = new Color(0.36f, 0.18f, 0.10f);
        private static readonly Color Orange = new Color(0.80f, 0.40f, 0.16f);

        private static TMP_FontAsset _font;
        private static Dictionary<string, Sprite> _art;

        static ExhibitEditorSkinTool()
        {
            EditorApplication.delayCall += TryAutoApply;
            // Prefabs can't be rebuilt in Play mode; with fast enter-play (no domain reload) this
            // class isn't reloaded afterwards, so retry when the editor is back in Edit mode.
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += TryAutoApply;
            };
        }

        private static void TryAutoApply()
        {
            var key = AutoRunKey + "@" + Application.dataPath;
            if (EditorPrefs.GetBool(key) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(CanvasPrefab) || !Directory.Exists(ArtFolder)) return;
            EditorPrefs.SetBool(key, true);
            Debug.Log("[ExhibitEditorSkinTool] Applying the new exhibit editor UI skin (one-time).");
            Apply();
        }

        [MenuItem("Tools/Project Museum/Exhibit Editor/Apply New UI Skin")]
        public static void Apply()
        {
            ConfigureArtImport();
            LoadArt();
            _font = FindFont();

            var chip = SkinTagChip();
            SkinCard(chip);
            SkinSlot();
            SkinCanvas();

            AssetDatabase.SaveAssets();
            Debug.Log("[ExhibitEditorSkinTool] Exhibit editor prefabs re-skinned from " + ArtFolder);
        }

        // ── Art import ─────────────────────────────────────────────────────

        private static void ConfigureArtImport()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ArtFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                var name = Path.GetFileNameWithoutExtension(path);

                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.filterMode = FilterMode.Point;
                ti.mipmapEnabled = false;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.alphaIsTransparency = true;
                ti.spritePixelsPerUnit = 100;
                var settings = new TextureImporterSettings();
                ti.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect; // required for 9-slicing
                settings.spriteAlignment = (int)SpriteAlignment.Center;
                ti.SetTextureSettings(settings);
                ti.spriteBorder = Borders.TryGetValue(name, out var b) ? b : Vector4.zero;
                ti.SaveAndReimport();
            }
        }

        private static void LoadArt()
        {
            _art = new Dictionary<string, Sprite>();
            foreach (var guid in AssetDatabase.FindAssets("t:Sprite", new[] { ArtFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite != null) _art[Path.GetFileNameWithoutExtension(path)] = sprite;
            }
        }

        private static Sprite Art(string name)
        {
            if (_art.TryGetValue(name, out var s)) return s;
            Debug.LogWarning($"[ExhibitEditorSkinTool] Missing sprite '{name}' in {ArtFolder}.");
            return null;
        }

        private static TMP_FontAsset FindFont()
        {
            // Reuse whatever font the current card uses, so the editor matches the rest of the UI.
            var card = AssetDatabase.LoadAssetAtPath<GameObject>(CardPrefab);
            var label = card != null ? card.GetComponentInChildren<TMP_Text>(true) : null;
            return label != null && label.font != null ? label.font : TMP_Settings.defaultFontAsset;
        }

        // ── Tag chip (info_box_3) ──────────────────────────────────────────

        private static ArtifactTagChip SkinTagChip()
        {
            var root = PrefabUtility.LoadPrefabContents(ChipPrefab);
            try
            {
                var img = Get<Image>(root);
                SetImage(img, Art("info_box_3"), sliced: true);

                var hlg = Get<HorizontalLayoutGroup>(root);
                hlg.padding = new RectOffset(Mathf.RoundToInt(2 * KX), Mathf.RoundToInt(2 * KX), 0, 0);
                hlg.childAlignment = TextAnchor.MiddleCenter;
                hlg.childControlWidth = hlg.childControlHeight = true;
                hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;

                var text = root.GetComponentInChildren<TextMeshProUGUI>(true);
                if (text != null) StyleText(text, 13, Brown, TextAlignmentOptions.Center);

                var le = Get<LayoutElement>(root);
                le.minWidth = 17 * KX;
                le.minHeight = le.preferredHeight = 6 * KY;

                PrefabUtility.SaveAsPrefabAsset(root, ChipPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return AssetDatabase.LoadAssetAtPath<GameObject>(ChipPrefab).GetComponent<ArtifactTagChip>();
        }

        // ── Storage card (info_box_1..4) ───────────────────────────────────
        // Card-local mockup coords: origin = info_box_1 at (4,45); card 93×27.

        private static void SkinCard(ArtifactTagChip chipPrefab)
        {
            var root = PrefabUtility.LoadPrefabContents(CardPrefab);
            try
            {
                var card = root.GetComponent<ArtifactCard>();
                Object.DestroyImmediate(root.GetComponent<HorizontalLayoutGroup>());
                ClearChildren(root.transform);

                var rt = (RectTransform)root.transform;
                rt.sizeDelta = new Vector2(93 * KX, 27 * KY);
                var hit = Get<Image>(root); // keeps the whole card draggable
                hit.sprite = null;
                hit.color = new Color(1, 1, 1, 0);
                hit.raycastTarget = true;
                var le = Get<LayoutElement>(root);
                le.minWidth = le.preferredWidth = 93 * KX;
                le.minHeight = le.preferredHeight = 27 * KY;

                var iconBox = Node("Icon Box", root.transform, 0, 0, 27, 27);
                SetImage(iconBox.gameObject.AddComponent<Image>(), Art("info_box_1"), false, raycast: false);
                var icon = Node("Icon", iconBox, 3, 3, 21, 21).gameObject.AddComponent<Image>();
                icon.preserveAspect = true;
                icon.raycastTarget = false;

                var nameBar = Node("Name Bar", root.transform, 28, 1, 65, 10);
                SetImage(nameBar.gameObject.AddComponent<Image>(), Art("info_box_2"), false, raycast: false);
                var name = Label("Name", nameBar, "Artifact", 18, Brown, TextAlignmentOptions.Left, 1);

                var tags = Node("Tags", root.transform, 29, 12, 64, 6);
                tags.gameObject.AddComponent<RectMask2D>();
                var tagLayout = tags.gameObject.AddComponent<HorizontalLayoutGroup>();
                tagLayout.spacing = 1 * KX;
                tagLayout.childAlignment = TextAnchor.MiddleLeft;
                tagLayout.childControlWidth = tagLayout.childControlHeight = true;
                tagLayout.childForceExpandWidth = tagLayout.childForceExpandHeight = false;

                var pill = Node("Detail Pill", root.transform, 29, 19, 28, 8);
                SetImage(pill.gameObject.AddComponent<Image>(), Art("info_box_4"), false, raycast: false);
                var detail = Label("Detail", pill, "", 14, Cream, TextAlignmentOptions.Center, 1);

                var so = new SerializedObject(card);
                so.FindProperty("icon").objectReferenceValue = icon;
                so.FindProperty("nameLabel").objectReferenceValue = name;
                so.FindProperty("detailLabel").objectReferenceValue = detail;
                so.FindProperty("tagContainer").objectReferenceValue = tags;
                so.FindProperty("tagChipPrefab").objectReferenceValue = chipPrefab;
                so.FindProperty("tagsLabel").objectReferenceValue = null;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, CardPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ── Grid cell (inside_box) ─────────────────────────────────────────

        private static void SkinSlot()
        {
            var root = PrefabUtility.LoadPrefabContents(SlotPrefab);
            try
            {
                var slot = root.GetComponent<ArtifactSlot>();
                ClearChildren(root.transform);
                ((RectTransform)root.transform).sizeDelta = new Vector2(39 * KX, 28 * KY);

                var bg = Get<Image>(root);
                SetImage(bg, Art("inside_box"), sliced: true);
                bg.raycastTarget = true;

                var icon = Stretch("Icon", root.transform, 4 * KY).gameObject.AddComponent<Image>();
                icon.preserveAspect = true;
                icon.raycastTarget = false;

                // Thin group-outline strips (coloured by ExhibitEditorUI while dragging).
                float t = OutlinePx * KY;
                var top = Strip("BorderTop", root.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -t), Vector2.zero);
                var bottom = Strip("BorderBottom", root.transform, Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, t));
                var left = Strip("BorderLeft", root.transform, Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(t, 0));
                var right = Strip("BorderRight", root.transform, new Vector2(1, 0), Vector2.one, new Vector2(-t, 0), Vector2.zero);

                var so = new SerializedObject(slot);
                so.FindProperty("background").objectReferenceValue = bg;
                so.FindProperty("icon").objectReferenceValue = icon;
                so.FindProperty("borderTop").objectReferenceValue = top;
                so.FindProperty("borderBottom").objectReferenceValue = bottom;
                so.FindProperty("borderLeft").objectReferenceValue = left;
                so.FindProperty("borderRight").objectReferenceValue = right;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, SlotPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ── Canvas / window ────────────────────────────────────────────────

        private static void SkinCanvas()
        {
            var root = PrefabUtility.LoadPrefabContents(CanvasPrefab);
            try
            {
                var ui = root.GetComponentInChildren<ExhibitEditorUI>(true);
                var oldWindow = FindDeep(root.transform, "Window");
                var panel = oldWindow != null ? oldWindow.parent : ui.transform;
                int index = oldWindow != null ? oldWindow.GetSiblingIndex() : panel.childCount;
                if (oldWindow != null) Object.DestroyImmediate(oldWindow.gameObject);

                // Window: the mockup's 273×186, centred.
                var window = new GameObject("Window", typeof(RectTransform)).GetComponent<RectTransform>();
                window.SetParent(panel, false);
                window.SetSiblingIndex(index);
                window.anchorMin = window.anchorMax = window.pivot = new Vector2(0.5f, 0.5f);
                window.sizeDelta = new Vector2(WindowWidth, WindowHeight);
                window.anchoredPosition = Vector2.zero;
                window.localScale = Vector3.one;
                var w = window.transform;

                // Header + close
                var header = Node("Header", w, 2, 0, 270, 21);
                SetImage(header.gameObject.AddComponent<Image>(), Art("header"), false);
                Label("Title", header, "Exhibit Editor", 36, Cream, TextAlignmentOptions.Left, 6);
                var close = Node("Close Button", w, 256, 3, 10, 10);
                var closeImg = close.gameObject.AddComponent<Image>();
                SetImage(closeImg, Art("cancel"), false);
                var closeBtn = close.gameObject.AddComponent<Button>();
                closeBtn.targetGraphic = closeImg;

                // Tabs + search (left, above the storage list)
                var tabAll = TextButton("Tab All", w, 2, 22, 52, 10, Art("serach_bar_1"), "All", 20, Cream);
                var tabFits = TextButton("Tab Fits", w, 53, 22, 52, 10, Art("serach_bar_1"), "Fits Here", 20, Cream);
                var search = SearchField(w);

                // Exhibit name (right, above the grid)
                var nameHeader = Node("Exhibit Name", w, 109, 22, 163, 19);
                SetImage(nameHeader.gameObject.AddComponent<Image>(), Art("inside_box_header"), false);
                var exhibitName = Label("Name", nameHeader, "Exhibit", 30, Brown, TextAlignmentOptions.Center, 4);

                // Storage list
                var left = Node("Left Panel", w, 0, 41, 107, 145);
                SetImage(left.gameObject.AddComponent<Image>(), Art("bg_2"), false);
                var scroll = left.gameObject.AddComponent<ScrollRect>();
                var viewport = Node("Viewport", left, 2, 2, 96, 141); // (2,43)
                viewport.gameObject.AddComponent<RectMask2D>();
                var vpImg = viewport.gameObject.AddComponent<Image>();
                vpImg.color = new Color(1, 1, 1, 0); // catches wheel/drag over empty space
                var content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
                content.SetParent(viewport, false);
                content.anchorMin = new Vector2(0, 1);
                content.anchorMax = new Vector2(1, 1);
                content.pivot = new Vector2(0, 1);
                content.anchoredPosition = Vector2.zero;
                content.sizeDelta = Vector2.zero;
                var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
                vlg.padding = new RectOffset(Mathf.RoundToInt(2 * KX), 0, Mathf.RoundToInt(2 * KY), Mathf.RoundToInt(2 * KY)); // cards start at (4,45)
                vlg.spacing = 3 * KY;                                  // 30 px pitch − 27 px card
                vlg.childAlignment = TextAnchor.UpperLeft;
                vlg.childControlWidth = vlg.childControlHeight = false;
                vlg.childForceExpandWidth = vlg.childForceExpandHeight = false;
                var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
                fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var track = Node("Scrollbar", w, 99, 46, 4, 136);
                SetImage(track.gameObject.AddComponent<Image>(), Art("scroll_bar"), false);
                var bar = track.gameObject.AddComponent<Scrollbar>();
                bar.direction = Scrollbar.Direction.BottomToTop;
                var sliding = Stretch("Sliding Area", track, 0);
                var handle = Stretch("Handle", sliding, 0);
                var knob = new GameObject("Knob", typeof(RectTransform)).GetComponent<RectTransform>();
                knob.SetParent(handle, false);
                knob.anchorMin = knob.anchorMax = knob.pivot = new Vector2(0.5f, 0.5f);
                knob.sizeDelta = new Vector2(6 * KX, 7 * KY);
                var knobImg = knob.gameObject.AddComponent<Image>();
                SetImage(knobImg, Art("scroll_button"), false);
                bar.handleRect = handle;
                bar.targetGraphic = knobImg;

                scroll.content = content;
                scroll.viewport = viewport;
                scroll.horizontal = false;
                scroll.vertical = true;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = 30f;
                scroll.verticalScrollbar = bar;
                scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

                // Exhibit grid
                var right = Node("Right Panel", w, 108, 41, 165, 145);
                SetImage(right.gameObject.AddComponent<Image>(), Art("bg_1"), false);
                var gridArea = Node("Grid Area", w, 111, 46, 159, 115);
                var gridContent = Stretch("Grid Content", gridArea, 0);
                var grid = gridContent.gameObject.AddComponent<GridLayoutGroup>();
                grid.cellSize = new Vector2(39 * KX, 28 * KY);
                grid.spacing = new Vector2(1 * KX, 1 * KY);
                grid.childAlignment = TextAnchor.MiddleCenter;
                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                grid.constraintCount = 4;

                // Bottom: Move, Delete, Glass toggle
                var move = TextButton("Move Button", w, 112, 170, 39, 12, Art("bellow_box"), "Move", 22, Brown);
                var delete = TextButton("Delete Button", w, 152, 170, 39, 12, Art("bellow_box"), "Delete", 22, Brown);
                var glass = Node("Glass Toggle", w, 217, 171, 51, 12);
                var glassImg = glass.gameObject.AddComponent<Image>();
                SetImage(glassImg, Art("on_button_outline"), false);
                var glassBtn = glass.gameObject.AddComponent<Button>();
                glassBtn.targetGraphic = glassImg;
                var glassLabel = Node("Label", glass, 2, 0, 26, 12);
                StyleText(AddText(glassLabel, "Glass"), 20, Orange, TextAlignmentOptions.Center);
                var sw = Node("Switch", glass, 28, 2, 21, 8);
                var swImg = sw.gameObject.AddComponent<Image>();
                SetImage(swImg, Art("on_button"), false, raycast: false);

                // Wire ExhibitEditorUI — same fields as before, plus the new ones.
                var so = new SerializedObject(ui);
                Set(so, "closeButton", closeBtn);
                Set(so, "storageContent", content);
                Set(so, "slotGridContent", gridContent);
                Set(so, "slotGrid", grid);
                Set(so, "exhibitNameLabel", exhibitName);
                Set(so, "moveButton", move);
                Set(so, "deleteButton", delete);
                Set(so, "glassToggleButton", glassBtn);
                Set(so, "glassSwitchImage", swImg);
                Set(so, "glassOnSprite", Art("on_button"));
                Set(so, "glassOffSprite", Art("off_button"));
                Set(so, "searchField", search);
                Set(so, "tabAllButton", tabAll);
                Set(so, "tabFitsButton", tabFits);
                Set(so, "gridArea", gridArea);
                // Cells keep the mockup size for every exhibit: a 1×1 exhibit's 2×2 grid is
                // centred, not stretched to fill the 4×4 area.
                so.FindProperty("fitCellsToArea").boolValue = false;
                // The cell art has its own border, so tint softly and keep idle lines invisible.
                SetColor(so, "emptyColor", Color.white);
                SetColor(so, "occupiedColor", new Color(1f, 0.86f, 0.70f, 1f));
                SetColor(so, "availableColor", new Color(0.82f, 1f, 0.78f, 1f));
                SetColor(so, "lineDefaultColor", new Color(0, 0, 0, 0));
                // Dark outline around each group of cells the grabbed artifact would take; no lines
                // between cells of the same group, so every group reads as one block.
                SetColor(so, "availablePerimeterColor", new Color(0.20f, 0.09f, 0.05f, 1f));
                SetColor(so, "availableInnerColor", new Color(0, 0, 0, 0));
                SetColor(so, "unavailablePerimeterColor", new Color(0.20f, 0.09f, 0.05f, 0.45f));
                SetColor(so, "unavailableInnerColor", new Color(0, 0, 0, 0));
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, CanvasPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static TMP_InputField SearchField(Transform w)
        {
            var bar = Node("Search", w, 1, 31, 105, 10);
            var img = bar.gameObject.AddComponent<Image>();
            SetImage(img, Art("serach_bar_2"), false);
            var field = bar.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = img;

            var area = Node("Text Area", bar, 3, 0, 92, 10);
            area.gameObject.AddComponent<RectMask2D>();
            var placeholder = AddText(Stretch("Placeholder", area, 0), "Search...");
            StyleText(placeholder, 20, new Color(Brown.r, Brown.g, Brown.b, 0.5f), TextAlignmentOptions.Left);
            var text = AddText(Stretch("Text", area, 0), "");
            StyleText(text, 20, Brown, TextAlignmentOptions.Left);

            var glass = Node("Magnifier", w, 96, 34, 5, 5);
            SetImage(glass.gameObject.AddComponent<Image>(), Art("serach"), false, raycast: false);

            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = placeholder;
            field.fontAsset = _font;
            field.pointSize = 20;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.customCaretColor = true;
            field.caretColor = Brown;
            return field;
        }

        // ── Building helpers ───────────────────────────────────────────────

        /// <summary>A child placed at mockup pixel coords (top-left origin), relative to the parent.</summary>
        private static RectTransform Node(string name, Transform parent, float x, float y, float w, float h)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x * KX, -y * KY);
            rt.sizeDelta = new Vector2(w * KX, h * KY);
            return rt;
        }

        private static RectTransform Stretch(string name, Transform parent, float inset)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
            return rt;
        }

        private static Image Strip(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.offsetMin = oMin;
            rt.offsetMax = oMax;
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(0, 0, 0, 0);
            img.raycastTarget = false;
            return img;
        }

        private static void SetImage(Image img, Sprite sprite, bool sliced, bool raycast = true)
        {
            img.sprite = sprite;
            img.color = Color.white;
            img.raycastTarget = raycast;
            bool hasBorder = sprite != null && sprite.border != Vector4.zero;
            img.type = sliced || hasBorder ? Image.Type.Sliced : Image.Type.Simple;
            img.fillCenter = true;
            img.pixelsPerUnitMultiplier = 1f / KY; // borders drawn at KY per art pixel on both axes
            img.preserveAspect = sprite != null && Icons.Contains(sprite.name);
        }

        private static Button TextButton(string name, Transform parent, float x, float y, float w, float h,
            Sprite sprite, string text, float size, Color color)
        {
            var rt = Node(name, parent, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            SetImage(img, sprite, false);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            Label("Label", rt, text, size, color, TextAlignmentOptions.Center, 1);
            return b;
        }

        private static TMP_Text Label(string name, Transform parent, string text, float size, Color color,
            TextAlignmentOptions align, float insetArtPx)
        {
            var t = AddText(Stretch(name, parent, insetArtPx * KY), text);
            StyleText(t, size, color, align);
            return t;
        }

        private static TextMeshProUGUI AddText(RectTransform rt, string text)
        {
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = text;
            return t;
        }

        private static void StyleText(TMP_Text t, float size, Color color, TextAlignmentOptions align)
        {
            if (_font != null) t.font = _font;
            // Shrink to fit the box (the pixel font's line height overflows these short bars at
            // full size, and an overflowing Ellipsis label renders NOTHING). Truncate rather than
            // Ellipsis: the font has no '…' glyph.
            t.enableAutoSizing = true;
            t.fontSizeMax = size * FontScale;
            t.fontSizeMin = Mathf.Max(6f, size * FontScale * 0.55f);
            t.fontSize = t.fontSizeMax;
            t.margin = Vector4.zero;
            t.color = color;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Truncate;
            t.raycastTarget = false;
        }

        private static T Get<T>(GameObject go) where T : Component =>
            go.GetComponent<T>() != null ? go.GetComponent<T>() : go.AddComponent<T>();

        private static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) Object.DestroyImmediate(t.GetChild(i).gameObject);
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var found = FindDeep(c, name);
                if (found != null) return found;
            }
            return null;
        }

        private static void Set(SerializedObject so, string field, Object value)
        {
            var p = so.FindProperty(field);
            if (p != null) p.objectReferenceValue = value;
            else Debug.LogWarning($"[ExhibitEditorSkinTool] ExhibitEditorUI has no field '{field}'.");
        }

        private static void SetColor(SerializedObject so, string field, Color c)
        {
            var p = so.FindProperty(field);
            if (p != null) p.colorValue = c;
        }
    }
}
