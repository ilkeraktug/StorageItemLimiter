using System.Collections.Generic;
using RimWorld;
using StorageItemLimiterMod.Source.Trackers.CopyTrackers;
using Verse;

namespace StorageItemLimiterMod.Source.Trackers.LimitTrackers;

/// <summary>
/// In-memory limit tables of the game that is currently running. They are emptied whenever a game is created or
/// loaded (<see cref="GameComponent_StorageLimits"/>), so limits never carry over from one game to another.
/// </summary>
public static class StorageLimitTracker
{
    /// <summary>Stockpile limits by zone ID. Zone IDs are unique per game (not per map), and a gravship keeps them.
    /// Saved with the game by <see cref="GameComponent_StorageLimits"/>.</summary>
    public static Dictionary<int, StorageLimitDictionary> ThingLimitsByZone = new();

    /// <summary>Shelf/building limits by object. Saved inside each building (also when it is minified or in a gravship).</summary>
    public static Dictionary<Building_Storage, StorageLimitDictionary> ThingLimitsByStorage = new();

    public static void ResetForNewGame()
    {
        ThingLimitsByZone = new Dictionary<int, StorageLimitDictionary>();
        ThingLimitsByStorage = new Dictionary<Building_Storage, StorageLimitDictionary>();
        StorageCopyTracker.StorageGizmoSettings = new Dictionary<StorageSettings, StorageGizmoSettings>();
        StorageCopyTracker.LastCopiedObject = null;
    }
}

public class StorageLimitDictionary : IExposable
{
    public Dictionary<string, int> m_DataHolder;

    public StorageLimitDictionary()
    {
        m_DataHolder = new Dictionary<string, int>();
    }

    public StorageLimitDictionary(Dictionary<string, int> otherDictionary)
    {
        m_DataHolder = otherDictionary;
    }

    /// <summary>An independent copy (pasting must never share one table between two storages).</summary>
    public StorageLimitDictionary Copy() => new(new Dictionary<string, int>(m_DataHolder ?? new Dictionary<string, int>()));

    public void ExposeData()
    {
        Scribe_Collections.Look(ref m_DataHolder, "limits", LookMode.Value, LookMode.Value);
        if (Scribe.mode == LoadSaveMode.LoadingVars) m_DataHolder ??= new Dictionary<string, int>();
    }
}

/// <summary>
/// Owns the stockpile limit table of one game: resets the static tables when a game is created/loaded and saves
/// stockpile limits with the game. Because the table is per game and keyed by the game-wide zone ID, limits survive
/// gravship flights (stockpiles are deleted at takeoff and recreated with the same ID on landing, possibly on
/// another map, possibly after a save while in flight).
/// </summary>
public class GameComponent_StorageLimits : GameComponent
{
    public GameComponent_StorageLimits(Game game)
    {
        // Runs when a Game object is constructed: new game and before a save's maps are loaded.
        StorageLimitTracker.ResetForNewGame();
    }

    public override void ExposeData()
    {
        Dictionary<int, StorageLimitDictionary> zones = null;
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            zones = new Dictionary<int, StorageLimitDictionary>();
            foreach (KeyValuePair<int, StorageLimitDictionary> entry in StorageLimitTracker.ThingLimitsByZone)
                if (entry.Value?.m_DataHolder != null && entry.Value.m_DataHolder.Count > 0)
                    zones.Add(entry.Key, entry.Value);
        }

        Scribe_Collections.Look(ref zones, "zoneLimits", LookMode.Value, LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.LoadingVars && zones != null)
            foreach (KeyValuePair<int, StorageLimitDictionary> entry in zones)
                StorageLimitTracker.ThingLimitsByZone[entry.Key] = entry.Value;
    }
}
