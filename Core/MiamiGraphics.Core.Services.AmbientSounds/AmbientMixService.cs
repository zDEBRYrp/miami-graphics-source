using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public static class AmbientMixService
{
	public const string StateFileName = "state.json";

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = true,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
		PropertyNameCaseInsensitive = true
	};

	public static string Key(uint hash)
	{
		return "0x" + hash.ToString("X8", CultureInfo.InvariantCulture);
	}

	private static bool TryParseKey(string key, out uint hash)
	{
		string s;
		if (!key.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			s = key;
		}
		else
		{
			s = key.Substring(2, key.Length - 2);
		}
		return uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hash);
	}

	public static AmbientMixState ReadState(string stateRoot)
	{
		try
		{
			string path = Path.Combine(stateRoot, "state.json");
			if (File.Exists(path))
			{
				return JsonSerializer.Deserialize<AmbientMixState>(File.ReadAllText(path), Json) ?? new AmbientMixState();
			}
		}
		catch
		{
		}
		return new AmbientMixState();
	}

	public static void WriteState(string stateRoot, AmbientMixState state)
	{
		Directory.CreateDirectory(stateRoot);
		string text = Path.Combine(stateRoot, "state.json");
		string text2 = text + ".tmp";
		File.WriteAllText(text2, JsonSerializer.Serialize(state, Json));
		File.Move(text2, text, overwrite: true);
	}

	public static AmbientMixWrite Compute(byte[] live, AmbientMixState state, IReadOnlyDictionary<string, int>? levels)
	{
		Dictionary<string, int> dictionary = AmbientMixChannels.NormalizeLevels(levels);
		AmbientMixPlan ambientMixPlan = AmbientMixRules.PlanFor(live);
		Dictionary<uint, AmbientMixTouched> prev = new Dictionary<uint, AmbientMixTouched>();
		string key;
		AmbientMixTouched value;
		foreach (KeyValuePair<string, AmbientMixTouched> sound in state.Sounds)
		{
			sound.Deconstruct(out key, out value);
			string key2 = key;
			AmbientMixTouched value2 = value;
			if (TryParseKey(key2, out var hash))
			{
				prev[hash] = value2;
			}
		}
		HashSet<uint> hashSet = new HashSet<uint>(prev.Keys);
		foreach (string key4 in dictionary.Keys)
		{
			hashSet.UnionWith(ambientMixPlan.Channels[key4].Targets);
		}
		Dictionary<uint, SoundVolume> cur = AmbientMixRules.ReadVolumes(live, hashSet) ?? throw new InvalidDataException(Loc.T("errors.ambientMix.formatUnknown"));
		AmbientMixState ambientMixState = new AmbientMixState
		{
			Levels = new Dictionary<string, int>(dictionary, StringComparer.Ordinal)
		};
		Dictionary<uint, SoundVolume> dictionary2 = new Dictionary<uint, SoundVolume>();
		foreach (KeyValuePair<string, int> item in dictionary)
		{
			item.Deconstruct(out key, out var value3);
			string text = key;
			int levelDb = value3;
			foreach (uint target in ambientMixPlan.Channels[text].Targets)
			{
				if (cur.ContainsKey(target) && !ambientMixState.Sounds.ContainsKey(Key(target)))
				{
					SoundVolume soundVolume = BaseOf(target);
					short num = AmbientMixChannels.Shifted(soundVolume.Effective, levelDb);
					ambientMixState.Sounds[Key(target)] = new AmbientMixTouched
					{
						Channel = text,
						BaseHas = soundVolume.Has,
						BaseVolume = soundVolume.Volume,
						BaseGroup0 = soundVolume.Group0,
						SetVolume = num
					};
					if (!cur[target].Has || cur[target].Volume != num)
					{
						dictionary2[target] = new SoundVolume(Has: true, num, soundVolume.Group0);
					}
				}
			}
		}
		foreach (KeyValuePair<uint, AmbientMixTouched> item2 in prev)
		{
			item2.Deconstruct(out var key3, out value);
			uint num2 = key3;
			AmbientMixTouched ambientMixTouched = value;
			if (!ambientMixState.Sounds.ContainsKey(Key(num2)) && StillOurs(num2) && cur[num2] != ambientMixTouched.Base)
			{
				dictionary2[num2] = ambientMixTouched.Base;
			}
		}
		if (dictionary2.Count == 0)
		{
			return new AmbientMixWrite(null, ambientMixState, 0);
		}
		byte[] array = AmbientMixRules.SetVolumes(live, dictionary2) ?? throw new InvalidDataException(Loc.T("errors.ambientMix.formatUnknown"));
		Verify(live, array, dictionary2, prev, ambientMixState);
		ambientMixState.FileSha = AmbientMixRules.Sha(array);
		return new AmbientMixWrite(array, ambientMixState, dictionary2.Count);
		SoundVolume BaseOf(uint h)
		{
			if (!StillOurs(h))
			{
				return cur[h];
			}
			return prev[h].Base;
		}
		bool StillOurs(uint h)
		{
			if (prev.TryGetValue(h, out AmbientMixTouched value4) && cur.TryGetValue(h, out var value5) && value5.Has)
			{
				return value5.Volume == value4.SetVolume;
			}
			return false;
		}
	}

	private static void Verify(byte[] live, byte[] bytes, Dictionary<uint, SoundVolume> write, Dictionary<uint, AmbientMixTouched> prev, AmbientMixState next)
	{
		Dictionary<uint, SoundVolume> dictionary = AmbientMixRules.ReadVolumes(bytes, write.Keys) ?? throw new InvalidDataException(Loc.T("errors.ambientMix.verifyFailed"));
		foreach (var (key, soundVolume2) in write)
		{
			if (!dictionary.TryGetValue(key, out var value) || value.Has != soundVolume2.Has || (soundVolume2.Has && value.Volume != soundVolume2.Volume))
			{
				throw new InvalidDataException(Loc.T("errors.ambientMix.verifyFailed"));
			}
		}
		Dictionary<uint, SoundVolume> dictionary2 = new Dictionary<uint, SoundVolume>();
		foreach (uint key3 in write.Keys)
		{
			Dictionary<uint, SoundVolume> dictionary3 = dictionary2;
			uint key2 = key3;
			SoundVolume value3;
			if (next.Sounds.TryGetValue(Key(key3), out AmbientMixTouched value2))
			{
				value3 = value2.Base;
			}
			else
			{
				value3 = (prev.TryGetValue(key3, out AmbientMixTouched value4) ? value4.Base : write[key3]);
			}
			dictionary3[key2] = value3;
		}
		byte[] array = AmbientMixRules.SetVolumes(live, dictionary2);
		byte[] array2 = AmbientMixRules.SetVolumes(bytes, dictionary2);
		if (array == null || array2 == null || !array.AsSpan().SequenceEqual(array2))
		{
			throw new InvalidDataException(Loc.T("errors.ambientMix.verifyFailed"));
		}
	}

	public static AmbientMixStatus Status(byte[]? live, AmbientMixState state)
	{
		if (live == null)
		{
			return new AmbientMixStatus(Readable: false, AmbientMixChannels.All.Select((AmbientChannel ambientChannel) => new AmbientChannelStatus(ambientChannel.Id, state.Levels.GetValueOrDefault(ambientChannel.Id), "original", 0, 0, 0)).ToList(), null);
		}
		AmbientMixPlan ambientMixPlan;
		Dictionary<uint, SoundVolume> cur;
		try
		{
			ambientMixPlan = AmbientMixRules.PlanFor(live);
			IEnumerable<uint> hashes = from k in state.Sounds.Keys
				select TryParseKey(k, out var hash) ? hash : 0u into h
				where h != 0
				select h;
			cur = AmbientMixRules.ReadVolumes(live, hashes);
		}
		catch (Exception ex)
		{
			return new AmbientMixStatus(Readable: false, Array.Empty<AmbientChannelStatus>(), ex.Message);
		}
		if (cur == null)
		{
			return new AmbientMixStatus(Readable: false, Array.Empty<AmbientChannelStatus>(), Loc.T("errors.ambientMix.formatUnknown"));
		}
		List<AmbientChannelStatus> list = new List<AmbientChannelStatus>();
		foreach (AmbientChannel c in AmbientMixChannels.All)
		{
			AmbientChannelPlan ambientChannelPlan = ambientMixPlan.Channels[c.Id];
			int valueOrDefault = state.Levels.GetValueOrDefault(c.Id);
			List<KeyValuePair<string, AmbientMixTouched>> list2 = state.Sounds.Where((KeyValuePair<string, AmbientMixTouched> kv) => kv.Value.Channel == c.Id).ToList();
			string state2 = "original";
			if (valueOrDefault != 0)
			{
				state2 = ((list2.Count > 0 && list2.All((KeyValuePair<string, AmbientMixTouched> kv) => TryParseKey(kv.Key, out var hash) && cur.TryGetValue(hash, out var value) && value.Has && value.Volume == kv.Value.SetVolume)) ? "installed" : "lost");
			}
			list.Add(new AmbientChannelStatus(c.Id, valueOrDefault, state2, ambientChannelPlan.Targets.Count, ambientChannelPlan.Own, ambientChannelPlan.Reached));
		}
		return new AmbientMixStatus(Readable: true, list, null);
	}

	public static bool Apply(string stateRoot, IReadOnlyDictionary<string, int>? levels, Func<byte[]?> read, Func<byte[], bool> write, out int changed)
	{
		changed = 0;
		byte[] array = read() ?? throw new FileNotFoundException(Loc.T("errors.ambientMix.fileMissing", ("file", "x64/audio/config/sounds.dat54.rel")));
		AmbientMixState state = ReadState(stateRoot);
		AmbientMixWrite ambientMixWrite = Compute(array, state, levels);
		if (ambientMixWrite.Bytes != null && !write(ambientMixWrite.Bytes))
		{
			return false;
		}
		changed = ambientMixWrite.Changed;
		AmbientMixState state2 = ambientMixWrite.State;
		if (state2.FileSha == null)
		{
			string text = (state2.FileSha = AmbientMixRules.Sha(ambientMixWrite.Bytes ?? array));
		}
		ambientMixWrite.State.AppliedAt = ((ambientMixWrite.State.Levels.Count > 0) ? new DateTime?(DateTime.UtcNow) : ((DateTime?)null));
		WriteState(stateRoot, ambientMixWrite.State);
		return true;
	}
}
