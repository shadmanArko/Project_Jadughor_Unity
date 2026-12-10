using System;
using System.Collections.Generic;
using ProjectMuseum.Builder;
using UnityEngine;

namespace ProjectMuseum.Data
{
    /// <summary>
    /// What a brand-new game starts with. Port of Godot's <c>Game Data/Starting Data</c>
    /// (museum.json, exhibit.json, artifactStorage.json, time.json), converted to Unity
    /// coordinates and stored as one editable JSON file:
    /// <c>Assets/Resources/GameData/NewGameStartingData.json</c>.
    ///
    /// Godot → Unity cell mapping (both isometric, axes swapped and flipped):
    /// <c>unity.x = -godot.y</c>, <c>unity.y = -godot.x</c>. Godot's base museum was
    /// x -17..0 / y -19..0; Unity's base chunk is x 0..19 / y 0..17.
    ///
    /// Applied by <see cref="MuseumDataModel.InitializeNewGame"/>. Edit the JSON to change the
    /// new-game museum (no code changes needed).
    /// </summary>
    [Serializable]
    public class NewGameStartingData
    {
        public const string ResourcePath = "GameData/NewGameStartingData";

        public string MuseumName = "My Museum";
        public float Money = 1000f;
        public float TicketPrice = 12.5f;
        public int OpeningHour = 9;
        public int ClosingHour = 18;
        public MuseumTimeData Clock = new MuseumTimeData();
        public List<StartingObject> Objects = new List<StartingObject>();
        public List<StartingArtifact> Artifacts = new List<StartingArtifact>();

        [Serializable]
        public class StartingObject
        {
            public BuilderCardType Type = BuilderCardType.Exhibit;
            public string VariationName;
            public int X;
            public int Y;
            public int WidthInTiles = 1;
            public int LengthInTiles = 1;
            public int RotationFrame;
        }

        [Serializable]
        public class StartingArtifact
        {
            public string RawArtifactId;
            public string Condition = "";
            public string Rarity = "";
        }

        /// <summary>Parse the given asset, or the Resources default. Null if neither exists.</summary>
        public static NewGameStartingData Load(TextAsset asset)
        {
            if (asset == null) asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                Debug.LogWarning($"[NewGameStartingData] No starting data (Resources/{ResourcePath}.json) — " +
                                 "new game starts with an empty museum.");
                return null;
            }

            try
            {
                return JsonUtility.FromJson<NewGameStartingData>(asset.text);
            }
            catch (Exception e)
            {
                Debug.LogError($"[NewGameStartingData] '{asset.name}' is not valid JSON: {e.Message}");
                return null;
            }
        }
    }
}
