using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.Trackers.LimitTrackers;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace StorageItemLimiterMod.Source.Patches.UI;

[StaticConstructorOnStartup]
public static class LimitTextures
{
	public static readonly Texture2D Overlay = ContentFinder<Texture2D>.Get("UI/StorageItemLimiter/LimitsOverlay", false) ?? BaseContent.BadTex;
	public static readonly Texture2D Gizmo = ContentFinder<Texture2D>.Get("UI/StorageItemLimiter/LimitsGizmo", false) ?? BaseContent.BadTex;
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

/// <summary>
/// Limits on the map:
/// - badge: while any stockpile or storage building is selected, every limited storage shows how many limits it
///   has (red when something is over its limit);
/// - overlay (toggle): every limited storage shows its limits, "Steel 50/50", over-limit lines in red.
/// </summary>
public static class LimitMarkers
{
	private const int MaxLines = 3;
	private const int RefreshFrames = 30;

	private class Marker
	{
		public CellRect rect;
		public readonly List<(string text, bool over)> lines = new();
		public int limitCount;
		public bool anyOver;
	}

	private static readonly List<Marker> markers = new();
	private static readonly List<Rect> drawnLabels = new();
	private static int refreshedFrame = -9999;
	private static Map refreshedMap;

	private static readonly Color BadgeColor = new(0.33f, 0.29f, 0.72f, 0.92f);
	private static readonly Color OverColor = new(0.8f, 0.22f, 0.2f, 0.95f);
	private static readonly Color LabelBack = new(0f, 0f, 0f, 0.68f);

	public static void OnGUI()
	{
		if (Event.current.type != EventType.Repaint) return;
		Map map = Find.CurrentMap;
		if (map == null || WorldRendererUtility.WorldRendered) return;

		bool overlay = StorageItemLimiterModSettings.bShowLimitsOverlay;
		bool badges = !overlay && Find.Selector.SelectedObjects.Any(o => o is Zone_Stockpile or Building_Storage);
		if (!overlay && !badges) return;

		if (map != refreshedMap || Time.frameCount - refreshedFrame >= RefreshFrames) Refresh(map);

		drawnLabels.Clear();
		CellRect view = Find.CameraDriver.CurrentViewRect;
		bool showText = Find.CameraDriver.CurrentZoom < CameraZoomRange.Furthest;
		foreach (Marker m in markers)
		{
			if (!m.rect.Overlaps(view)) continue;
			if (overlay && showText) DrawLabel(m);
			else DrawBadge(m);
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
		Dictionary<string, int> limits = LimitSystemHelper.TableOf(storage)?.m_DataHolder;
		if (limits == null || limits.Count == 0) return;
		var marker = new Marker { rect = rect };
		foreach (KeyValuePair<string, int> entry in limits.OrderBy(e => e.Key))
		{
			ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(entry.Key);
			if (def == null || entry.Value == int.MaxValue) continue;
			int stored = LimitEngine.StoredCount(storage, def);
			bool over = stored > entry.Value;
			marker.limitCount++;
			marker.anyOver |= over;
			marker.lines.Add(($"{def.LabelCap} {stored}/{entry.Value}", over));
		}
		if (marker.limitCount == 0) return;
		// Over-limit lines first, so they are never hidden behind "+n more".
		marker.lines.Sort((a, b) => b.over.CompareTo(a.over));
		markers.Add(marker);
	}

	/// <summary>Top-right corner of a storage on screen.</summary>
	private static Vector2 TopRight(CellRect rect) => new Vector3(rect.maxX + 1, 0f, rect.maxZ + 1).MapToUIPosition();

	/// <summary>Top-left corner of a storage on screen.</summary>
	private static Vector2 TopLeft(CellRect rect) => new Vector3(rect.minX, 0f, rect.maxZ + 1).MapToUIPosition();

	private static void DrawBadge(Marker m)
	{
		Vector2 corner = TopRight(m.rect);
		var r = new Rect(corner.x - 11f, corner.y - 7f, 18f, 18f);
		Widgets.DrawBoxSolid(r, m.anyOver ? OverColor : BadgeColor);
		using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleCenter, Color.white))
			Widgets.Label(r, m.limitCount.ToString());
	}

	private static void DrawLabel(Marker m)
	{
		using (new TextBlock(GameFont.Tiny, TextAnchor.UpperLeft))
		{
			int shown = Mathf.Min(m.lines.Count, MaxLines);
			string more = m.lines.Count > MaxLines ? "limitsOverlayMore".Translate(m.lines.Count - MaxLines).ToString() : null;
			float width = 0f;
			for (int i = 0; i < shown; i++) width = Mathf.Max(width, Text.CalcSize(m.lines[i].text).x);
			if (more != null) width = Mathf.Max(width, Text.CalcSize(more).x);
			float lineHeight = Text.LineHeight;
			int rows = shown + (more != null ? 1 : 0);

			Vector2 corner = TopLeft(m.rect);
			var back = new Rect(corner.x, corner.y - rows * lineHeight - 4f, width + 8f, rows * lineHeight + 4f);
			// Storages next to each other: move this label up until it no longer covers an earlier one.
			for (int guard = 0; guard < 20; guard++)
			{
				Rect hit = drawnLabels.FirstOrDefault(r => r.Overlaps(back));
				if (hit.width <= 0f) break;
				back.y = hit.y - back.height - 2f;
			}
			drawnLabels.Add(back);
			Widgets.DrawBoxSolid(back, LabelBack);
			for (int i = 0; i < rows; i++)
			{
				var line = new Rect(back.x + 4f, back.y + 2f + i * lineHeight, width + 2f, lineHeight);
				bool isMore = i >= shown;
				GUI.color = isMore ? Color.gray : m.lines[i].over ? ColorLibrary.RedReadable : Color.white;
				Widgets.Label(line, isMore ? more : m.lines[i].text);
			}
			GUI.color = Color.white;
		}
	}
}
