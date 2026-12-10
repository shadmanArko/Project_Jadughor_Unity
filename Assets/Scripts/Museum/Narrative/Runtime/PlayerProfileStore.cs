using ProjectMuseum.Save;

namespace ProjectMuseum.Narrative
{
    /// <summary>
    /// The PlayerInfo half of the game save (name, gender, tutorial switch, story/tutorial
    /// progress). Thin facade over <see cref="GameSaveService"/>, which keeps PlayerInfo and the
    /// museum in one <c>Saves/save.json</c> like Godot's <c>SaveData</c>.
    /// </summary>
    public static class PlayerProfileStore
    {
        public static string SavePath => GameSaveService.SavePath;

        /// <summary>True when a saved profile exists (a game was started).</summary>
        public static bool Exists => GameSaveService.Load()?.PlayerInfo != null && GameSaveService.HasSave;

        public static void Save(PlayerInfo info) => GameSaveService.SavePlayerInfo(info);

        public static bool TryLoad(out PlayerInfo info)
        {
            info = GameSaveService.Load()?.PlayerInfo;
            return info != null && !string.IsNullOrEmpty(info.Name);
        }

        /// <summary>Removes the whole save (profile and museum) — used by New Game.</summary>
        public static void Delete() => GameSaveService.DeleteSave();
    }
}
