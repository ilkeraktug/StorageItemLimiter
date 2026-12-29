using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterMod.Source.Helpers;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace StorageItemLimiterMod.Source.UI;

/// <summary>
/// "Set limits": every item this storage can hold, grouped by category, each row with its own limit box.
/// Tick rows (or whole categories) and "Set all ticked to N" fills their boxes in one go; "Save" applies every box
/// that changed (an empty box removes the limit). A switch next to each box says whether its number is items or
/// stacks. Items the storage doesn't allow right now are listed greyed out;
/// saving a limit on one asks whether to allow it too. Tick boxes can be dragged over to tick many.
/// Closing with unsaved changes by the X or Escape asks first; Cancel doesn't, its red text and tooltip say so.
/// </summary>
public class AddLimitsWindow : Window
{
	private const float RowHeight = 26f;
	private const float IndentWidth = 14f;
	private const float FieldWidth = 64f;
	private const float StatusWidth = 112f;
	private const float UnitWidth = 62f;
	private const float ItemsWidth = 58f;
	private const float RightWidth = FieldWidth + 4f + UnitWidth + 4f + ItemsWidth; // box, items/stacks, "= 150"

	private class Node
	{
		public ThingCategoryDef cat;
		public readonly List<Node> children = new();
		public readonly List<ThingDef> defs = new();
		public readonly List<ThingDef> allDefs = new(); // this node and every node below it
	}

	private struct Row
	{
		public Node node;     // a category header, or
		public ThingDef def;  // an item
		public int depth;
	}

	private readonly ISlotGroupParent storage;
	private readonly StorageSettings settings;
	private readonly List<Node> roots = new();
	private readonly HashSet<ThingCategoryDef> open = new();
	private readonly HashSet<ThingDef> ticked = new();
	private readonly Dictionary<ThingDef, string> original = new();
	private readonly Dictionary<ThingDef, string> text = new();
	private readonly HashSet<ThingDef> originalInStacks = new();
	private readonly HashSet<ThingDef> inStacks = new();
	private readonly QuickSearchWidget search = new();
	private readonly List<Row> rows = new();
	private bool onlyAllowed;
	private bool onlyLimited;
	private string bulkText = "";
	private bool bulkInStacks;
	private Vector2 scroll;
	private bool rowsDirty = true;
	private string lastSearch = "";

	public override Vector2 InitialSize => new Vector2(660f, 720f);

	public AddLimitsWindow(ISlotGroupParent storage)
	{
		this.storage = storage;
		settings = (storage as IStoreSettingsParent)?.GetStoreSettings();
		doCloseX = true;
		forcePause = true;
		absorbInputAroundWindow = true;
		closeOnClickedOutside = false;
		closeOnAccept = false;
		BuildTree();
	}

	// ---------------------------------------------------------------- model

	private void BuildTree()
	{
		ThingFilter canHold = (storage as IStoreSettingsParent)?.GetParentStoreSettings()?.filter;
		var seen = new HashSet<ThingDef>();
		foreach (TreeNode_ThingCategory child in ThingCategoryNodeDatabase.RootNode.ChildCategoryNodes)
		{
			Node node = Build(child, canHold, seen);
			if (node != null) roots.Add(node);
		}
		foreach (ThingDef def in seen)
		{
			int limit = LimitEngine.LimitOf(storage, def);
			bool stacked = LimitSystemHelper.IsInStacks(storage, def, out int stacks);
			string s = limit == LimitEngine.Unlimited ? "" : (stacked ? stacks : limit).ToString();
			if (stacked)
			{
				originalInStacks.Add(def);
				inStacks.Add(def);
			}
			original[def] = s;
			text[def] = s;
		}
		// Start with the categories that already hold limits unfolded.
		foreach (Node root in roots) OpenLimited(root);
	}

	private static Node Build(TreeNode_ThingCategory tree, ThingFilter canHold, HashSet<ThingDef> seen)
	{
		var node = new Node { cat = tree.catDef };
		foreach (TreeNode_ThingCategory child in tree.ChildCategoryNodes)
		{
			Node c = Build(child, canHold, seen);
			if (c == null) continue;
			node.children.Add(c);
			node.allDefs.AddRange(c.allDefs);
		}
		foreach (ThingDef def in tree.catDef.childThingDefs.OrderBy(d => d.label))
		{
			if (!def.EverStorable(false) || (canHold != null && !canHold.Allows(def))) continue;
			node.defs.Add(def);
			node.allDefs.Add(def);
			seen.Add(def);
		}
		return node.allDefs.Count == 0 ? null : node;
	}

