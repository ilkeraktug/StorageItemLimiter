using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace StorageItemLimiterMod.Source.UI;

/// <summary>
/// Asked when saving limits on items the storage doesn't allow: lists them with icons, grouped by category, and offers
/// Cancel (back to the Set limits window), "Only set the limit" or "Allow and limit".
/// </summary>
public class AllowItemsDialog : Window
{
	private const float RowHeight = 26f;
	private const float HeaderHeight = 24f;
	private const float ButtonHeight = 34f;
	private const float MaxListHeight = 320f;

	private readonly string storageName;
	private readonly List<(string category, List<ThingDef> defs)> groups;
	private readonly Action onAllow;
	private readonly Action onOnlyLimit;
	private Vector2 scroll;

	public AllowItemsDialog(string storageName, IEnumerable<ThingDef> defs, Action onAllow, Action onOnlyLimit)
	{
		this.storageName = storageName;
		this.onAllow = onAllow;
		this.onOnlyLimit = onOnlyLimit;
		groups = defs
			.GroupBy(d => d.FirstThingCategory)
			.OrderBy(g => g.Key?.label ?? "")
			.Select(g => (g.Key?.LabelCap.ToString() ?? "", g.OrderBy(d => d.label).ToList()))
			.ToList();
		forcePause = true;
		absorbInputAroundWindow = true;
		closeOnClickedOutside = false;
		closeOnAccept = false;
		closeOnCancel = true; // Escape = Cancel
	}

	private float ListHeight => groups.Sum(g => HeaderHeight + g.defs.Count * RowHeight);

	public override Vector2 InitialSize =>
		new Vector2(500f, 34f + 8f + Mathf.Min(ListHeight, MaxListHeight) + 4f + 12f + 44f + 16f + ButtonHeight + Margin * 2f);

	public override void DoWindowContents(Rect inRect)
	{
		float y = inRect.y;
		using (new TextBlock(GameFont.Medium))
			Widgets.Label(new Rect(inRect.x, y, inRect.width, 34f), "allowItemsTitle".Translate(storageName).Truncate(inRect.width));
		y += 42f;

		float listH = Mathf.Min(ListHeight, MaxListHeight) + 4f;
		Rect list = new Rect(inRect.x, y, inRect.width, listH);
		Widgets.DrawMenuSection(list);
		DrawList(list.ContractedBy(2f));
		y += listH + 12f;

		using (new TextBlock(ColoredText.SubtleGrayColor))
			Widgets.Label(new Rect(inRect.x, y, inRect.width, 44f), "allowItemsExplain".Translate());

		float bw = (inRect.width - 20f) / 3f;
		float by = inRect.yMax - ButtonHeight;
		if (Widgets.ButtonText(new Rect(inRect.x, by, bw, ButtonHeight), "CancelButton".Translate()))
			Close();
		if (Widgets.ButtonText(new Rect(inRect.x + bw + 10f, by, bw, ButtonHeight), "addLimitsAllowNo".Translate()))
		{
			Close();
			onOnlyLimit();
		}
		if (Widgets.ButtonText(new Rect(inRect.x + (bw + 10f) * 2f, by, bw, ButtonHeight), "addLimitsAllowYes".Translate()))
		{
			Close();
			onAllow();
		}
	}

	private void DrawList(Rect rect)
	{
		var view = new Rect(0f, 0f, rect.width - (ListHeight > MaxListHeight ? 16f : 0f), ListHeight);
		Widgets.BeginScrollView(rect, ref scroll, view);
		float y = 0f;
		foreach ((string category, List<ThingDef> defs) in groups)
		{
			using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
				Widgets.Label(new Rect(8f, y, view.width - 16f, HeaderHeight), category);
			y += HeaderHeight;
			foreach (ThingDef def in defs)
			{
				var row = new Rect(0f, y, view.width, RowHeight);
				Widgets.DrawHighlightIfMouseover(row);
				Widgets.DefIcon(new Rect(18f, y + 2f, 22f, 22f), def);
				using (new TextBlock(TextAnchor.MiddleLeft))
					Widgets.Label(new Rect(46f, y, view.width - 80f, RowHeight), def.LabelCap.ToString().Truncate(view.width - 80f));
				Widgets.InfoCardButton(view.width - 26f, y + 1f, def);
				y += RowHeight;
			}
		}
		Widgets.EndScrollView();
	}
}
