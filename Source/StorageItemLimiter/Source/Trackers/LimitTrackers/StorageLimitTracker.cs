using System.Collections.Generic;
using RimWorld;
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
        Helpers.LimitsClipboard.Clear();
        Helpers.LimitEngine.ResetForNewGame();
    }
}

public class StorageLimitDictionary : IExposable
{
    /// <summary>Every limit as a number of items, by item defName. For a limit set in stacks this is what it came to
    /// when it was set or last saved (all an older version of the mod knows about); read limits through
    /// <see cref="TryGetLimit"/>, which uses the item's stack size of right now.</summary>
    public Dictionary<string, int> m_DataHolder;

    /// <summary>The limits the player set in stacks: defName -> number of stacks. Each also has an entry in
    /// <see cref="m_DataHolder"/>.</summary>
    public Dictionary<string, int> m_Stacks = new();

    public StorageLimitDictionary()
    {
        m_DataHolder = new Dictionary<string, int>();
    }

    public StorageLimitDictionary(Dictionary<string, int> otherDictionary)
    {
        m_DataHolder = otherDictionary;
    }

    /// <summary>An independent copy (pasting must never share one table between two storages).</summary>
    public StorageLimitDictionary Copy() => new(new Dictionary<string, int>(m_DataHolder ?? new Dictionary<string, int>()))
    {
        m_Stacks = new Dictionary<string, int>(m_Stacks),
    };

    /// <summary>The limit in items. One set in stacks follows the item's stack size, also when a mod changes it.</summary>
    public bool TryGetLimit(string key, out int items)
    {
        items = int.MaxValue;
        if (m_DataHolder == null || !m_DataHolder.TryGetValue(key, out items)) return false;
        if (m_Stacks.Count > 0 && m_Stacks.TryGetValue(key, out int stacks) && DefDatabase<ThingDef>.GetNamedSilentFail(key) is { } def)
            items = Helpers.LimitSystemHelper.ItemsIn(def, stacks);
        return true;
    }

    /// <summary>Sets a limit as a number of items, or of stacks when <paramref name="inStacks"/>.</summary>
    public void Set(string key, int limit, bool inStacks)
    {
        m_DataHolder ??= new Dictionary<string, int>();
        if (inStacks) m_Stacks[key] = limit;
        else m_Stacks.Remove(key);
        // An item whose mod is gone (pasted limits): stays in stacks, for when the mod comes back.
        ThingDef def = inStacks ? DefDatabase<ThingDef>.GetNamedSilentFail(key) : null;
        m_DataHolder[key] = def == null ? limit : Helpers.LimitSystemHelper.ItemsIn(def, limit);
    }

    public void Remove(string key)
    {
        m_DataHolder?.Remove(key);
        m_Stacks.Remove(key);
    }

    public void ExposeData()
    {
        RefreshItemNumbers();
        Scribe_Collections.Look(ref m_DataHolder, "limits", LookMode.Value, LookMode.Value);
        if (Scribe.mode == LoadSaveMode.LoadingVars) m_DataHolder ??= new Dictionary<string, int>();
        ExposeStacks("stacks");
    }

    /// <summary>Before saving: the item number of a limit set in stacks may be from another stack size.</summary>
    public void RefreshItemNumbers()
    {
        if (Scribe.mode != LoadSaveMode.Saving || m_DataHolder == null) return;
        foreach (string key in new List<string>(m_Stacks.Keys))
            if (TryGetLimit(key, out int items)) m_DataHolder[key] = items;
    }

    /// <summary>Saves/loads which limits are in stacks, in a node of its own that older versions of the mod ignore
    /// (they read the item numbers). Left out when there are none. Call after <see cref="m_DataHolder"/>.</summary>
    public void ExposeStacks(string label)
    {
        if (Scribe.mode == LoadSaveMode.Saving && m_Stacks.Count == 0) return;
        Scribe_Collections.Look(ref m_Stacks, label, LookMode.Value, LookMode.Value);
        m_Stacks ??= new Dictionary<string, int>();
        if (Scribe.mode == LoadSaveMode.LoadingVars)
            m_Stacks.RemoveAll(e => e.Value < 0 || m_DataHolder == null || !m_DataHolder.ContainsKey(e.Key));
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