	private bool OpenLimited(Node node)
	{
		bool any = node.defs.Any(d => original[d].Length > 0);
		foreach (Node c in node.children) any |= OpenLimited(c);
		if (any) open.Add(node.cat);
		return any;
	}

	private bool Allowed(ThingDef def) => settings?.filter == null || settings.filter.Allows(def);

	/// <summary>Another number, or the same number in the other unit (an empty box has no unit).</summary>
	private bool Changed(ThingDef def)
	{
		string s = text[def].Trim();
		return s != original[def] || (s.Length > 0 && inStacks.Contains(def) != originalInStacks.Contains(def));
	}

	/// <summary>How many boxes differ from what is saved.</summary>
	public int ChangeCount => text.Keys.Count(Changed);

	private static string ChangesText(int changes) =>
		changes == 1 ? "addLimitsOneChange".Translate() : "addLimitsChanges".Translate(changes);

	private bool closeWithoutAsking;

	/// <summary>The X and Escape come here directly: with unsaved changes, ask before throwing them away.</summary>
	public override void Close(bool doCloseSound = true)
	{
		int changes = closeWithoutAsking ? 0 : ChangeCount;
		if (changes == 0)
		{
			base.Close(doCloseSound);
			return;
		}
		Find.WindowStack.Add(new DiscardQuestion(ChangesText(changes), Discard));
	}

	/// <summary>"Discard 6 changes?" The game's own question box, sized for its one line.</summary>
	public class DiscardQuestion : Dialog_MessageBox
	{
		public DiscardQuestion(string changes, System.Action discard)
			: base("addLimitsDiscardAsk".Translate(changes), "addLimitsDiscard".Translate(), discard, "addLimitsKeepEditing".Translate(), null, null, true)
		{
		}

		public override Vector2 InitialSize => new Vector2(420f, 140f);
	}

	/// <summary>Closes the window; unsaved changes are lost.</summary>
	public void Discard()
	{
		closeWithoutAsking = true;
		Close();
	}

	private bool Shown(ThingDef def)
	{
		if (onlyAllowed && !Allowed(def)) return false;
		if (onlyLimited && original[def].Length == 0 && text[def].Trim().Length == 0) return false;
		return search.filter.Matches(def.label);
	}

	private void RebuildRows()
	{
		rows.Clear();
		bool searching = search.filter.Active;
		foreach (Node root in roots) AddRows(root, 0, searching);
		rowsDirty = false;
	}

	private void AddRows(Node node, int depth, bool searching)
	{
		if (!node.allDefs.Any(Shown)) return;
		rows.Add(new Row { node = node, depth = depth });
		if (!searching && !open.Contains(node.cat)) return;
		foreach (Node c in node.children) AddRows(c, depth + 1, searching);
		foreach (ThingDef def in node.defs)
			if (Shown(def)) rows.Add(new Row { def = def, depth = depth + 1 });
	}

	// ---------------------------------------------------------------- drawing

