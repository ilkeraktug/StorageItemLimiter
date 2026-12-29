using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.Trackers.LimitTrackers;
using StorageItemLimiterMod.Source.UI;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace StorageItemLimiterMod.Source.Patches.UI;

[StaticConstructorOnStartup]
public static class LimitTextures
{
	public static readonly Texture2D Overlay = ContentFinder<Texture2D>.Get("UI/StorageItemLimiter/LimitsOverlay", false) ?? BaseContent.BadTex;
	public static readonly Texture2D Gizmo = ContentFinder<Texture2D>.Get("UI/StorageItemLimiter/LimitsGizmo", false) ?? BaseContent.BadTex;
	public static readonly Texture2D Circle = ContentFinder<Texture2D>.Get("UI/Widgets/RadioButOn", false) ?? BaseContent.WhiteTex;
	public static readonly Texture2D[] Mouse =
	{
		ContentFinder<Texture2D>.Get("UI/StorageItemLimiter/MouseLeft", false) ?? BaseContent.BadTex,
		ContentFinder<Texture2D>.Get("UI/StorageItemLimiter/MouseRight", false) ?? BaseContent.BadTex,
		ContentFinder<Texture2D>.Get("UI/StorageItemLimiter/MouseMiddle", false) ?? BaseContent.BadTex,
	};
}

/// <summary>"Show storage limits" toggle in the bottom-right overlay row, next to the game's own overlays.</summary>
[HarmonyPatch(typeof(PlaySettings), nameof(PlaySettings.DoPlaySettingsGlobalControls))]
public static class PlaySettings_LimitsOverlay_Patch
{
	public static void Postfix(WidgetRow row, bool worldView)
	{
		if (worldView || row == null) return;
		bool on = StorageItemLimiterModSettings.bShowLimitsOverlay;
		row.ToggleableIcon(ref on, LimitTextures.Overlay, "limitsOverlayTip".Translate(), SoundDefOf.Mouseover_ButtonToggle);
		if (on == StorageItemLimiterModSettings.bShowLimitsOverlay) return;
		StorageItemLimiterModSettings.bShowLimitsOverlay = on;
		LoadedModManager.GetMod<Core.Mod.StorageItemLimiterMod>()?.WriteSettings();
	}
}

/// <summary>Drawn first (prefix), so colonist names, gizmos and windows drawn afterwards cover the markers.</summary>
[HarmonyPatch(typeof(MapInterface), nameof(MapInterface.MapInterfaceOnGUI_BeforeMainTabs))]
public static class MapInterface_LimitMarkers_Patch
{
	public static void Prefix() => LimitMarkers.OnGUI();
}

/// <summary>Clicks on a marker, handled with the map clicks: after windows and gizmos had theirs, before selecting.</summary>
[HarmonyPatch]
public static class MapInterface_LimitMarkerClicks_Patch
{
	public static IEnumerable<MethodBase> TargetMethods()
	{
		foreach (string name in new[] { "HandleMapClicks", "HandleLowPriorityInput" })
		{
			MethodInfo m = AccessTools.Method(typeof(MapInterface), name);
			if (m != null) yield return m;
		}
	}

	public static void Prefix() => LimitMarkers.HandleClick();
}

/// <summary>
/// Limits on the map:
/// - badge: while any stockpile or storage building is selected, a storage with something over its limit shows a
///   red "!" (nothing when everything is within its limits);
/// - overlay (toggle): every limited storage gets a small label. Up to 2 limits: those lines. More: the over-limit
///   lines (at most 2) and a summary ("24 limits, all ok"). Zoomed all the way out: the summary only.
/// Hovering a badge or label lists every limit by category; clicking it opens the storage's Limits tab.
/// </summary>
public static class LimitMarkers
{
	private const int MaxLines = 2;
	private const int RefreshFrames = 30;

	private class Marker
	{
		public ISlotGroupParent storage;
		public CellRect rect;
		public readonly List<(ThingDef def, string text, bool over)> lines = new();
		public int overCount;
		public string tip;
		public Rect hit;
	}

	private static readonly List<Marker> markers = new();
	private static readonly List<Rect> drawnLabels = new();
	private static int refreshedFrame = -9999;
	private static int drawnFrame = -1;
	private static Map refreshedMap;

