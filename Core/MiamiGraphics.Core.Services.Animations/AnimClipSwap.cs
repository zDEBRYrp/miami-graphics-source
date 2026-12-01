using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Animations;

public static class AnimClipSwap
{
	public readonly record struct Swap(string TargetClip, byte[] SourceYcd, string SourceClip, float MaxSeconds = 0f);

	public static YcdFile Load(byte[] ycdBytes)
	{
		YcdFile ycdFile = RpfFile.GetResourceFile<YcdFile>(ycdBytes) ?? throw new InvalidDataException("не ycd");
		if (ycdFile.ClipDictionary == null)
		{
			throw new InvalidDataException("в ycd нет словаря клипов");
		}
		ycdFile.InitDictionaries();
		foreach (AnimationMapEntry item in AnimEntries(ycdFile.ClipDictionary))
		{
			if (item.Animation != null)
			{
				item.Animation.KeepSequenceData = true;
			}
		}
		foreach (ClipMapEntry item2 in Entries(ycdFile.ClipDictionary))
		{
			if (item2.Clip == null)
			{
				continue;
			}
			foreach (Animation item3 in AnimsOf(item2.Clip))
			{
				item3.KeepSequenceData = true;
			}
		}
		return ycdFile;
	}

	public static ClipMapEntry? FindClip(YcdFile ycd, string clip)
	{
		return Entries(ycd.ClipDictionary).FirstOrDefault((ClipMapEntry e) => string.Equals(e.Clip?.ShortName, clip, StringComparison.OrdinalIgnoreCase));
	}

	public static float Duration(YcdFile ycd, string clip)
	{
		ClipBase clipBase = FindClip(ycd, clip)?.Clip;
		if (!(clipBase is ClipAnimation clipAnimation))
		{
			if (!(clipBase is ClipAnimationList { Duration: var duration }))
			{
				return 0f;
			}
			return duration;
		}
		return (clipAnimation.EndTime - clipAnimation.StartTime) / ((clipAnimation.Rate > 0f) ? clipAnimation.Rate : 1f);
	}

	public static byte[] Apply(byte[] targetYcd, IEnumerable<Swap> swaps)
	{
		YcdFile ycdFile = Load(targetYcd);
		ClipDictionary clipDictionary = ycdFile.ClipDictionary;
		List<ClipMapEntry> list = Entries(clipDictionary).ToList();
		List<AnimationMapEntry> list2 = AnimEntries(clipDictionary).ToList();
		foreach (Swap s in swaps)
		{
			ClipMapEntry clipMapEntry = list.FirstOrDefault((ClipMapEntry e) => string.Equals(e.Clip?.ShortName, s.TargetClip, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("В словаре нет клипа " + s.TargetClip);
			ClipBase clipBase = FindClip(Load(s.SourceYcd), s.SourceClip)?.Clip ?? throw new InvalidDataException("В словаре источника нет клипа " + s.SourceClip);
			List<Animation> old = AnimsOf(clipMapEntry.Clip).ToList();
			int num = 0;
			foreach (Animation item in AnimsOf(clipBase))
			{
				MetaHash h;
				do
				{
					h = JenkHash.GenHash($"miami_{clipMapEntry.Clip.ShortName}_{num++}");
				}
				while (list2.Any((AnimationMapEntry e) => (uint)e.Hash == (uint)h));
				item.Hash = h;
				list2.Add(new AnimationMapEntry
				{
					Hash = h,
					Animation = item
				});
			}
			clipBase.Name = clipMapEntry.Clip.Name;
			clipBase.Hash = clipMapEntry.Hash;
			if (s.MaxSeconds > 0f)
			{
				Trim(clipBase, s.MaxSeconds);
			}
			clipMapEntry.Clip = clipBase;
			HashSet<Animation> used = new HashSet<Animation>(list.SelectMany((ClipMapEntry e) => (e.Clip != null) ? AnimsOf(e.Clip) : Enumerable.Empty<Animation>()));
			list2.RemoveAll((AnimationMapEntry e) => e.Animation != null && old.Contains(e.Animation) && !used.Contains(e.Animation));
		}
		foreach (ClipMapEntry item2 in list)
		{
			item2.Next = null;
		}
		foreach (AnimationMapEntry item3 in list2)
		{
			item3.NextEntry = null;
		}
		clipDictionary.CreateAnimationsMap(list2.ToArray());
		clipDictionary.CreateClipsMap(list.ToArray());
		clipDictionary.BuildMaps();
		clipDictionary.UpdateUsageCounts();
		return ycdFile.Save();
	}

	private static void Trim(ClipBase clip, float seconds)
	{
		if (!(clip is ClipAnimation clipAnimation))
		{
			if (clip is ClipAnimationList clipAnimationList)
			{
				clipAnimationList.Duration = Math.Min(clipAnimationList.Duration, seconds);
				foreach (ClipAnimationsEntry item in clipAnimationList.Animations?.Data ?? new List<ClipAnimationsEntry>())
				{
					if (item != null)
					{
						item.EndTime = Math.Min(item.EndTime, item.StartTime + seconds * ((item.Rate > 0f) ? item.Rate : 1f));
					}
				}
			}
		}
		else
		{
			clipAnimation.EndTime = Math.Min(clipAnimation.EndTime, clipAnimation.StartTime + seconds * ((clipAnimation.Rate > 0f) ? clipAnimation.Rate : 1f));
		}
		clip.Tags = new ClipTagList();
	}

	public static IEnumerable<ClipMapEntry> Entries(ClipDictionary dict)
	{
		ClipMapEntry[] array = dict.Clips?.data_items ?? Array.Empty<ClipMapEntry>();
		foreach (ClipMapEntry clipMapEntry in array)
		{
			for (ClipMapEntry x = clipMapEntry; x != null; x = x.Next)
			{
				yield return x;
			}
		}
	}

	private static IEnumerable<AnimationMapEntry> AnimEntries(ClipDictionary dict)
	{
		AnimationMapEntry[] array = dict.Animations?.Animations?.data_items ?? Array.Empty<AnimationMapEntry>();
		foreach (AnimationMapEntry animationMapEntry in array)
		{
			for (AnimationMapEntry x = animationMapEntry; x != null; x = x.NextEntry)
			{
				yield return x;
			}
		}
	}

	private static IEnumerable<Animation> AnimsOf(ClipBase clip)
	{
		if (!(clip is ClipAnimation clipAnimation))
		{
			if (clip is ClipAnimationList { Animations: var animations })
			{
				return (animations?.Data ?? new List<ClipAnimationsEntry>()).Select((ClipAnimationsEntry e) => e?.Animation).OfType<Animation>();
			}
		}
		else if (clipAnimation.Animation != null)
		{
			return new Animation[1] { clipAnimation.Animation };
		}
		return Enumerable.Empty<Animation>();
	}
}
