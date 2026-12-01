using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Sky;

public static class SkyEditorService
{
	public const string StateFile = "sky_editor.json";

	public const string TimecycleDir = "common/data/timecycle/";

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public static string TimecyclePath(string weather)
	{
		return "common/data/timecycle/" + weather + ".xml";
	}

	public static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	public static SkyEditorState ReadState(string dir)
	{
		SkyEditorState? obj = AtomicFile.ReadJson<SkyEditorState>(Path.Combine(dir, "sky_editor.json"), Json) ?? new SkyEditorState();
		obj.Settings = SkyEditorSettings.Normalize(obj.Settings);
		obj.Files = new Dictionary<string, SkyEditorFileState>(obj.Files ?? new Dictionary<string, SkyEditorFileState>(), StringComparer.OrdinalIgnoreCase);
		return obj;
	}

	public static void Commit(string dir, SkyEditorPlan plan)
	{
		Directory.CreateDirectory(dir);
		foreach (var (path, data) in plan.Backups)
		{
			AtomicFile.WriteAllBytes(Path.Combine(dir, path), data);
		}
		AtomicFile.WriteJson(Path.Combine(dir, "sky_editor.json"), plan.State, Json);
		HashSet<string> hashSet = new HashSet<string>(plan.State.Files.Values.Select((SkyEditorFileState f) => f.BeforeFile).OfType<string>(), StringComparer.OrdinalIgnoreCase);
		foreach (string item in Directory.EnumerateFiles(dir, "before_*.bin"))
		{
			if (!hashSet.Contains(Path.GetFileName(item)))
			{
				try
				{
					File.Delete(item);
				}
				catch
				{
				}
			}
		}
	}

	public static Dictionary<string, string> FileStates(SkyEditorState st, Func<string, byte[]?> live)
	{
		return st.Files.ToDictionary((KeyValuePair<string, SkyEditorFileState> kv) => kv.Key, (KeyValuePair<string, SkyEditorFileState> kv) =>
		{
			byte[] array = live(kv.Key);
			return (array == null || !(Sha(array) == kv.Value.WrittenSha)) ? "lost" : "installed";
		}, StringComparer.OrdinalIgnoreCase);
	}

