using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace StorageItemLimiterMod.Source.UI;

/// <summary>
/// "Limits" tab next to "Storage": every limit of the selected stockpile or storage building in one list
/// grouped by category (stored/limit bar, click the number to change it, × to remove), "Add limits", "Clear all",
/// and for linked shelves a strip saying they share these limits (click: select them).
/// </summary>
[StaticConstructorOnStartup]
public class ITab_Limits : ITab
{
	private const float RowHeight = 28f;
	private const float HeaderHeight = 26f;
	private Vector2 scroll;
	private readonly HashSet<ThingCategoryDef> collapsed = new();

	public ITab_Limits()
	{
		size = new Vector2(344f, 480f);
		labelKey = "limitsTabLabel";
	}

	/// <summary>The stockpile or storage building this tab shows.</summary>
	public ISlotGroupParent Storage => StorageOf(SelObject);

	public static ISlotGroupParent StorageOf(object selected) => selected switch
	{
		Zone_Stockpile zone => zone,
		Building_Storage building => building,
		_ => null,
	};

	public override bool IsVisible => Storage != null;

	protected override void FillTab()
	{
		ISlotGroupParent storage = Storage;
		if (storage == null) return;
		List<(ThingDef def, int limit)> limits = LimitSystemHelper.LimitsOf(storage);

		Rect inner = new Rect(0f, 0f, size.x, size.y).ContractedBy(10f);
		Widgets.BeginGroup(inner);
		float y = 0f;

		// Header: name, count, clear all.
		using (new TextBlock(GameFont.Medium))
		{
			string title = "limitsTabTitle".Translate(limits.Count);
			Widgets.Label(new Rect(0f, y, inner.width - 116f, 32f), title.Truncate(inner.width - 116f));
		}
		if (limits.Count > 0)
		{
			// Left of the tab's close button (top-right corner).
			Rect clear = new Rect(inner.width - 112f, y + 2f, 86f, 26f);
			if (Widgets.ButtonText(clear, "limitsTabClearAll".Translate()))
				AskClearAll(storage);
		}
		y += 34f;

		y += DrawLinkedStrip(storage, new Rect(0f, y, inner.width, 0f));

		Widgets.DrawLineHorizontal(0f, y, inner.width);
		y += 6f;

		// "Add limits" sits at the bottom.
		Rect add = new Rect(0f, inner.height - 32f, inner.width, 32f);
		Rect list = new Rect(0f, y, inner.width, add.y - y - 6f);

		if (limits.Count == 0)
		{
			using (new TextBlock(GameFont.Small, TextAnchor.UpperCenter, ColoredText.SubtleGrayColor))
				Widgets.Label(list.ContractedBy(8f), "limitsTabEmpty".Translate(SettingsHelper.GetMouseButtonDisplayName(StorageItemLimiterModSettings.OpenMouseButton)));
		}
		else
		{
			var groups = limits.GroupBy(l => TopCategory(l.def)).OrderBy(g => CategoryOrder(g.Key)).ToList();
			float height = 0f;
			foreach (var g in groups) height += HeaderHeight + (collapsed.Contains(g.Key) ? 0 : g.Count() * RowHeight);
			Rect view = new Rect(0f, 0f, list.width - 16f, height);
			Widgets.BeginScrollView(list, ref scroll, view);
			float ry = 0f;
			foreach (var g in groups)
			{
				DrawGroupHeader(new Rect(0f, ry, view.width, HeaderHeight), g.Key, g.Count());
				ry += HeaderHeight;
				if (collapsed.Contains(g.Key)) continue;
				int i = 0;
				foreach ((ThingDef def, int limit) in g)
				{
					DrawRow(storage, new Rect(0f, ry, view.width, RowHeight), def, limit, i++);
					ry += RowHeight;
				}
			}
			Widgets.EndScrollView();
		}

		if (Widgets.ButtonText(add, "limitsTabAdd".Translate()))
			Find.WindowStack.Add(new AddLimitsWindow(storage));

		Widgets.EndGroup();
	}