	private static readonly Color OverColor = new(0.8f, 0.22f, 0.2f, 0.95f);
	private static readonly Color LabelBack = new(0f, 0f, 0f, 0.68f);
	private static readonly Color SummaryColor = new(0.8f, 0.8f, 0.8f);

	private static bool Active(out bool overlay)
	{
		overlay = StorageItemLimiterModSettings.bShowLimitsOverlay;
		Map map = Find.CurrentMap;
#if RW_1_5
		if (map == null || WorldRendererUtility.WorldRenderedNow) return false;
#else
		if (map == null || WorldRendererUtility.WorldRendered) return false;
#endif
		return overlay || Find.Selector.SelectedObjects.Any(o => o is Zone_Stockpile or Building_Storage);
	}

	public static void OnGUI()
	{
		if (Event.current.type != EventType.Repaint) return;
		if (!Active(out bool overlay)) return;
		Map map = Find.CurrentMap;
		if (map != refreshedMap || Time.frameCount - refreshedFrame >= RefreshFrames) Refresh(map);

		drawnLabels.Clear();
		drawnFrame = Time.frameCount;
		CellRect view = Find.CameraDriver.CurrentViewRect;
		bool zoomedOut = Find.CameraDriver.CurrentZoom >= CameraZoomRange.Furthest;
		foreach (Marker m in markers)
		{
			m.hit = default;
			if (!m.rect.Overlaps(view)) continue;
			m.hit = overlay ? DrawLabel(m, zoomedOut) : DrawBadge(m);
			if (m.hit.width > 0f) TooltipHandler.TipRegion(m.hit, m.tip);
		}
	}

	public static void HandleClick()
	{
		Event e = Event.current;
		if (e.type != EventType.MouseDown || e.button != 0) return;
		if (Time.frameCount - drawnFrame > 2 || !Active(out _)) return;
		foreach (Marker m in markers)
		{
			if (m.hit.width <= 0f || !Mouse.IsOver(m.hit)) continue;
			Find.Selector.ClearSelection();
			Find.Selector.Select(m.storage, true, false);
			InspectPaneUtility.OpenTab(typeof(ITab_Limits));
			SoundDefOf.Click.PlayOneShotOnCamera();
			e.Use();
			return;
		}
	}

	private static void Refresh(Map map)
	{
		refreshedMap = map;
		refreshedFrame = Time.frameCount;
		markers.Clear();

		foreach (Zone zone in map.zoneManager.AllZones)
			if (zone is Zone_Stockpile stockpile && zone.Cells.Count > 0)
				Add(stockpile, CellRect.FromLimits(zone.Cells.Min(c => c.x), zone.Cells.Min(c => c.z), zone.Cells.Max(c => c.x), zone.Cells.Max(c => c.z)));

		var seenGroups = new HashSet<StorageGroup>();
		foreach (Building_Storage building in StorageLimitTracker.ThingLimitsByStorage.Keys)
		{
			if (!building.Spawned || building.Map != map) continue;
			// Linked shelves counted as one show one marker for the group.
			if (StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage && building.storageGroup != null && !seenGroups.Add(building.storageGroup)) continue;
			Add(building, building.OccupiedRect());
		}
	}

	private static void Add(ISlotGroupParent storage, CellRect rect)
	{
		List<(ThingDef def, int limit)> limits = LimitSystemHelper.LimitsOf(storage);
		if (limits.Count == 0) return;
		var marker = new Marker { storage = storage, rect = rect };
		foreach ((ThingDef def, int limit) in limits)
		{
			int stored = LimitEngine.StoredCount(storage, def);
			bool over = stored > limit;
			if (over) marker.overCount++;
			marker.lines.Add((def, $"{def.LabelCap} {stored}/{limit}", over));
		}
		// Over-limit lines first.
		marker.lines.Sort((a, b) => b.over.CompareTo(a.over));
		marker.tip = Tip(storage, marker);
		markers.Add(marker);
	}

