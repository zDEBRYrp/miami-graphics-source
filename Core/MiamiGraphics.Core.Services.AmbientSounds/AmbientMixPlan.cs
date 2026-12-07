using System;
using System.Collections.Generic;
using System.Linq;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed class AmbientMixPlan
{
	public IReadOnlyDictionary<string, AmbientChannelPlan> Channels { get; }

	private AmbientMixPlan(Dictionary<string, AmbientChannelPlan> channels)
	{
		Channels = channels;
	}

	public HashSet<uint> AllTargets()
	{
		return Channels.Values.SelectMany((AmbientChannelPlan c) => c.Targets).ToHashSet();
	}

	public static uint OwnCategory(RelSound s)
	{
		RelSoundHeader header = s.Header;
		if (header == null)
		{
			return 0u;
		}
		uint value = header.Flags.Value;
		if ((value & 0xFF00) == 43520 || (value & 0x8000) == 0)
		{
			return 0u;
		}
		return header.Category;
	}

	public static AmbientMixPlan Build(byte[] soundsDat54)
	{
		RelFile relFile = new RelFile();
		relFile.Load(soundsDat54, null);
		return Build(relFile);
	}

	public static AmbientMixPlan Build(RelFile sounds, IEnumerable<AmbientChannel>? channels = null)
	{
		RelData[] relDatas = sounds.RelDatas;
		List<RelSound> obj = ((relDatas != null) ? relDatas.OfType<RelSound>().ToList() : null) ?? new List<RelSound>();
		Dictionary<uint, RelSound> dictionary = new Dictionary<uint, RelSound>();
		foreach (RelSound item in obj)
		{
			dictionary.TryAdd(item.NameHash, item);
		}
		Dictionary<uint, List<uint>> dictionary2 = new Dictionary<uint, List<uint>>();
		foreach (RelSound value2 in dictionary.Values)
		{
			MetaHash[] array = value2.ChildSoundsHashes ?? Array.Empty<MetaHash>();
			foreach (MetaHash metaHash in array)
			{
				if (!dictionary2.TryGetValue(metaHash, out var value))
				{
					value = (dictionary2[metaHash] = new List<uint>());
				}
				if (!value.Contains(value2.NameHash))
				{
					value.Add(value2.NameHash);
				}
			}
		}
		HashSet<uint> exclude = OtherTweaksRules.CollisionSounds.Select(((uint Sound, short Volume) x) => x.Sound).ToHashSet();
		Dictionary<string, AmbientChannelPlan> dictionary3 = new Dictionary<string, AmbientChannelPlan>(StringComparer.Ordinal);
		foreach (AmbientChannel item2 in channels ?? AmbientMixChannels.All)
		{
			dictionary3[item2.Id] = BuildChannel(item2, dictionary, dictionary2, exclude);
		}
		return new AmbientMixPlan(dictionary3);
	}

	private static AmbientChannelPlan BuildChannel(AmbientChannel channel, Dictionary<uint, RelSound> byName, Dictionary<uint, List<uint>> parents, HashSet<uint> exclude)
	{
		HashSet<uint> tree = channel.Categories.ToHashSet();
		HashSet<uint> own = byName.Values.Where((RelSound s) => tree.Contains(OwnCategory(s)) && !exclude.Contains(s.NameHash)).Select((Func<RelSound, uint>)((RelSound s) => s.NameHash)).ToHashSet();
		Dictionary<uint, bool> ancestorMemo = new Dictionary<uint, bool>();
		Dictionary<uint, bool> leakMemo = new Dictionary<uint, bool>();
		HashSet<uint> targets = new HashSet<uint>();
		HashSet<uint> visiting = new HashSet<uint>();
		foreach (uint item in from h in own
			where !HasOwnAncestor(h, new HashSet<uint> { h })
			orderby h
			select h)
		{
			Shift(item);
		}
		Dictionary<uint, bool> targetAncestorMemo = new Dictionary<uint, bool>();
		List<uint> list = (from h in targets
			where !UnderTarget(h, new HashSet<uint> { h })
			orderby h
			select h).ToList();
		HashSet<uint> finalSet = list.ToHashSet();
		targetAncestorMemo.Clear();
		targets = finalSet;
		int reached = Enumerable.Count(own, (uint h) => finalSet.Contains(h) || UnderTarget(h, new HashSet<uint> { h }));
		return new AmbientChannelPlan(channel.Id, list, own.Count, reached);
		bool HasLeak(uint h)
		{
			if (leakMemo.TryGetValue(h, out var value))
			{
				return value;
			}
			leakMemo[h] = false;
			bool flag = false;
			if (byName.TryGetValue(h, out RelSound value2))
			{
				MetaHash[] array = value2.ChildSoundsHashes ?? Array.Empty<MetaHash>();
				foreach (uint num in array)
				{
					if (num != 0)
					{
						if (exclude.Contains(num) || !byName.TryGetValue(num, out RelSound value3))
						{
							flag = true;
							break;
						}
						uint num2 = OwnCategory(value3);
						if (num2 != 0 && !tree.Contains(num2))
						{
							flag = true;
							break;
						}
						if (HasLeak(num))
						{
							flag = true;
							break;
						}
					}
				}
			}
			leakMemo[h] = flag;
			return flag;
		}
		bool HasOwnAncestor(uint h, HashSet<uint> path)
		{
			if (ancestorMemo.TryGetValue(h, out var value))
			{
				return value;
			}
			bool flag = false;
			if (parents.TryGetValue(h, out List<uint> value2))
			{
				foreach (uint item2 in value2)
				{
					if (path.Add(item2) && (own.Contains(item2) || HasOwnAncestor(item2, path)))
					{
						flag = true;
						break;
					}
				}
			}
			ancestorMemo[h] = flag;
			return flag;
		}
		void Shift(uint h)
		{
			if (visiting.Add(h))
			{
				RelSound value;
				if (!HasLeak(h))
				{
					targets.Add(h);
				}
				else if (byName.TryGetValue(h, out value))
				{
					MetaHash[] array = value.ChildSoundsHashes ?? Array.Empty<MetaHash>();
					foreach (uint num in array)
					{
						if (num != 0 && !exclude.Contains(num) && byName.TryGetValue(num, out RelSound value2))
						{
							uint num2 = OwnCategory(value2);
							List<uint> value3;
							if (num2 != 0)
							{
								if (tree.Contains(num2))
								{
									Shift(num);
								}
							}
							else if (!parents.TryGetValue(num, out value3) || !value3.Any((uint p) => p != h))
							{
								Shift(num);
							}
						}
					}
				}
			}
		}
		bool UnderTarget(uint h, HashSet<uint> path)
		{
			if (targetAncestorMemo.TryGetValue(h, out var value))
			{
				return value;
			}
			bool flag = false;
			if (parents.TryGetValue(h, out List<uint> value2))
			{
				foreach (uint item3 in value2)
				{
					if (path.Add(item3) && (targets.Contains(item3) || UnderTarget(item3, path)))
					{
						flag = true;
						break;
					}
				}
			}
			targetAncestorMemo[h] = flag;
			return flag;
		}
	}
}