	private static void DrawRow(ISlotGroupParent storage, Rect row, ThingDef def, int limit, int index)
	{
		if (index % 2 == 1) Widgets.DrawLightHighlight(row);
		Widgets.DrawHighlightIfMouseover(row);
		int stored = LimitEngine.StoredCount(storage, def);
		bool over = stored > limit;

		Rect icon = new Rect(row.x + 2f, row.y + 2f, 24f, 24f);
		Widgets.DefIcon(icon, def);

		Rect remove = new Rect(row.xMax - 24f, row.y + 4f, 20f, 20f);
		Rect number = new Rect(remove.x - 72f, row.y + 2f, 68f, 24f);
		Rect bar = new Rect(number.x - 60f, row.y + 9f, 54f, 10f);
		Rect name = new Rect(icon.xMax + 4f, row.y, bar.x - icon.xMax - 8f, row.height);

		using (new TextBlock(TextAnchor.MiddleLeft))
		{
			GUI.color = over ? ColorLibrary.RedReadable : Color.white;
			Widgets.Label(name, def.LabelCap.ToString().Truncate(name.width));
			GUI.color = Color.white;
		}
		TooltipHandler.TipRegion(name, RowTip(storage, def, stored, limit));

		float fill = limit <= 0 ? (stored > 0 ? 1f : 0f) : Mathf.Clamp01((float)stored / limit);
		Widgets.FillableBar(bar, fill, over ? OverTex : BarTex, BaseContent.BlackTex, false);
		TooltipHandler.TipRegion(bar, RowTip(storage, def, stored, limit));

		// As the player set it: "150" or "2 stacks".
		string numberText = LimitSystemHelper.IsInStacks(storage, def, out int stacks) ? LimitUnit.StacksText(stacks) : limit.ToString();
		bool edit;
		using (new TextBlock(Text.CalcSize(numberText).x > number.width - 6f ? GameFont.Tiny : GameFont.Small))
			edit = Widgets.ButtonText(number, numberText);
		if (edit)
			Find.WindowStack.Add(new SetLimitWindow(storage, def));
		TooltipHandler.TipRegion(number, "limitsTabEditTip".Translate());

		if (Widgets.ButtonImage(remove, TexButton.Delete, Color.white, GenUI.SubtleMouseoverColor))
		{
			LimitSystemHelper.RemoveLimit(storage, def);
			SoundDefOf.Click.PlayOneShotOnCamera();
		}
		TooltipHandler.TipRegion(remove, "limitsTabRemoveTip".Translate(def.LabelCap));
	}

	private static readonly Texture2D BarTex = SolidColorMaterials.NewSolidColorTexture(new Color(0.25f, 0.6f, 0.3f));
	private static readonly Texture2D OverTex = SolidColorMaterials.NewSolidColorTexture(new Color(0.75f, 0.2f, 0.2f));

	// ---------------------------------------------------------------- groups

	/// <summary>The item's category right below the root ("Foods", "Manufactured", "Raw resources"...).</summary>
	public static ThingCategoryDef TopCategory(ThingDef def)
	{
		ThingCategoryDef cat = def.FirstThingCategory;
		while (cat?.parent != null && cat.parent != ThingCategoryDefOf.Root) cat = cat.parent;
		return cat;
	}

	private static int CategoryOrder(ThingCategoryDef cat)
	{
		if (cat == null) return int.MaxValue;
		int i = ThingCategoryDefOf.Root.childCategories.IndexOf(cat);
		return i < 0 ? int.MaxValue - 1 : i;
	}

	private void DrawGroupHeader(Rect rect, ThingCategoryDef cat, int count)
	{
		Widgets.DrawHighlightIfMouseover(rect);
		bool isOpen = !collapsed.Contains(cat);
		GUI.DrawTexture(new Rect(rect.x + 2f, rect.y + 5f, 16f, 16f), isOpen ? TexButton.Collapse : TexButton.Reveal);
		string label = (cat?.LabelCap.ToString() ?? "limitsTabOtherGroup".Translate().ToString()) + $" ({count})";
		using (new TextBlock(TextAnchor.MiddleLeft))
			Widgets.Label(new Rect(rect.x + 22f, rect.y, rect.width - 22f, rect.height), label);
		GUI.color = new Color(1f, 1f, 1f, 0.2f);
		Widgets.DrawLineHorizontal(rect.x, rect.yMax - 1f, rect.width);
		GUI.color = Color.white;
		if (Widgets.ButtonInvisible(rect))
		{
			if (isOpen) collapsed.Add(cat); else collapsed.Remove(cat);
			(isOpen ? SoundDefOf.TabClose : SoundDefOf.TabOpen).PlayOneShotOnCamera();
		}
	}

