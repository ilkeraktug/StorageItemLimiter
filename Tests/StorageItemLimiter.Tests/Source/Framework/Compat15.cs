#if RW_1_5
using RimWorld;
using Verse;

namespace StorageItemLimiterTests.Framework;

/// <summary>Game API that changed after 1.5, so the same tests compile for every version.</summary>
public static class Compat15
{
	/// <summary>1.5's <c>NewGroup()</c> takes no label (1.6 added <c>NewGroup(string label)</c>). Tests only use
	/// the label to tell groups apart when reading results, so 1.5 groups simply keep the game's default name.</summary>
	public static StorageGroup NewGroup(this StorageGroupManager manager, string label) => manager.NewGroup();
}
#endif
