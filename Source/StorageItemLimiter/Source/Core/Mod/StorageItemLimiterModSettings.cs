using Verse;

namespace StorageItemLimiterMod.Source.Core.Mod;

public class StorageItemLimiterModSettings : ModSettings
{
	public static bool bShouldCountThingsAsOneLinkedStorage = true;
	public static bool bShouldShareLimitSettingsWhenLinked = true;
	public static bool bShouldKeepLimitSettingsWhenUnlinked = false;

	public static int OpenMouseButton = 2;

	public static bool bShowWarningWhenClearLimitSettingsClicked = true;

	/// <summary>When a storage holds more than its limit (e.g. the limit was lowered), colonists move the extra out.</summary>
	public static bool bHaulExtraOut = true;

	/// <summary>Map overlay showing every limited storage's limits (toggle in the bottom-right overlay row).</summary>
	public static bool bShowLimitsOverlay = false;

	/// <summary>Hint with a mouse icon when hovering an item row in a storage tab.</summary>
	public static bool bShowMouseHint = true;
	
	public override void ExposeData()
	{
		base.ExposeData();
		
		Scribe_Values.Look(ref bShouldCountThingsAsOneLinkedStorage, "bShouldCountThingsAsOneLinkedStorage", true, false);
		Scribe_Values.Look(ref bShouldShareLimitSettingsWhenLinked, "bShouldShareLimitSettingsWhenLinked", true, false);
		Scribe_Values.Look(ref bShouldKeepLimitSettingsWhenUnlinked, "bShouldKeepLimitSettingsWhenUnlinked", false, false);
		Scribe_Values.Look(ref OpenMouseButton, "OpenMouseButton", 2, false);
		Scribe_Values.Look(ref bShowWarningWhenClearLimitSettingsClicked, "bShowWarningWhenClearLimitSettingsClicked", true, false);
		Scribe_Values.Look(ref bHaulExtraOut, "bHaulExtraOut", true, false);
		Scribe_Values.Look(ref bShowLimitsOverlay, "bShowLimitsOverlay", false, false);
		Scribe_Values.Look(ref bShowMouseHint, "bShowMouseHint", true, false);
	}
}