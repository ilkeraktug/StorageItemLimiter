using System.Collections.Generic;
using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace StorageItemLimiterMod.Source.UI;

/// <summary>
/// "Limits" tab next to "Storage": every limit of the selected stockpile or storage building in one list
/// (stored/limit bar, click the number to change it, × to remove), "Add limits" for several items at once,
/// "Clear all", and whether copy/paste also copies limits.
/// </summary>
[StaticConstructorOnStartup]
public class ITab_Limits : ITab
{
	private const float RowHeight = 28f;
	private Vector2 scroll;

	public ITab_Limits()
	{
		size = new Vector2(320f, 480f);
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

		string note = SharedNote(storage);
		if (note != null)
		{
			using (new TextBlock(GameFont.Tiny, ColoredText.SubtleGrayColor))
				Widgets.Label(new Rect(0f, y, inner.width, 18f), note);
			y += 18f;
		}

		StorageSettings settings = (storage as IStoreSettingsParent)?.GetStoreSettings();
		if (settings != null)
		{
			bool copy = StorageSettingsHelper.GetShouldCopyLimitSettings(settings);
			bool before = copy;
			Widgets.CheckboxLabeled(new Rect(0f, y, inner.width, 24f), "limitsTabCopyWithSettings".Translate(), ref copy);
			TooltipHandler.TipRegion(new Rect(0f, y, inner.width, 24f), "setShouldCopyLimitSettingsDesc".Translate());
			if (copy != before) StorageSettingsHelper.ToggleShouldCopyLimitSettings(settings);
			y += 28f;
		}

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
			Rect view = new Rect(0f, 0f, list.width - 16f, limits.Count * RowHeight);
			Widgets.BeginScrollView(list, ref scroll, view);
			for (int i = 0; i < limits.Count; i++)
				DrawRow(storage, new Rect(0f, i * RowHeight, view.width, RowHeight), limits[i].def, limits[i].limit, i);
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
		Rect number = new Rect(remove.x - 52f, row.y + 2f, 48f, 24f);
		Rect bar = new Rect(number.x - 66f, row.y + 9f, 60f, 10f);
		Rect name = new Rect(icon.xMax + 4f, row.y, bar.x - icon.xMax - 8f, row.height);

		using (new TextBlock(TextAnchor.MiddleLeft))
		{
			GUI.color = over ? ColorLibrary.RedReadable : Color.white;
			Widgets.Label(name, def.LabelCap.ToString().Truncate(name.width));
			GUI.color = Color.white;
		}
		TooltipHandler.TipRegion(name, "rowLimitStatus".Translate(stored, limit));

		float fill = limit <= 0 ? (stored > 0 ? 1f : 0f) : Mathf.Clamp01((float)stored / limit);
		Widgets.FillableBar(bar, fill, over ? OverTex : BarTex, BaseContent.BlackTex, false);
		TooltipHandler.TipRegion(bar, "rowLimitStatus".Translate(stored, limit));

		if (Widgets.ButtonText(number, limit.ToString()))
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

	private static string SharedNote(ISlotGroupParent storage)
	{
		if (storage is not Building_Storage { storageGroup: { } group }) return null;
		int members = group.members?.Count ?? 0;
		if (members < 2) return null;
		if (StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage) return "limitsTabSharedCounted".Translate(members);
		if (StorageItemLimiterModSettings.bShouldShareLimitSettingsWhenLinked) return "limitsTabSharedSettings".Translate(members);
		return null;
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
