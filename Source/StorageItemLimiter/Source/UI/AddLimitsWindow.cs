using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterMod.Source.Helpers;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace StorageItemLimiterMod.Source.UI;

/// <summary>
/// Pick several items (search, whole categories) and give them all the same limit in one go: "50 each".
/// The tree is the game's own item filter, showing only what this storage allows.
/// </summary>
public class AddLimitsWindow : Window
{
	private readonly ISlotGroupParent storage;
	private readonly ThingFilter picked = new();
	private readonly ThingFilterUI.UIState treeState = new();
	private string text = "10";

	public override Vector2 InitialSize => new Vector2(380f, 620f);

	public AddLimitsWindow(ISlotGroupParent storage)
	{
		this.storage = storage;
		picked.SetDisallowAll();
		doCloseX = true;
		forcePause = true;
		absorbInputAroundWindow = true;
		closeOnClickedOutside = true;
		closeOnAccept = false;
	}

	/// <summary>Items the player ticked (and the storage allows).</summary>
	public List<ThingDef> PickedDefs => picked.AllowedThingDefs.Where(d => Parent?.Allows(d) ?? true).ToList();

	private ThingFilter Parent => (storage as IStoreSettingsParent)?.GetStoreSettings()?.filter;

	public override void DoWindowContents(Rect inRect)
	{
		bool enter = Event.current.type == EventType.KeyDown &&
		             (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
		if (enter) Event.current.Use();

		using (new TextBlock(GameFont.Medium))
			Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 32f), "addLimitsTitle".Translate());
		using (new TextBlock(GameFont.Tiny, ColoredText.SubtleGrayColor))
			Widgets.Label(new Rect(inRect.x, inRect.y + 32f, inRect.width, 34f), "addLimitsHelp".Translate());

		const float bottomHeight = 74f;
		Rect tree = new Rect(inRect.x, inRect.y + 68f, inRect.width, inRect.height - 68f - bottomHeight);
		ThingFilterUI.DoThingFilterConfigWindow(tree, treeState, picked, Parent, 1, null, null, true, true);

		Rect bottom = new Rect(inRect.x, inRect.yMax - bottomHeight + 6f, inRect.width, bottomHeight - 6f);
		int count = PickedDefs.Count;
		Rect label = new Rect(bottom.x, bottom.y, 70f, 30f);
		Rect field = new Rect(label.xMax, bottom.y, 90f, 30f);
		Rect each = new Rect(field.xMax + 6f, bottom.y, bottom.width - field.xMax - 6f, 30f);
		using (new TextBlock(TextAnchor.MiddleLeft))
		{
			Widgets.Label(label, "addLimitsLimit".Translate());
			text = Widgets.TextField(field, text);
			using (new TextBlock(ColoredText.SubtleGrayColor))
				Widgets.Label(each, "addLimitsEach".Translate());
		}

		Rect apply = new Rect(bottom.x, bottom.y + 36f, bottom.width, 32f);
		string applyLabel = count == 0 ? "addLimitsNothingPicked".Translate() : "addLimitsApply".Translate(count);
		if (!Widgets.ButtonText(apply, applyLabel) && !enter) return;

		if (count == 0)
		{
			Messages.Message("addLimitsNothingPicked".Translate(), MessageTypeDefOf.RejectInput, false);
			return;
		}
		if (!SetLimitWindow.TryParseLimit(text, out int value, out string error))
		{
			Messages.Message(error, MessageTypeDefOf.RejectInput, false);
			return;
		}
		LimitSystemHelper.SetLimits(storage, PickedDefs, value);
		SoundDefOf.Tick_High.PlayOneShotOnCamera();
		Close();
	}
}
