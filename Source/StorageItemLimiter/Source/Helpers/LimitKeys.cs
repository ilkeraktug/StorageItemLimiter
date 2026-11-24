using System;
using System.Collections.Generic;
using Verse;

namespace StorageItemLimiterMod.Source.Helpers;

/// <summary>
/// Limits are stored per item type under the item's defName (e.g. "Steel", "Gun_AssaultRifle"), which is the
/// same in every language. Older versions stored the translated label ("Steel", "Assault rifle", "Beef");
/// <see cref="ConvertLegacyKeys"/> turns those into defNames when such a save is loaded.
/// </summary>
public static class LimitKeys
{
	public static string Of(ThingDef def) => def.defName;

	private static Dictionary<string, string> labelToDefName;

	/// <summary>
	/// Re-keys a limit dictionary loaded from a save. Keys that already are defNames stay; translated labels
	/// (current language) become the matching defName; anything else is kept unchanged.
	/// </summary>
	public static Dictionary<string, int> ConvertLegacyKeys(Dictionary<string, int> limits)
	{
		if (limits == null || limits.Count == 0) return limits ?? new Dictionary<string, int>();

		Dictionary<string, int> converted = null;
		foreach (KeyValuePair<string, int> entry in limits)
		{
			if (entry.Key == null || DefDatabase<ThingDef>.GetNamedSilentFail(entry.Key) != null) continue;
			if (!LabelMap().TryGetValue(entry.Key, out string defName)) continue;
			converted ??= new Dictionary<string, int>(limits);
			converted.Remove(entry.Key);
			if (!converted.ContainsKey(defName)) converted.Add(defName, entry.Value);
		}
		return converted ?? limits;
	}

	private static Dictionary<string, string> LabelMap()
	{
		if (labelToDefName != null) return labelToDefName;
		labelToDefName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		// Storable items first, so a label shared with e.g. a building resolves to the item the player limited.
		foreach (bool storable in new[] { true, false })
			foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
			{
				if (def.EverStorable(false) != storable || def.label.NullOrEmpty()) continue;
				string label = def.LabelCap.ToString();
				if (!labelToDefName.ContainsKey(label)) labelToDefName.Add(label, def.defName);
			}
		return labelToDefName;
	}
}
