using System.Collections.Generic;
using UnityEngine;

namespace ProjectMuseum.Builder
{
    /// <summary>
    /// Builds a sprite showing one frame of a horizontal multi-frame sprite sheet
    /// (mirrors Godot's AtlasTexture/Sprite2D.Frame region). Works regardless of the
    /// texture's import "sprite mode" and does NOT require Read/Write to be enabled
    /// (only pixel reads would). Results are cached per (texture, frames, frameIndex, pivot).
    /// </summary>
    public static class BuilderSpriteUtil
    {
        /// <summary>Pivot for world-placed objects: bottom-center, so an object's
        /// base sits ON its tile instead of the tile passing through its middle.</summary>
        public static readonly Vector2 BottomCenterPivot = new Vector2(0.5f, 0f);

        private static readonly Dictionary<(Texture2D, int, int, Vector2), Sprite> _cache = new();

        /// <summary>Frame 0, center-pivoted — used for UI card icons (pivot doesn't affect Image rendering).</summary>
        public static Sprite FirstFrameSprite(Texture2D tex, int numberOfFrames) =>
            FrameSprite(tex, numberOfFrames, 0, new Vector2(0.5f, 0.5f));

        /// <summary>Frame 0 at a given pivot — kept for callers that don't rotate.</summary>
        public static Sprite FirstFrameSprite(Texture2D tex, int numberOfFrames, Vector2 pivot) =>
            FrameSprite(tex, numberOfFrames, 0, pivot);

        /// <summary>
        /// Crop a specific frame (e.g. a rotation state — Godot's Sprite2D.Frame
        /// convention: frame index selects a horizontal slice of the sheet, same
        /// count as NumberOfFrames). Index is clamped/wrapped into range.
        /// </summary>
        public static Sprite FrameSprite(Texture2D tex, int numberOfFrames, int frameIndex, Vector2 pivot)
        {
            if (tex == null) return null;

            int frames = Mathf.Max(1, numberOfFrames);
            int index = ((frameIndex % frames) + frames) % frames; // safe for any int, incl. negative

            var key = (tex, frames, index, pivot);
            if (_cache.TryGetValue(key, out Sprite cached) && cached != null)
                return cached;

            float frameWidth = tex.width / (float)frames;
            var rect = new Rect(frameWidth * index, 0f, frameWidth, tex.height);
            var sprite = Sprite.Create(tex, rect, pivot, 100f);
            _cache[key] = sprite;
            return sprite;
        }

        private static readonly Dictionary<(Sprite, int, int), Sprite> _sliceCache = new();

        /// <summary>
        /// The sprite to place for one rotation frame. Uses the sheet's imported slice when there is
        /// one per frame — its exact art rect, so a sheet with transparent margins (BasicExhibit1x1:
        /// 32 px art in 36 px frames) isn't shrunk — with the pivot set so the FRAME's bottom-centre
        /// sits on the tile, exactly where an equal-width cut put it. Falls back to that cut otherwise.
        /// </summary>
        public static Sprite PlacementFrame(Texture2D tex, Sprite[] slices, int numberOfFrames, int frameIndex)
        {
            int frames = Mathf.Max(1, numberOfFrames);
            if (slices == null || slices.Length != frames)
                return FrameSprite(tex, numberOfFrames, frameIndex, BottomCenterPivot);

            int index = ((frameIndex % frames) + frames) % frames;
            Sprite slice = slices[index];
            if (slice == null || slice.texture == null)
                return FrameSprite(tex, numberOfFrames, frameIndex, BottomCenterPivot);

            var key = (slice, frames, index);
            if (_sliceCache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            Rect r = slice.textureRect;
            float frameWidth = slice.texture.width / (float)frames;
            float frameCentreX = frameWidth * (index + 0.5f);
            var pivot = new Vector2((frameCentreX - r.x) / r.width, -r.y / r.height);
            Sprite sprite = Sprite.Create(slice.texture, r, pivot, 100f);
            _sliceCache[key] = sprite;
            return sprite;
        }
    }
}
