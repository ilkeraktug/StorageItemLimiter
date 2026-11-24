using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using Verse;

namespace StorageItemLimiterTests.Framework;

/// <summary>Sets/reads limits exactly the way the storage tab + SetLimitWindow do.</summary>
public static class Limits
{
	public const int Unlimited = int.MaxValue;

	/// <summary>The key the mod stores limits under (item defName since the 1.7 fix; was the translated label before).</summary>
	public static string Key(ThingDef def) => LimitKeys.Of(def);

	/// <summary>Same effect as typing <paramref name="limit"/> in the limit window and pressing OK (-1 = unlimited).</summary>
	public static void Set(object storage, ThingDef def, int limit)
	{
		int value = limit < 0 ? Unlimited : limit;
		switch (storage)
		{
			case Zone_Stockpile zone:
				LimitSystemHelper.UpdateThingLimit(zone, Key(def), value);
				break;
			case Building_Storage b:
				LimitSystemHelper.UpdateThingLimit(b, Key(def), value);
				if (StorageItemLimiterModSettings.bShouldShareLimitSettingsWhenLinked && b.storageGroup?.members != null)
					foreach (object member in b.storageGroup.members)
						StorageSettingsHelper.PasteFromObject(b, member as Building_Storage, true);
				break;
			default:
				throw new System.ArgumentException("unsupported storage " + storage);
		}
	}

	public static int Get(object storage, ThingDef def) => storage switch
	{
		Zone_Stockpile zone => LimitSystemHelper.GetThingLimit(zone, Key(def)),
		Building_Storage b => LimitSystemHelper.GetThingLimit(b, Key(def)),
		_ => Unlimited,
	};

	/// <summary>The "current / limit" number the limit window shows.</summary>
	public static int UiCount(object storage, ThingDef def) => storage switch
	{
		Zone_Stockpile zone => LimitSystemHelper.GetCurrentThingCount(zone, Key(def)),
		Building_Storage b => StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage
			? LimitSystemHelper.GetCurrentThingCountForAllLinkedStorages(b, Key(def))
			: LimitSystemHelper.GetCurrentThingCount(b, Key(def)),
		_ => 0,
	};
}
