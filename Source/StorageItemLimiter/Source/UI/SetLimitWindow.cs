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
	private bool inStacks;
	private bool focused;
	private bool selectAll;

	// What the box held when the window opened, and what we last put in it: a number the player typed is never converted.
	private readonly string openedText;
	private readonly bool openedInStacks;
	private string ownText;

	private bool CountsLinked => StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage && storage is Building_Storage { storageGroup: not null };

	// One more line when "(all linked shelves)" makes the count line wrap.
	public override Vector2 InitialSize => new Vector2(320f, CountsLinked ? 236f : 212f);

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
		inStacks = LimitSystemHelper.IsInStacks(storage, thingDef, out int stacks);
		text = limit == LimitEngine.Unlimited ? Infinity : (inStacks ? stacks : limit).ToString();
		openedText = ownText = text;
		openedInStacks = inStacks;
	}

	/// <summary>
	/// Items &lt;-&gt; stacks. An untouched number is converted so the limit stays what it was (rounded up to full
	/// stacks); a number the player just typed stays, so "2" and a click means 2 stacks.
	/// </summary>
	public void SwitchUnit()
	{
		inStacks = !inStacks;
		if (text != ownText) return;
		if (inStacks == openedInStacks) text = openedText; // back again: exactly what it was, not rounded
		else if (TryParseLimit(text, out int value, out _) && value != LimitEngine.Unlimited)
			text = (inStacks ? LimitSystemHelper.StacksFor(thingDef, value) : LimitSystemHelper.ItemsIn(thingDef, value)).ToString();
		ownText = text;
		Verse.UI.UnfocusCurrentControl(); // the focused box would keep showing the old number
		focused = false;
		selectAll = true;
	}

	/// <summary>What the box holds; setting it is what typing does. For tests.</summary>
	public string BoxText
	{
		get => text;
		set => text = value;
	}

	/// <summary>Whether the number is in stacks right now. For tests.</summary>
	public bool InStacks => inStacks;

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

	/// <summary>The same for a number that may be in stacks of <paramref name="def"/>: also rejects one that comes to
	/// too many items. <paramref name="limit"/> stays in the unit it was typed in.</summary>
	public static bool TryParseLimit(string input, ThingDef def, bool inStacks, out int limit, out string error)
	{
		if (!TryParseLimit(input, out limit, out error)) return false;
		if (!inStacks || limit == LimitEngine.Unlimited || (long)limit * LimitSystemHelper.StackSize(def) < LimitEngine.Unlimited) return true;
		error = "setLimitWindowTooBig".Translate();
		return false;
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
		if (LimitSystemHelper.IsInStacks(storage, thingDef, out int stacksNow))
			countLine += "  (" + LimitUnit.StacksText(stacksNow) + ")";
		if (CountsLinked)
			countLine += "  " + "setLimitWindowLinkedNote".Translate();
		listing.Label(countLine);

		const float unitWidth = 76f;
		Rect row = listing.GetRect(28f);
		listing.Gap(listing.verticalSpacing);
		GUI.SetNextControlName(ControlName);
		text = Widgets.TextField(new Rect(row.x, row.y, row.width - unitWidth - 6f, row.height), text);
		bool switchUnit = LimitUnit.Button(new Rect(row.xMax - unitWidth, row.y, unitWidth, row.height), inStacks);
		if (!focused)
		{
			Verse.UI.FocusControl(ControlName, this);
			focused = true;
		}
		else if (selectAll && Event.current.type == EventType.Repaint && GUI.GetNameOfFocusedControl() == ControlName)
		{
			// The new number selected like when the window opens, so typing replaces all of it.
			(GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl) as TextEditor)?.SelectAll();
			selectAll = false;
		}

		using (new TextBlock(GameFont.Tiny, ColoredText.SubtleGrayColor))
		{
			int size = LimitSystemHelper.StackSize(thingDef);
			listing.Label(inStacks && TryParseLimit(text, thingDef, true, out int typed, out _) && typed != LimitEngine.Unlimited
				? "setLimitWindowStacksAre".Translate(LimitSystemHelper.ItemsIn(thingDef, typed), size)
				: "setLimitWindowStackSize".Translate(size));
			listing.Label("setLimitWindowTip".Translate());
		}

		listing.Gap(6f);
		Rect buttons = listing.GetRect(32f);
		Rect noLimit = buttons.LeftHalf().ContractedBy(2f, 0f);
		Rect ok = buttons.RightHalf().ContractedBy(2f, 0f);
		listing.End();

		if (switchUnit)
		{
			SwitchUnit();
			return;
		}

		if (Widgets.ButtonText(noLimit, "setLimitNoLimitButton".Translate()))
		{
			Apply(LimitEngine.Unlimited);
			return;
		}

		if (!Widgets.ButtonText(ok, "OK".Translate()) && !enter) return;
		Accept();
	}

	/// <summary>OK / Enter: sets the limit, or says what is wrong with the text.</summary>
	public void Accept()
	{
		if (!TryParseLimit(text, thingDef, inStacks, out int value, out string error))
		{
			Messages.Message(error, MessageTypeDefOf.RejectInput, false);
			return;
		}
		Apply(value);
	}

	private void Apply(int value)
	{
		LimitSystemHelper.SetLimit(storage, thingKey, value, inStacks);
		SoundDefOf.Tick_High.PlayOneShotOnCamera();
		Close();
	}
}
