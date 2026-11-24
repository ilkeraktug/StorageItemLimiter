using System;
using HarmonyLib;
using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.UI;
using UnityEngine;
using Verse;

namespace StorageItemLimiterMod.Source.Patches.UI;

/// <summary>
/// Item rows in a storage tab: the game draws the row as usual; afterwards a limited item gets a "stored/limit"
/// tag next to its name, every row gets a tooltip line saying how to set a limit, and the configured mouse button
/// on the name opens the limit window. Rows in other item filters (bills, outfits, food policies) are untouched.
/// </summary>
[HarmonyPatch(typeof(Listing_Tree), "LabelLeft")]
public static class Listing_Tree_LabelLeft_Patch
{
	private static readonly Func<Listing_Tree, float> labelWidth =
		AccessTools.MethodDelegate<Func<Listing_Tree, float>>(AccessTools.PropertyGetter(typeof(Listing_Tree), "LabelWidth"));

	public static void Postfix(Listing_Tree __instance, float ___curY, string label, int indentLevel, float widthOffset, float leftOffset)
	{
		ThingDef def = Listing_TreeThingFilter_DoThingDef_Patch.CurrentRowDef;
		ISlotGroupParent storage = ITab_Storage_FillTab_Patch.Current;
		if (def == null || storage == null) return;

		var rect = new Rect(0f, ___curY, __instance.ColumnWidth, __instance.lineHeight);
		rect.xMin = indentLevel * __instance.nestIndentWidth + 18f + leftOffset;
		rect.width = labelWidth(__instance) - rect.xMin + widthOffset;

		int limit = LimitEngine.LimitOf(storage, def);
		string hint = "rowLimitHint".Translate(SettingsHelper.GetMouseButtonDisplayName(StorageItemLimiterModSettings.OpenMouseButton));
		if (limit != LimitEngine.Unlimited)
		{
			int stored = LimitEngine.StoredCount(storage, def);
			DrawTag(rect, label, stored, limit);
			hint = "rowLimitStatus".Translate(stored, limit) + "\n" + hint;
		}
		TooltipHandler.TipRegion(rect, hint);

		Event e = Event.current;
		if (e.type == EventType.MouseDown && e.button == StorageItemLimiterModSettings.OpenMouseButton && Mouse.IsOver(rect))
		{
			Find.WindowStack.Add(new SetLimitWindow(storage, def));
			e.Use();
		}
	}

	private static void DrawTag(Rect row, string label, int stored, int limit)
	{
		string tag = $"{stored}/{limit}";
		using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft))
		{
			float tagWidth = Text.CalcSize(tag).x;
			float labelEnd;
			using (new TextBlock(GameFont.Small)) labelEnd = row.x + Mathf.Min(Text.CalcSize(label ?? "").x, row.width);
			float x = Mathf.Min(labelEnd + 4f, row.xMax - tagWidth);
			GUI.color = stored > limit ? ColorLibrary.RedReadable : new Color(0f, 0.83f, 1f);
			Widgets.Label(new Rect(x, row.y, tagWidth + 2f, row.height), tag);
			GUI.color = Color.white;
		}
	}
}

/// <summary>Remembers which item a tree row is drawing so the row's label click opens the right limit window.</summary>
[HarmonyPatch(typeof(Listing_TreeThingFilter), "DoThingDef")]
public static class Listing_TreeThingFilter_DoThingDef_Patch
{
	public static ThingDef CurrentRowDef;

	public static void Prefix(ThingDef tDef) => CurrentRowDef = tDef;

	public static void Finalizer() => CurrentRowDef = null;
}
