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
/// Item rows in a storage tab: the game draws the row as usual; afterwards every item gets a tag after its name
/// ("3/10", or a faint "∞" when unlimited) that opens the limit window on a left click, hovering the name shows a
/// small hint with the mouse button to use, and that button on the name opens the limit window too.
/// Rows in other item filters (bills, outfits, food policies, the "Add limits" picker) are untouched.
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
		int stored = limit == LimitEngine.Unlimited ? 0 : LimitEngine.StoredCount(storage, def);
		Rect tag = DrawTag(rect, label, stored, limit);
		if (Widgets.ButtonInvisible(tag))
			Find.WindowStack.Add(new SetLimitWindow(storage, def));
		TooltipHandler.TipRegion(tag, limit == LimitEngine.Unlimited
			? "rowTagTipUnlimited".Translate()
			: "rowLimitStatus".Translate(stored, limit) + "\n" + "rowTagTip".Translate());

		if (Mouse.IsOver(rect) && !Mouse.IsOver(tag)) MouseHint.Show();

		Event e = Event.current;
		if (e.type == EventType.MouseDown && e.button == StorageItemLimiterModSettings.OpenMouseButton && Mouse.IsOver(rect))
		{
			Find.WindowStack.Add(new SetLimitWindow(storage, def));
			e.Use();
		}
	}

	/// <summary>"3/10" after the item name ("∞", faint, when there is no limit). Returns the clickable area.</summary>
	private static Rect DrawTag(Rect row, string label, int stored, int limit)
	{
		bool unlimited = limit == LimitEngine.Unlimited;
		string tag = unlimited ? "∞" : $"{stored}/{limit}";
		using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft))
		{
			float tagWidth = Text.CalcSize(tag).x;
			float labelEnd;
			using (new TextBlock(GameFont.Small)) labelEnd = row.x + Mathf.Min(Text.CalcSize(label ?? "").x, row.width);
			float x = Mathf.Min(labelEnd + 4f, row.xMax - tagWidth);
			var tagRect = new Rect(x, row.y, tagWidth + 2f, row.height);
			if (Mouse.IsOver(tagRect)) Widgets.DrawHighlight(tagRect);
			GUI.color = unlimited ? new Color(1f, 1f, 1f, 0.3f) : stored > limit ? ColorLibrary.RedReadable : new Color(0f, 0.83f, 1f);
			Widgets.Label(tagRect, tag);
			GUI.color = Color.white;
			return tagRect;
		}
	}
}

/// <summary>Small popup next to the cursor over an item row: a mouse with the configured button lit, "set a limit".</summary>
public static class MouseHint
{
	private const int WindowId = 0x5113_0001;

	public static void Show()
	{
		if (!StorageItemLimiterModSettings.bShowMouseHint) return;
		int button = Mathf.Clamp(StorageItemLimiterModSettings.OpenMouseButton, 0, 2);
		string text = "mouseHint".Translate(SettingsHelper.GetMouseButtonDisplayName(button));
		Vector2 mouse = Verse.UI.MousePositionOnUIInverted;
		float width;
		using (new TextBlock(GameFont.Tiny)) width = Text.CalcSize(text).x + 36f;
		var rect = new Rect(mouse.x + 18f, mouse.y - 44f, width, 30f);
		Find.WindowStack.ImmediateWindow(WindowId, rect, WindowLayer.Super, () =>
		{
			var inner = rect.AtZero();
			GUI.DrawTexture(new Rect(4f, 3f, 24f, 24f), LimitTextures.Mouse[button]);
			using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft))
				Widgets.Label(new Rect(32f, 0f, inner.width - 34f, inner.height), text);
		});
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