	public override void DoWindowContents(Rect inRect)
	{
		bool enter = Event.current.type == EventType.KeyDown &&
		             (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
		if (enter) Event.current.Use();

		float y = inRect.y;
		using (new TextBlock(GameFont.Medium))
			Widgets.Label(new Rect(inRect.x, y, inRect.width - 30f, 34f), "addLimitsTitle".Translate(StorageName(storage)).Truncate(inRect.width - 30f));
		y += 34f;
		using (new TextBlock(GameFont.Tiny, ColoredText.SubtleGrayColor))
			Widgets.Label(new Rect(inRect.x, y, inRect.width, 32f), "addLimitsHelp".Translate());
		y += 36f;

		// Search and filters.
		search.OnGUI(new Rect(inRect.x, y, inRect.width * 0.38f, 26f), () => rowsDirty = true);
		if (search.filter.Text != lastSearch) { lastSearch = search.filter.Text; rowsDirty = true; }
		float fx = inRect.x + inRect.width * 0.38f + 12f;
		float fw = (inRect.xMax - fx) / 2f;
		if (TickLabeled(new Rect(fx, y, fw - 8f, 26f), "addLimitsOnlyAllowed".Translate(), ref onlyAllowed)) rowsDirty = true;
		if (TickLabeled(new Rect(fx + fw, y, fw, 26f), "addLimitsOnlyLimited".Translate(), ref onlyLimited)) rowsDirty = true;
		y += 32f;

		// Column titles.
		using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
		{
			float right = inRect.xMax - 16f;
			Widgets.Label(new Rect(inRect.x + 52f, y, 200f, 18f), "addLimitsColItem".Translate());
			Widgets.Label(new Rect(right - RightWidth - StatusWidth - 8f, y, StatusWidth, 18f), "addLimitsColStored".Translate());
			Widgets.Label(new Rect(right - RightWidth, y, FieldWidth, 18f), "addLimitsColLimit".Translate());
		}
		y += 20f;

		const float footer = 82f;
		Rect list = new Rect(inRect.x, y, inRect.width, inRect.yMax - footer - y);
		Widgets.DrawMenuSection(list);
		if (rowsDirty) RebuildRows();
		DrawList(list.ContractedBy(2f));

		DrawFooter(new Rect(inRect.x, inRect.yMax - footer + 8f, inRect.width, footer - 8f), enter);
	}

	private void DrawList(Rect list)
	{
		var view = new Rect(0f, 0f, list.width - 16f, rows.Count * RowHeight);
		Widgets.BeginScrollView(list, ref scroll, view);
		int first = Mathf.Max(0, (int)(scroll.y / RowHeight));
		int last = Mathf.Min(rows.Count - 1, (int)((scroll.y + list.height) / RowHeight) + 1);
		for (int i = first; i <= last; i++)
		{
			var rect = new Rect(0f, i * RowHeight, view.width, RowHeight);
			if (i % 2 == 1) Widgets.DrawLightHighlight(rect);
			if (rows[i].node != null) DrawHeader(rect, rows[i]);
			else DrawItem(rect, rows[i]);
		}
		if (rows.Count == 0)
			using (new TextBlock(TextAnchor.MiddleCenter, ColoredText.SubtleGrayColor))
				Widgets.Label(new Rect(0f, 0f, view.width, 60f), "addLimitsNothingFound".Translate());
		Widgets.EndScrollView();
	}

	private void DrawHeader(Rect rect, Row row)
	{
		Node node = row.node;
		float x = rect.x + row.depth * IndentWidth;
		bool isOpen = search.filter.Active || open.Contains(node.cat);

		Rect fold = new Rect(x, rect.y + 5f, 16f, 16f);
		Rect labelRect = new Rect(x + 20f + 26f, rect.y, rect.width - (x + 46f) - 140f, rect.height);
		Widgets.DrawHighlightIfMouseover(new Rect(x, rect.y, labelRect.xMax - x, rect.height));
		GUI.DrawTexture(fold, isOpen ? TexButton.Collapse : TexButton.Reveal);
		if (Widgets.ButtonInvisible(new Rect(x, rect.y, 20f, rect.height)) || Widgets.ButtonInvisible(labelRect))
		{
			if (!open.Remove(node.cat)) open.Add(node.cat);
			rowsDirty = true;
			(isOpen ? SoundDefOf.TabClose : SoundDefOf.TabOpen).PlayOneShotOnCamera();
		}

		// Tick / untick every shown item below.
		List<ThingDef> shown = node.allDefs.Where(Shown).Distinct().ToList();
		int tickedCount = shown.Count(ticked.Contains);
		MultiCheckboxState state = tickedCount == 0 ? MultiCheckboxState.Off : tickedCount == shown.Count ? MultiCheckboxState.On : MultiCheckboxState.Partial;
		PaintTick(new Rect(x + 22f, rect.y + 3f, 20f, 20f), state, on =>
		{
			if (on) ticked.UnionWith(shown);
			else ticked.ExceptWith(shown);
		});

		using (new TextBlock(TextAnchor.MiddleLeft))
			Widgets.Label(labelRect, node.cat.LabelCap.ToString().Truncate(labelRect.width));
		int limited = node.allDefs.Distinct().Count(d => original[d].Length > 0);
		using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleRight, ColoredText.SubtleGrayColor))
			Widgets.Label(new Rect(rect.xMax - 140f, rect.y, 136f, rect.height),
				"addLimitsHeaderCount".Translate(limited, node.allDefs.Distinct().Count()));
	}

	private void DrawItem(Rect rect, Row row)
	{
		ThingDef def = row.def;
		float x = rect.x + row.depth * IndentWidth;
		bool allowed = Allowed(def);

		Rect field = new Rect(rect.xMax - RightWidth, rect.y + 2f, FieldWidth, rect.height - 4f);
		Rect unit = new Rect(field.xMax + 4f, rect.y + 1f, UnitWidth, rect.height - 2f);
		Rect items = new Rect(unit.xMax + 4f, rect.y, ItemsWidth, rect.height);
		Rect status = new Rect(field.x - StatusWidth - 8f, rect.y, StatusWidth, rect.height);
		Rect check = new Rect(x + 22f, rect.y + 3f, 20f, 20f);
		Rect icon = new Rect(check.xMax + 4f, rect.y + 2f, 22f, 22f);
		Rect label = new Rect(icon.xMax + 4f, rect.y, status.x - icon.xMax - 8f, rect.height);

		PaintTick(check, ticked.Contains(def) ? MultiCheckboxState.On : MultiCheckboxState.Off, on =>
		{
			if (on) ticked.Add(def);
			else ticked.Remove(def);
		});

		Widgets.DefIcon(icon, def);
		string name = def.LabelCap; // not allowed here: greyed, the tooltip says why
		using (new TextBlock(TextAnchor.MiddleLeft, allowed ? Color.white : ColoredText.SubtleGrayColor))
			Widgets.Label(label, name.Truncate(label.width));
		TooltipHandler.TipRegion(label, () => allowed ? def.LabelCap.ToString() : def.LabelCap + "\n\n" + "addLimitsNotAllowedTip".Translate().ToString(), def.GetHashCode());
		if (Widgets.ButtonInvisible(label)) { if (!ticked.Remove(def)) ticked.Add(def); }

		int stored = LimitEngine.StoredCount(storage, def);
		int limitNow = LimitEngine.LimitOf(storage, def);
		using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
			Widgets.Label(status, $"{stored} / {(limitNow == LimitEngine.Unlimited ? "—" : limitNow.ToString())}");

		if (Changed(def)) Widgets.DrawBoxSolid(field.ExpandedBy(1f), new Color(0.9f, 0.75f, 0.2f, 0.45f));
		string before = text[def];
		string after = Widgets.TextField(field, before);
		if (after != before && (after.Length == 0 || IsLimitText(after)))
		{
			text[def] = after;
			if (onlyLimited) rowsDirty = true;
		}
		TooltipHandler.TipRegion(field, "addLimitsFieldTip".Translate());

		// Only the unit changes, never the number: here the player is filling in new numbers.
		if (LimitUnit.Button(unit, inStacks.Contains(def)) && !inStacks.Remove(def)) inStacks.Add(def);
		if (inStacks.Contains(def) && SetLimitWindow.TryParseLimit(text[def], def, true, out int n, out _) && n != LimitEngine.Unlimited)
		{
			using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
				Widgets.Label(items, ("= " + LimitSystemHelper.ItemsIn(def, n)).Truncate(items.width));
			TooltipHandler.TipRegion(items, "setLimitWindowStacksAre".Translate(LimitSystemHelper.ItemsIn(def, n), LimitSystemHelper.StackSize(def)));
		}
	}

	private void DrawFooter(Rect rect, bool enter)
	{
		// "Set all ticked to [  ] [items] Fill in"
		float y = rect.y;
		using (new TextBlock(TextAnchor.MiddleLeft))
		{
			string lbl = "addLimitsSetTicked".Translate(ticked.Count);
			float w = Text.CalcSize(lbl).x + 6f;
			Widgets.Label(new Rect(rect.x, y, w, 30f), lbl);
			Rect bulk = new Rect(rect.x + w, y + 1f, FieldWidth, 28f);
			string b = Widgets.TextField(bulk, bulkText);
			if (b.Length == 0 || IsLimitText(b)) bulkText = b;
			Rect unit = new Rect(bulk.xMax + 4f, y + 1f, UnitWidth, 28f);
			if (LimitUnit.Button(unit, bulkInStacks)) bulkInStacks = !bulkInStacks;
			Rect apply = new Rect(unit.xMax + 6f, y, 90f, 30f);
			if (ticked.Count == 0) DisabledButton(apply, "addLimitsApplyTicked".Translate(), "addLimitsNothingTicked".Translate());
			else
			{
				TooltipHandler.TipRegion(apply, "addLimitsApplyTickedTip".Translate());
				if (Widgets.ButtonText(apply, "addLimitsApplyTicked".Translate()))
				{
					ApplyToTicked(bulkText.Trim(), bulkInStacks);
					rowsDirty = true;
				}
			}
		}

		y += 40f;
		int changes = ChangeCount;
		Rect save = new Rect(rect.xMax - 180f, y, 180f, 34f);
		Rect cancel = new Rect(save.x - 126f, y, 120f, 34f);
		string cancelLabel = "CancelButton".Translate();
		if (changes == 0)
		{
			if (Widgets.ButtonText(cancel, cancelLabel)) Close();
			DisabledButton(save, "addLimitsNoChanges".Translate(), "addLimitsNoChangesTip".Translate());
			return;
		}
		TooltipHandler.TipRegion(cancel, "addLimitsCancelTip".Translate(ChangesText(changes)));
		if (Widgets.ButtonText(cancel, cancelLabel.Colorize(LosesChangesColor)))
		{
			Discard();
			return;
		}
		if (Widgets.ButtonText(save, "addLimitsSave".Translate(changes)) || enter) Save();
	}

	private static readonly Color LosesChangesColor = new(1f, 0.55f, 0.5f);

	/// <summary>A greyed button that does nothing; its tooltip says what is missing.</summary>
	private static void DisabledButton(Rect rect, string label, string tip)
	{
		GUI.color = new Color(0.55f, 0.55f, 0.55f, 0.7f);
		Widgets.DrawAtlas(rect, Widgets.ButtonBGAtlas);
		using (new TextBlock(GameFont.Small, TextAnchor.MiddleCenter, new Color(0.6f, 0.6f, 0.6f)))
			Widgets.Label(rect, label);
		GUI.color = Color.white;
		TooltipHandler.TipRegion(rect, tip);
	}

	// ---------------------------------------------------------------- tick boxes
	// Plain boxes with a tick (no red cross): ticking picks rows to fill in, it doesn't allow or forbid anything.

	private static readonly Texture2D TickTex = ContentFinder<Texture2D>.Get("UI/Widgets/CheckOn");
	private static readonly Texture2D PartialTex = ContentFinder<Texture2D>.Get("UI/Widgets/CheckPartial");

	private bool painting;
	private bool paintOn;

	/// <summary>A row's tick box. Like the game's allow list, press on one and drag over others to tick (or untick)
	/// them all: every box the mouse passes takes the state the first one got.</summary>
	private void PaintTick(Rect rect, MultiCheckboxState state, System.Action<bool> set)
	{
		Widgets.DrawBoxSolidWithOutline(rect, new Color(0.1f, 0.1f, 0.1f, 0.6f), new Color(0.6f, 0.6f, 0.6f));
		if (state == MultiCheckboxState.On) GUI.DrawTexture(rect.ContractedBy(2f), TickTex);
		else if (state == MultiCheckboxState.Partial) GUI.DrawTexture(rect.ContractedBy(2f), PartialTex);
		Widgets.DrawHighlightIfMouseover(rect);

		if (painting && !Input.GetMouseButton(0)) painting = false;
		if (!Mouse.IsOver(rect)) return;
		Event e = Event.current;
		if (e.type == EventType.MouseDown && e.button == 0)
		{
			painting = true;
			paintOn = state != MultiCheckboxState.On;
			set(paintOn);
			(paintOn ? SoundDefOf.Checkbox_TurnedOn : SoundDefOf.Checkbox_TurnedOff).PlayOneShotOnCamera();
			e.Use();
		}
		else if (painting && (state == MultiCheckboxState.On) != paintOn)
		{
			set(paintOn);
			(paintOn ? SoundDefOf.Checkbox_TurnedOn : SoundDefOf.Checkbox_TurnedOff).PlayOneShotOnCamera();
		}
	}

	/// <summary>Draws a tick box; true when clicked.</summary>
	private static bool Tick(Rect rect, MultiCheckboxState state)
	{
		Widgets.DrawBoxSolidWithOutline(rect, new Color(0.1f, 0.1f, 0.1f, 0.6f), new Color(0.6f, 0.6f, 0.6f));
		if (state == MultiCheckboxState.On) GUI.DrawTexture(rect.ContractedBy(2f), TickTex);
		else if (state == MultiCheckboxState.Partial) GUI.DrawTexture(rect.ContractedBy(2f), PartialTex);
		Widgets.DrawHighlightIfMouseover(rect);
		if (!Widgets.ButtonInvisible(rect)) return false;
		(state == MultiCheckboxState.On ? SoundDefOf.Checkbox_TurnedOff : SoundDefOf.Checkbox_TurnedOn).PlayOneShotOnCamera();
		return true;
	}

	/// <summary>Tick box with its label to the right; true when it changed.</summary>
	private static bool TickLabeled(Rect rect, string label, ref bool value)
	{
		Rect box = new Rect(rect.x, rect.y + (rect.height - 20f) / 2f, 20f, 20f);
		Rect text = new Rect(box.xMax + 6f, rect.y, rect.width - 26f, rect.height);
		using (new TextBlock(TextAnchor.MiddleLeft)) Widgets.Label(text, label);
		bool clicked = Tick(box, value ? MultiCheckboxState.On : MultiCheckboxState.Off) || Widgets.ButtonInvisible(text);
		if (clicked) value = !value;
		return clicked;
	}

	// ---------------------------------------------------------------- saving

	private static bool IsLimitText(string s)
	{
		s = s.Trim();
		if (s == "∞" || s == "-") return true;
		int start = s.StartsWith("-") ? 1 : 0;
		if (s.Length == start || s.Length > 9) return false;
		for (int i = start; i < s.Length; i++)
			if (s[i] < '0' || s[i] > '9') return false;
		return true;
	}

	/// <summary>Types a limit into an item's box, as the player would ("" = no limit). For tests.</summary>
	public void SetText(ThingDef def, string value)
	{
		if (text.ContainsKey(def)) text[def] = value;
	}

	/// <summary>Sets an item's items/stacks switch. For tests.</summary>
	public void SetUnit(ThingDef def, bool stacks)
	{
		if (stacks) inStacks.Add(def);
		else inStacks.Remove(def);
	}

	/// <summary>Ticks an item, as the player would. For tests.</summary>
	public void Tick(ThingDef def) => ticked.Add(def);

	/// <summary>"Set all ticked to <paramref name="value"/>", in items or in stacks.</summary>
	public void ApplyToTicked(string value, bool stacks = false)
	{
		foreach (ThingDef def in ticked)
		{
			text[def] = value;
			SetUnit(def, stacks);
		}
	}

	/// <summary>Whether the item is listed (the storage can hold it).</summary>
	public bool Lists(ThingDef def) => text.ContainsKey(def);

	/// <summary>Applies every changed box. Limits on items the storage doesn't allow ask whether to allow them too
	/// (<paramref name="allowDisallowed"/> answers that without asking, for tests).</summary>
	public void Save(bool? allowDisallowed = null)
	{
		var changes = new List<(ThingDef def, int limit)>();
		foreach (ThingDef def in text.Keys.Where(Changed))
		{
			string s = text[def].Trim();
			int limit = LimitEngine.Unlimited;
			if (s.Length > 0 && !SetLimitWindow.TryParseLimit(s, def, inStacks.Contains(def), out limit, out string error))
			{
				Messages.Message(def.LabelCap + ": " + error, MessageTypeDefOf.RejectInput, false);
				return;
			}
			changes.Add((def, limit));
		}
		if (changes.Count == 0)
		{
			return; // nothing to save: the Save button is grey, Enter does nothing
		}

		List<ThingDef> notAllowed = changes.Where(c => c.limit != LimitEngine.Unlimited && !Allowed(c.def)).Select(c => c.def).ToList();
		if (notAllowed.Count == 0 || settings == null)
		{
			Apply(changes, null);
			return;
		}
		if (allowDisallowed.HasValue)
		{
			Apply(changes, allowDisallowed.Value ? notAllowed : null);
			return;
		}
		Find.WindowStack.Add(new AllowItemsDialog(StorageName(storage), notAllowed,
			() => Apply(changes, notAllowed), () => Apply(changes, null)));
	}

	private void Apply(List<(ThingDef def, int limit)> changes, List<ThingDef> allow)
	{
		if (allow != null)
			foreach (ThingDef def in allow) settings.filter.SetAllow(def, true);
		foreach ((ThingDef def, int limit) in changes)
		{
			if (limit == LimitEngine.Unlimited) LimitSystemHelper.RemoveLimit(storage, def);
			else LimitSystemHelper.SetLimit(storage, LimitKeys.Of(def), limit, inStacks.Contains(def));
		}
		SoundDefOf.Tick_High.PlayOneShotOnCamera();
		closeWithoutAsking = true;
		Close();
	}

	public static string StorageName(ISlotGroupParent storage) =>
		storage is Zone zone ? zone.label : (storage as Thing)?.LabelCap ?? "";
}
