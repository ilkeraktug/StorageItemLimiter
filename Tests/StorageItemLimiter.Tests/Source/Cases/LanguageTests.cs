using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using StorageItemLimiterTests.Framework;
using UnityEngine;
using Verse;

namespace StorageItemLimiterTests.Cases;

/// <summary>The mod's translations: the game finds each language folder, every text is there and fits its place.</summary>
public static class LanguageTests
{
	private static ModContentPack Mod => LoadedModManager.RunningModsListForReading.First(m => m.PackageId.ToLowerInvariant() == "ilkeraktug.storageitemlimitermod");

	/// <summary>The languages the mod ships, by folder, as the game loaded them (null: the game doesn't know the folder).</summary>
	public static List<(string folder, LoadedLanguage lang)> Shipped()
	{
		var result = new List<(string, LoadedLanguage)>();
		foreach (string dir in Directory.GetDirectories(Path.Combine(Mod.RootDir, "Languages")).OrderBy(d => d))
		{
			string folder = Path.GetFileName(dir);
			LoadedLanguage lang = LanguageDatabase.AllLoadedLanguages.FirstOrDefault(l => l.folderName == folder || l.LegacyFolderName == folder);
			lang?.LoadData();
			result.Add((folder, lang));
		}
		return result;
	}

	private static Dictionary<string, string> Texts(string folder) =>
		XDocument.Load(Path.Combine(Mod.RootDir, "Languages", folder, "Keyed", "strings.xml")).Root.Elements().ToDictionary(e => e.Name.LocalName, e => e.Value);

	[SilTest("languages.load_and_fit", PassesWithoutMod = true /* texts only, no patch involved */, About = "Every shipped language: the game loads it, uses our text for every key, and the texts fit their buttons and columns.")]
	static IEnumerable<object> LoadAndFit(TestContext t)
	{
		LoadedLanguage before = LanguageDatabase.activeLanguage;
		KeepGui = () => Check(t);
		done = false;
		Arena.OnGui = KeepGui; // text sizes can only be measured while the game draws
		try
		{
			yield return Wait.DrawnFrames(5);
		}
		finally
		{
			Arena.OnGui = null;
			LanguageDatabase.activeLanguage = before;
		}
		t.Expect(done, "the check never ran");
	}

	private static System.Action KeepGui;
	private static bool done;

	private static void Check(TestContext t)
	{
		if (done) return;
		done = true;
		LoadedLanguage before = LanguageDatabase.activeLanguage;
		try
		{
			List<(string folder, LoadedLanguage lang)> shipped = Shipped();
			t.Info($"{shipped.Count} languages: {string.Join(", ", shipped.Select(s => s.folder))}");
			foreach ((string folder, LoadedLanguage lang) in shipped)
			{
				t.Expect(lang != null, $"{folder}: the game has no language with this folder name");
				if (lang == null) continue;
				LanguageDatabase.activeLanguage = lang;
				foreach (KeyValuePair<string, string> text in Texts(folder))
				{
					bool found = lang.TryGetTextFromKey(text.Key, out TaggedString got);
					if (!found || got.RawText != text.Value.Replace("\\n", "\n")) t.Expect(false, $"{folder}: {text.Key} is '{(found ? got.RawText : "missing")}'");
				}

				void Fits(string what, string text, float width, GameFont font = GameFont.Small)
				{
					using (new TextBlock(font))
					{
						float w = Text.CalcSize(text).x;
						t.Expect(w <= width, $"{folder}: {what} '{text}' is {w:0} wide, room for {width:0}");
					}
				}

				// Set limits window
				Fits("column", "addLimitsColStored".Translate(), 112f, GameFont.Tiny);
				Fits("column", "addLimitsColLimit".Translate(), 64f, GameFont.Tiny);
				Fits("tick box", "addLimitsOnlyAllowed".Translate(), 153f);
				Fits("tick box", "addLimitsOnlyLimited".Translate(), 161f);
				Fits("unit", "limitUnitItems".Translate(), 58f, GameFont.Tiny);
				Fits("unit", "limitUnitStacks".Translate(), 58f, GameFont.Tiny);
				Fits("bulk line", "addLimitsSetTicked".Translate(999), 380f);
				Fits("button", "addLimitsApplyTicked".Translate(), 84f);
				Fits("button", "addLimitsNoChanges".Translate(), 174f);
				Fits("button", "addLimitsSave".Translate(99), 174f);
				Fits("button", "addLimitsDiscard".Translate(), 170f);
				Fits("button", "addLimitsKeepEditing".Translate(), 170f);
				Fits("question", "addLimitsDiscardAsk".Translate("addLimitsChanges".Translate(99)), 384f);
				Fits("button", "addLimitsAllowYes".Translate(), 142f);
				Fits("button", "addLimitsAllowNo".Translate(), 142f);
				using (new TextBlock(GameFont.Tiny))
				{
					float h = Text.CalcHeight("addLimitsHelp".Translate(), 624f);
					t.Expect(h <= 2f * Text.LineHeight + 1f, $"{folder}: the help text needs more than 2 lines ({h:0})");
				}

				// Limits tab and limit window
				Fits("tab", "limitsTabLabel".Translate(), 70f);
				Fits("button", "limitsTabClearAll".Translate(), 82f);
				Fits("button", "limitStacks".Translate(20), 64f, GameFont.Tiny);
				Fits("button", "limitOneStack".Translate(), 64f, GameFont.Tiny);
				Fits("button", "setLimitNoLimitButton".Translate(), 134f);
				Fits("tip", "setLimitWindowTip".Translate(), 284f, GameFont.Tiny);
				Fits("tip", "setLimitWindowStacksAre".Translate(1500, 75), 284f, GameFont.Tiny);
			}
		}
		finally
		{
			LanguageDatabase.activeLanguage = before;
		}
	}
}
