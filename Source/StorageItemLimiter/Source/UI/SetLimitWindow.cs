using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace StorageItemLimiterMod.Source.UI;

/// <summary>Edits one item's limit in one stockpile or storage building.</summary>
public class SetLimitWindow : Window
{
	private const string ControlName = "SetLimitControlName";
	private const string Infinity = "∞";

	private readonly ISlotGroupParent storage;
	private readonly ThingDef thingDef;
	private readonly string thingKey;

	private string text;
	private bool focused;

	public override Vector2 InitialSize => new Vector2(320f, 210f);

	public SetLimitWindow(ISlotGroupParent storage, ThingDef thingDef)
	{
		this.storage = storage;
		this.thingDef = thingDef;
		thingKey = LimitKeys.Of(thingDef);
		doCloseX = true;
		forcePause = true;
		closeOnAccept = false;
		closeOnClickedOutside = true;
		absorbInputAroundWindow = true;

		int limit = LimitEngine.LimitOf(storage, thingDef);
		text = limit == LimitEngine.Unlimited ? Infinity : limit.ToString();
	}

	/// <summary>
	/// Reads what the player typed. Unlimited: "∞", "-", or a negative number such as "-1". A limit: a whole number
	/// from 0 up. Anything else ("", "5-", "abc", a number too large) is rejected with a reason.
	/// </summary>
	public static bool TryParseLimit(string input, out int limit, out string error)
	{
		limit = LimitEngine.Unlimited;
		error = null;
		string s = input?.Trim() ?? "";
		if (s.Length == 0)
		{
			error = "setLimitWindowEmpty".Translate();
			return false;
		}
		if (s == Infinity || s == "-")
			return true;

		bool negative = s[0] == '-';
		string digits = negative ? s.Substring(1) : s;
		foreach (char c in digits)
		{
			if (c < '0' || c > '9')
			{
				error = "setLimitWindowInvalidText".Translate();
				return false;
			}
		}
		if (negative) return true; // -1, -5 ...: no limit

		if (!int.TryParse(digits, out int value) || value == LimitEngine.Unlimited)
		{
			error = "setLimitWindowTooBig".Translate();
			return false;
		}
		limit = value;
		return true;
	}

	public override void DoWindowContents(Rect inRect)
	{
		bool enter = Event.current.type == EventType.KeyDown &&
		             (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
		if (enter) Event.current.Use();

		Text.Font = GameFont.Small;
		var listing = new Listing_Standard();
		listing.Begin(inRect);

		listing.Label("setLimit".Translate() + StringHTMLHelper.GetColoredString(thingDef.LabelCap, HTMLColors.Cyan, true));

		int stored = LimitEngine.StoredCount(storage, thingDef);
		int limit = LimitEngine.LimitOf(storage, thingDef);
		string limitText = limit == LimitEngine.Unlimited ? Infinity : limit.ToString();
		string countLine = "currentLimitPrefix".Translate() + "  " +
		                   StringHTMLHelper.GetColoredString(stored.ToString(), StringHTMLHelper.GetColorByCurrentNum(stored, limit)) +
		                   " / " + StringHTMLHelper.GetBoldString(limitText);
		if (StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage && storage is Building_Storage { storageGroup: not null })
			countLine += "  " + "setLimitWindowLinkedNote".Translate();
		listing.Label(countLine);

		GUI.SetNextControlName(ControlName);
		text = listing.TextEntry(text);
		if (!focused)
		{
			Verse.UI.FocusControl(ControlName, this);
			focused = true;
		}

		using (new TextBlock(GameFont.Tiny, ColoredText.SubtleGrayColor))
			listing.Label("setLimitWindowTip".Translate());

		listing.Gap(6f);
		Rect buttons = listing.GetRect(32f);
		Rect noLimit = buttons.LeftHalf().ContractedBy(2f, 0f);
		Rect ok = buttons.RightHalf().ContractedBy(2f, 0f);
		listing.End();

		if (Widgets.ButtonText(noLimit, "setLimitNoLimitButton".Translate()))
		{
			Apply(LimitEngine.Unlimited);
			return;
		}

		if (!Widgets.ButtonText(ok, "OK".Translate()) && !enter) return;

		if (!TryParseLimit(text, out int value, out string error))
		{
			Messages.Message(error, MessageTypeDefOf.RejectInput, false);
			return;
		}
		Apply(value);
	}

	private void Apply(int value)
	{
		switch (storage)
		{
			case Zone_Stockpile zone:
				LimitSystemHelper.UpdateThingLimit(zone, thingKey, value);
				break;
			case Building_Storage building:
				LimitSystemHelper.UpdateThingLimit(building, thingKey, value);
				break;
		}
		SoundDefOf.Tick_High.PlayOneShotOnCamera();
		Close();
	}
}
