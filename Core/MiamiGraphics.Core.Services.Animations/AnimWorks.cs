using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.Services.Overlays;

namespace MiamiGraphics.Core.Services.Animations;

public static class AnimWorks
{
	public const string MergedRpfName = "miami_anims.rpf";

	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public const float TransitionSeconds = 0.1f;

	public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "anim_works");

	public static string GameCacheDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "cache", "anims");

	private static string WorkFile(string id)
	{
		return Path.Combine(Root, id + ".json");
	}

	public static List<AnimWork> List()
	{
		if (!Directory.Exists(Root))
		{
			return new List<AnimWork>();
		}
		List<AnimWork> list = new List<AnimWork>();
		foreach (string item in Directory.EnumerateFiles(Root, "*.json"))
		{
			AnimWork animWork = Load(Path.GetFileNameWithoutExtension(item));
			if (animWork != null)
			{
				list.Add(animWork);
			}
		}
		return list.OrderByDescending((AnimWork w) => w.CreatedAt).ToList();
	}

	public static AnimWork? Load(string id)
	{
		if (string.IsNullOrWhiteSpace(id) || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains(".."))
		{
			return null;
		}
		try
		{
			return File.Exists(WorkFile(id)) ? JsonSerializer.Deserialize<AnimWork>(File.ReadAllText(WorkFile(id))) : null;
		}
		catch
		{
			return null;
		}
	}

	public static void Save(AnimWork w)
	{
		w.UpdatedAt = DateTime.UtcNow;
		w.Version++;
		Directory.CreateDirectory(Root);
		string text = WorkFile(w.Id) + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(w, JsonOpts));
		File.Move(text, WorkFile(w.Id), overwrite: true);
	}

	public static void Delete(string id)
	{
		if (Load(id) != null)
		{
			File.Delete(WorkFile(id));
		}
	}

	public static AnimWork Create(AnimItem target, AnimItem source, string? name)
	{
		AnimWork animWork = new AnimWork
		{
			Id = DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6),
			Name = (string.IsNullOrWhiteSpace(name) ? (source.Title + " вместо " + target.Title) : name.Trim()),
			Target = target.Key,
			Source = source.Key,
			CreatedAt = DateTime.UtcNow
		};
		Save(animWork);
		return animWork;
	}

	public static byte[]? ReadFromGame(string gtaRoot, AnimItem item)
	{
		string path = Path.Combine(GameCacheDir, item.File);
		if (File.Exists(path))
		{
			return File.ReadAllBytes(path);
		}
		byte[] array = OverlayWorks.ReadFromGame(gtaRoot, item.Src, item.File);
		if (array == null)
		{
			return null;
		}
		Directory.CreateDirectory(GameCacheDir);
		File.WriteAllBytes(path, array);
		return array;
	}

	private static Dictionary<string, AnimWork> Active(IEnumerable<AnimWork> works)
	{
		Dictionary<string, AnimWork> dictionary = new Dictionary<string, AnimWork>(StringComparer.OrdinalIgnoreCase);
		foreach (AnimWork item in from w in works
			where w.Installed
			orderby w.UpdatedAt
			select w)
		{
			dictionary[item.Target] = item;
		}
		return dictionary;
	}

	public static List<(AnimItem Transition, AnimWork Work)> Transitions(IEnumerable<AnimWork> works)
	{
		List<(AnimItem, AnimWork)> list = new List<(AnimItem, AnimWork)>();
		Dictionary<string, AnimWork> dictionary = new Dictionary<string, AnimWork>(StringComparer.OrdinalIgnoreCase);
		foreach (AnimWork item2 in Active(works).Values.OrderBy((AnimWork w) => w.UpdatedAt))
		{
			AnimItem animItem = AnimCatalog.Find(item2.Target);
			if (animItem == null)
			{
				continue;
			}
			foreach (string item3 in new string[2] { animItem.Intro, animItem.Outro }.OfType<string>())
			{
				dictionary[item3] = item2;
			}
		}
		foreach (var (key, item) in dictionary)
		{
			AnimItem animItem2 = AnimCatalog.FindTransition(key);
			if (animItem2 != null && animItem2.Game == 0)
			{
				list.Add((animItem2, item));
			}
		}
		return list;
	}

	public static IEnumerable<AnimItem> Needed(IEnumerable<AnimWork> works)
	{
		return from g in Active(works).Values.SelectMany((AnimWork w) => new AnimItem[2]
			{
				AnimCatalog.Find(w.Target),
				AnimCatalog.Find(w.Source)
			}).Concat(from t in Transitions(works)
				select t.Transition).OfType<AnimItem>()
				.GroupBy((AnimItem i) => i.File, StringComparer.OrdinalIgnoreCase)
			select g.First();
	}

	public static byte[]? BuildRpf(IEnumerable<AnimWork> works, Func<AnimItem, byte[]?> ycd, List<string> skipped)
	{
		List<(AnimItem, AnimWork, float)> source = Active(works).Values.Select((AnimWork w) => (Dict: AnimCatalog.Find(w.Target), Work: w, Seconds: 0f)).Concat(from t in Transitions(works)
			select (Dict: t.Transition, Work: t.Work, Seconds: 0.1f)).ToList();
		skipped.AddRange(source.Where(((AnimItem Dict, AnimWork Work, float Seconds) j) => j.Dict == null).Select(((AnimItem Dict, AnimWork Work, float Seconds) j) => j.Work.Name));
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (IGrouping<string, (AnimItem, AnimWork, float)> item2 in source.Where(((AnimItem Dict, AnimWork Work, float Seconds) j) => j.Dict != null).GroupBy(((AnimItem Dict, AnimWork Work, float Seconds) j) => j.Dict.File, StringComparer.OrdinalIgnoreCase))
		{
			AnimItem item = item2.First().Item1;
			byte[] array = ycd(item);
			if (array == null)
			{
				skipped.AddRange(item2.Where(((AnimItem Dict, AnimWork Work, float Seconds) j) => j.Seconds == 0f).Select(((AnimItem Dict, AnimWork Work, float Seconds) j) => j.Work.Name));
				continue;
			}
			List<AnimClipSwap.Swap> list = new List<AnimClipSwap.Swap>();
			foreach (var item3 in item2)
			{
				AnimItem animItem = AnimCatalog.Find(item3.Item2.Source);
				byte[] array2 = ((animItem == null) ? null : ycd(animItem));
				if (array2 == null)
				{
					if (item3.Item3 == 0f)
					{
						skipped.Add(item3.Item2.Name);
					}
				}
				else
				{
					list.Add(new AnimClipSwap.Swap(item3.Item1.Clip, array2, animItem.Clip, item3.Item3));
				}
			}
			if (list.Count > 0)
			{
				dictionary[item.File] = AnimClipSwap.Apply(array, list);
			}
		}
		if (dictionary.Count == 0)
		{
			return null;
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_anims_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			SyntheticArmorRpfBuilder.BuildRoot(text, dictionary.Select((KeyValuePair<string, byte[]> kv) => new SyntheticArmorRpfBuilder.FileEntry
			{
				FileName = kv.Key,
				FileBytes = kv.Value,
				IsResource = true
			}).ToList());
			return File.ReadAllBytes(text);
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}
}
