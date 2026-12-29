using RimWorld;
using StorageItemLimiterMod.Source.Helpers;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace StorageItemLimiterMod.Source.UI;

/// <summary>The items/stacks switch next to a limit's number, and the texts that go with it.</summary>
public static class LimitUnit
{
	private static readonly Color StacksColor = new(0.45f, 0.85f, 1f);

	public static string Name(bool inStacks) => (inStacks ? "limitUnitStacks" : "limitUnitItems").Translate();

	/// <summary>"1 stack", "2 stacks".</summary>
	public static string StacksText(int stacks) =>
		stacks == 1 ? "limitOneStack".Translate() : "limitStacks".Translate(stacks);

	/// <summary>"Set as 2 stacks (1 stack = 75)" for a limit set in stacks, otherwise null.</summary>
	public static string Tip(ISlotGroupParent storage, ThingDef def) =>
		LimitSystemHelper.IsInStacks(storage, def, out int stacks)
			? "limitSetInStacks".Translate(StacksText(stacks), LimitSystemHelper.StackSize(def)).ToString()
			: null;

	/// <summary>The switch: shows the unit in use (stacks in blue); true when clicked.</summary>
	public static bool Button(Rect rect, bool inStacks)
	{
		TooltipHandler.TipRegion(rect, "limitUnitTip".Translate());
		string name = Name(inStacks);
		bool clicked;
		using (new TextBlock(Text.CalcSize(name).x > rect.width - 6f ? GameFont.Tiny : GameFont.Small))
			clicked = Widgets.ButtonText(rect, inStacks ? name.Colorize(StacksColor) : name);
		if (clicked) SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
		return clicked;
	}
}