	// ---------------------------------------------------------------- linked shelves

	private static readonly Texture2D LinkIcon = ContentFinder<Texture2D>.Get("UI/Commands/LinkStorageSettings", false);
	private static readonly Color StripColor = new(0.2f, 0.35f, 0.55f, 0.45f);

	/// <summary>The other shelves this one shares limits with (null when it shares with none).</summary>
	public static List<Building_Storage> LinkedShelves(ISlotGroupParent storage)
	{
		if (storage is not Building_Storage { storageGroup.members: { } members }) return null;
		if (!Patches.Storage.LinkedLimits.Shared) return null;
		List<Building_Storage> shelves = members.OfType<Building_Storage>().ToList();
		return shelves.Count < 2 ? null : shelves;
	}

	/// <summary>"Shared by 3 linked shelves..." strip; click selects them. Returns the height used.</summary>
	private static float DrawLinkedStrip(ISlotGroupParent storage, Rect rect)
	{
		List<Building_Storage> shelves = LinkedShelves(storage);
		if (shelves == null) return 0f;
		string text = StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage
			? "limitsTabSharedCounted".Translate(shelves.Count)
			: "limitsTabSharedSettings".Translate(shelves.Count);
		float height;
		using (new TextBlock(GameFont.Tiny)) height = Mathf.Max(30f, Text.CalcHeight(text, rect.width - 36f) + 8f);
		rect.height = height;
		Widgets.DrawBoxSolid(rect, StripColor);
		Widgets.DrawHighlightIfMouseover(rect);
		if (LinkIcon != null) GUI.DrawTexture(new Rect(rect.x + 4f, rect.y + (height - 22f) / 2f, 22f, 22f), LinkIcon);
		using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft))
			Widgets.Label(new Rect(rect.x + 30f, rect.y, rect.width - 34f, height), text);
		TooltipHandler.TipRegion(rect, "limitsTabSharedTip".Translate());
		if (Widgets.ButtonInvisible(rect))
		{
			Find.Selector.ClearSelection();
			foreach (Building_Storage shelf in shelves) Find.Selector.Select(shelf, false, false);
			SoundDefOf.Click.PlayOneShotOnCamera();
		}
		return height + 6f;
	}

	/// <summary>Tooltip of a row: stored/limit and, for linked shelves counted together, what each shelf holds.</summary>
	private static string RowTip(ISlotGroupParent storage, ThingDef def, int stored, int limit)
	{
		string tip = "rowLimitStatus".Translate(stored, limit);
		if (LimitUnit.Tip(storage, def) is { } inStacks) tip += "\n" + inStacks;
		List<Building_Storage> shelves = LinkedShelves(storage);
		if (shelves == null || !StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage) return tip;
		int n = 1;
		foreach (Building_Storage shelf in shelves)
		{
			string name = shelf.LabelCap + " #" + n++ + (shelf == storage ? " " + "limitsTabThisShelf".Translate() : "");
			tip += "\n" + "limitsTabShelfCount".Translate(name, LimitEngine.StoredCountOwnCells(shelf, def));
		}
		return tip;
	}

	private static void AskClearAll(ISlotGroupParent storage)
	{
		if (!StorageItemLimiterModSettings.bShowWarningWhenClearLimitSettingsClicked)
		{
			LimitSystemHelper.RemoveLimitSettings(storage);
			return;
		}
		string name = storage is Zone zone ? zone.label : (storage as Thing)?.LabelCap ?? "";
		Find.WindowStack.Add(new Dialog_ClearLimitSettingsWarning(
			(string)"clearItemLimitsWarningLabel".Translate() + StringHTMLHelper.GetColoredString(name, HTMLColors.Cyan),
			StringHTMLHelper.GetColoredString("clearItemLimitsWarningYesButton".Translate(), HTMLColors.Red, true),
			"clearItemLimitsWarningTip".Translate(),
			() => LimitSystemHelper.RemoveLimitSettings(storage)));
	}
}