	public static SkyEditorPlan Plan(string dir, SkyEditorSettings settings, Func<string, byte[]?> live, Func<string, byte[]?> vanilla)
	{
		SkyEditorSettings skyEditorSettings = SkyEditorSettings.Normalize(settings);
		SkyEditorState skyEditorState = ReadState(dir);
		List<string> list = new List<string>();
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		SkyEditorState skyEditorState2 = new SkyEditorState
		{
			Settings = skyEditorSettings,
			AppliedAt = DateTimeOffset.UtcNow,
			Objects = skyEditorSettings.HasObjects
		};
		List<TimecycleEditApplier.Op> list2 = SkyEditorOps.For(skyEditorSettings);
		List<string> list3 = new List<string>();
		if (list2.Count > 0)
		{
			list3.AddRange(TimecycleEditApplier.VanillaWeathers.Select(TimecyclePath));
		}
		if (skyEditorSettings.Clouds.Hat != null || skyEditorSettings.Clouds.HatNone)
		{
			list3.Add("common/data/clouds.xml");
		}
		if (skyEditorSettings.Clouds.Hat != null || (skyEditorSettings.Clouds.HatTint != null && !skyEditorSettings.Clouds.HatNone))
		{
			list3.Add("common/data/cloudkeyframes.xml");
		}
		if (skyEditorSettings.Moon.Phase.HasValue)
		{
			list3.Add("x64/textures/skydome.ytd");
		}
		List<string> list4 = list3.Concat(skyEditorState.Files.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		Dictionary<string, byte[]> dictionary2 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]> dictionary3 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, (string, string)> dictionary4 = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
		foreach (string item3 in list4)
		{
			byte[] array = (dictionary3[item3] = live(item3));
			if (skyEditorState.Files.TryGetValue(item3, out SkyEditorFileState value) && array != null && Sha(array) == value.WrittenSha)
			{
				byte[] array3 = ((value.BeforeFile == null) ? null : TryRead(Path.Combine(dir, value.BeforeFile)));
				if (value.BeforeFile != null && array3 == null)
				{
					list.Add(item3 + ": копия прежнего файла пропала - основа ваниль");
				}
				dictionary2[item3] = array3 ?? vanilla(item3);
				dictionary4[item3] = ((array3 == null) ? null : value.BeforeSha, (array3 == null) ? null : value.BeforeFile);
				continue;
			}
			if (value != null)
			{
				list.Add(item3 + ": файл переписан после редактора - основа новый файл");
			}
			dictionary2[item3] = array ?? vanilla(item3);
			if (array == null)
			{
				dictionary4[item3] = (null, null);
				continue;
			}
			string text = "before_" + Sha(array).Substring(0, 16) + ".bin";
			dictionary[text] = array;
			dictionary4[item3] = (Sha(array), text);
		}
		Dictionary<string, byte[]> dictionary5 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (string item4 in list4)
		{
			dictionary5[item4] = dictionary2[item4];
		}
		if (list2.Count > 0)
		{
			foreach (string vanillaWeather in TimecycleEditApplier.VanillaWeathers)
			{
				string text2 = TimecyclePath(vanillaWeather);
				byte[] array4 = dictionary2[text2];
				if (array4 == null)
				{
					list.Add(text2 + ": нет основы");
					continue;
				}
				(string Text, bool Bom) tuple = Text(array4);
				string item = tuple.Text;
				bool item2 = tuple.Bom;
				string text3 = TimecycleEditApplier.ApplyToXml(item, list2, out var changed, vanillaWeather);
				dictionary5[text2] = Bytes(text3, item2);
				if (changed == 0)
				{
					list.Add(text2 + ": строк луны и облаков нет");
				}
			}
		}
		if (skyEditorSettings.Clouds.HatNone)
		{
			dictionary5["common/data/clouds.xml"] = CloudHatPolicy.NoHatsCloudsXml();
		}
		else if (skyEditorSettings.Clouds.Hat != null || skyEditorSettings.Clouds.HatTint != null)
		{
			string text4 = null;
			int sets;
			if (skyEditorSettings.Clouds.Hat != null)
			{
				byte[] valueOrDefault = dictionary2.GetValueOrDefault("common/data/clouds.xml");
				int num = ((valueOrDefault == null) ? (-1) : SkyExtrasApplier.HatIndex(valueOrDefault, skyEditorSettings.Clouds.Hat));
				if (num < 0)
				{
					byte[] array5 = vanilla("common/data/clouds.xml");
					if (array5 != null)
					{
						int num2 = SkyExtrasApplier.HatIndex(array5, skyEditorSettings.Clouds.Hat);
						if (num2 >= 0)
						{
							dictionary5["common/data/clouds.xml"] = array5;
							num = num2;
						}
					}
				}
				if (num < 0)
				{
					list.Add("шапки: вида «" + skyEditorSettings.Clouds.Hat + "» нет");
				}
				else
				{
					string text5 = KeysText(dictionary2.GetValueOrDefault("common/data/cloudkeyframes.xml"));
					if (text5 != null)
					{
						text4 = SkyExtrasApplier.SetHatMask(text5, 1L << num, out sets);
					}
				}
			}
			if (skyEditorSettings.Clouds.HatTint != null)
			{
				if (text4 == null)
				{
					text4 = KeysText(dictionary2.GetValueOrDefault("common/data/cloudkeyframes.xml"));
				}
				if (text4 != null)
				{
					text4 = SkyExtrasApplier.TintHatKeys(text4, SkyEditorOps.TintMul(skyEditorSettings.Clouds.HatTint), out sets);
				}
			}
			if (text4 != null)
			{
				dictionary5["common/data/cloudkeyframes.xml"] = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text4);
			}
			else if (list3.Contains("common/data/cloudkeyframes.xml", StringComparer.OrdinalIgnoreCase))
			{
				list.Add("шапки: нет cloudkeyframes.xml");
			}
		}
		double? phase = skyEditorSettings.Moon.Phase;
		if (phase.HasValue)
		{
			double valueOrDefault2 = phase.GetValueOrDefault();
			byte[] valueOrDefault3 = dictionary2.GetValueOrDefault("x64/textures/skydome.ytd");
			if (valueOrDefault3 == null)
			{
				list.Add("луна: нет skydome.ytd");
			}
			else
			{
				byte[] array6 = SkyMoonPhase.Bake(valueOrDefault3, valueOrDefault2, out string why);
				if (array6 == null)
				{
					list.Add("луна: " + why);
				}
				else
				{
					dictionary5["x64/textures/skydome.ytd"] = array6;
				}
			}
		}
		Dictionary<string, byte[]> dictionary6 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(list3, StringComparer.OrdinalIgnoreCase);
		foreach (string item5 in list4)
		{
			byte[] array7 = dictionary5[item5];
			if (array7 != null)
			{
				byte[] array8 = dictionary2[item5];
				bool flag = array8 == null || !array8.AsSpan().SequenceEqual(array7);
				if (hashSet.Contains(item5) & flag)
				{
					var (beforeSha, beforeFile) = dictionary4[item5];
					skyEditorState2.Files[item5] = new SkyEditorFileState
					{
						BeforeSha = beforeSha,
						BeforeFile = beforeFile,
						WrittenSha = Sha(array7)
					};
				}
				byte[] array9 = dictionary3[item5];
				if ((array9 == null || !array9.AsSpan().SequenceEqual(array7)) && (dictionary3[item5] != null || skyEditorState2.Files.ContainsKey(item5)))
				{
					dictionary6[item5] = array7;
				}
			}
		}
		HashSet<string> hashSet2 = new HashSet<string>(skyEditorState2.Files.Values.Select((SkyEditorFileState f) => f.BeforeFile).OfType<string>(), StringComparer.OrdinalIgnoreCase);
		foreach (string item6 in dictionary.Keys.ToList())
		{
			if (!hashSet2.Contains(item6))
			{
				dictionary.Remove(item6);
			}
		}
		if (skyEditorSettings.IsNeutral)
		{
			skyEditorState2.AppliedAt = null;
		}
		return new SkyEditorPlan(dictionary6, skyEditorState2, dictionary, list);
	}

	public static byte[]? BaseFile(string dir, SkyEditorState st, string path, Func<string, byte[]?> live, Func<string, byte[]?> vanilla)
	{
		byte[] array = live(path);
		if (st.Files.TryGetValue(path, out SkyEditorFileState value) && array != null && Sha(array) == value.WrittenSha)
		{
			return ((value.BeforeFile == null) ? null : TryRead(Path.Combine(dir, value.BeforeFile))) ?? vanilla(path);
		}
		return array ?? vanilla(path);
	}

	private static byte[]? TryRead(string path)
	{
		try
		{
			return File.Exists(path) ? File.ReadAllBytes(path) : null;
		}
		catch
		{
			return null;
		}
	}

	private static (string Text, bool Bom) Text(byte[] b)
	{
		bool flag = b.Length >= 3 && b[0] == 239 && b[1] == 187 && b[2] == 191;
		return (Text: Encoding.UTF8.GetString(b, flag ? 3 : 0, b.Length - (flag ? 3 : 0)), Bom: flag);
	}

	private static byte[] Bytes(string text, bool bom)
	{
		return new UTF8Encoding(bom).GetPreamble().Concat(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text)).ToArray();
	}

	private static string? KeysText(byte[]? b)
	{
		if (b == null)
		{
			return null;
		}
		string item = Text(b).Text;
		if (!item.Contains("SettingsMap", StringComparison.Ordinal))
		{
			return null;
		}
		return item;
	}
}