	/// <summary>Hover text: the storage's name, then every limit grouped by category, over-limit ones in red.</summary>
	private static string Tip(ISlotGroupParent storage, Marker m)
	{
		var sb = new StringBuilder();
		sb.AppendLine(AddLimitsWindow.StorageName(storage).AsTipTitle());
		foreach (var group in m.lines.GroupBy(l => ITab_Limits.TopCategory(l.def)))
		{
			sb.AppendLine();
			string title = (group.Key?.LabelCap.ToString() ?? "limitsTabOtherGroup".Translate().ToString()) + $" ({group.Count()})";
			sb.AppendLine(title.Colorize(ColoredText.SubtleGrayColor));
			foreach (var line in group.OrderByDescending(l => l.over).ThenBy(l => l.def.label))
			{
				string text = line.over ? line.text.Colorize(ColorLibrary.RedReadable) : line.text;
				if (LimitSystemHelper.IsInStacks(storage, line.def, out int stacks))
					text += $" ({LimitUnit.StacksText(stacks)})".Colorize(ColoredText.SubtleGrayColor);
				sb.AppendLine("  " + text);
			}
		}
		sb.AppendLine();
		sb.Append("limitsOverlayClickTip".Translate().ToString().Colorize(ColoredText.SubtleGrayColor));
		return sb.ToString();
	}

	/// <summary>Top-right corner of a storage on screen.</summary>
	private static Vector2 TopRight(CellRect rect) => new Vector3(rect.maxX + 1, 0f, rect.maxZ + 1).MapToUIPosition();

	/// <summary>Top-left corner of a storage on screen.</summary>
	private static Vector2 TopLeft(CellRect rect) => new Vector3(rect.minX, 0f, rect.maxZ + 1).MapToUIPosition();

	/// <summary>Red "!" when something is over its limit; nothing otherwise.</summary>
	private static Rect DrawBadge(Marker m)
	{
		if (m.overCount == 0) return default;
		Vector2 corner = TopRight(m.rect);
		var r = new Rect(corner.x - 11f, corner.y - 9f, 20f, 20f);
		GUI.color = OverColor;
		GUI.DrawTexture(r, LimitTextures.Circle);
		GUI.color = Color.white;
		using (new TextBlock(GameFont.Small, TextAnchor.MiddleCenter, Color.white))
			Widgets.Label(r, "!");
		return r;
	}

	private static Rect DrawLabel(Marker m, bool zoomedOut)
	{
		// Up to 2 limits: all shown. More: the over-limit ones (at most 2) and a summary line.
		var shown = new List<(string text, Color color)>();
		int total = m.lines.Count;
		bool summary = zoomedOut || total > MaxLines;
		if (!summary)
			foreach (var l in m.lines) shown.Add((l.text, l.over ? ColorLibrary.RedReadable : Color.white));
		else
		{
			if (!zoomedOut)
				foreach (var l in m.lines.Where(l => l.over).Take(MaxLines)) shown.Add((l.text, ColorLibrary.RedReadable));
			string line = m.overCount == 0
				? "limitsOverlaySummaryOk".Translate(total)
				: "limitsOverlaySummaryOver".Translate(total, m.overCount);
			shown.Add((line, m.overCount > 0 && zoomedOut ? ColorLibrary.RedReadable : SummaryColor));
		}

		using (new TextBlock(GameFont.Tiny, TextAnchor.UpperLeft))
		{
			float width = shown.Max(l => Text.CalcSize(l.text).x);
			float lineHeight = Text.LineHeight;
			Vector2 corner = TopLeft(m.rect);
			var back = new Rect(corner.x, corner.y - shown.Count * lineHeight - 4f, width + 10f, shown.Count * lineHeight + 4f);
			// Storages next to each other: move this label up until it no longer covers an earlier one.
			for (int guard = 0; guard < 20; guard++)
			{
				Rect hit = drawnLabels.FirstOrDefault(r => r.Overlaps(back));
				if (hit.width <= 0f) break;
				back.y = hit.y - back.height - 2f;
			}
			drawnLabels.Add(back);

			Widgets.DrawBoxSolid(back, LabelBack);
			if (Mouse.IsOver(back)) Widgets.DrawHighlight(back);
			if (m.overCount > 0) Widgets.DrawBoxSolid(new Rect(back.x, back.y, 2f, back.height), OverColor);
			for (int i = 0; i < shown.Count; i++)
			{
				GUI.color = shown[i].color;
				Widgets.Label(new Rect(back.x + 6f, back.y + 2f + i * lineHeight, width + 2f, lineHeight), shown[i].text);
			}
			GUI.color = Color.white;
			return back;
		}
	}
}
