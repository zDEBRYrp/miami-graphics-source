using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundPayloadVerifier
{
	private sealed record OurBank(string Key, string Group, AwcFile Awc, HashSet<uint> Ids);

	private static uint H(string s)
	{
		return GunSoundGameIndex.Hash(s);
	}

	public static GunSoundVerifyReport Verify(GunSoundPayload payload, GunSoundGameIndex ix, GunSoundTargets? targets = null, bool otherGuns = true)
	{
		if (targets == null)
		{
			targets = GunSoundTargets.Load();
		}
		GunSoundVerifyReport gunSoundVerifyReport = new GunSoundVerifyReport();
		try
		{
			VerifyInner(payload, ix, targets, otherGuns, gunSoundVerifyReport);
		}
		catch (Exception ex)
		{
			gunSoundVerifyReport.Check("проверка не упала", ok: false, ex.GetType().Name + ": " + ex.Message);
		}
		return gunSoundVerifyReport;
	}

	private static RelFile LoadRel(byte[] bytes, string name)
	{
		RelFile relFile = new RelFile();
		relFile.Load((byte[])bytes.Clone(), new RpfBinaryFileEntry
		{
			Name = name
		});
		return relFile;
	}

	private static void VerifyInner(GunSoundPayload payload, GunSoundGameIndex ix, GunSoundTargets targets, bool otherGuns, GunSoundVerifyReport rep)
	{
		rep.Check("в паке есть группы", payload.Groups.Count > 0, string.Join(",", payload.Groups.Select((GunSoundPayloadGroup gunSoundPayloadGroup) => gunSoundPayloadGroup.Group)));
		rep.Check("группы - streaming/startup без повторов", payload.Groups.All((GunSoundPayloadGroup gunSoundPayloadGroup) => GunSoundGroups.IsValid(gunSoundPayloadGroup.Group)) && payload.Groups.Select((GunSoundPayloadGroup gunSoundPayloadGroup) => gunSoundPayloadGroup.Group).Distinct().Count() == payload.Groups.Count);
		Dictionary<uint, (string, RelData)> dictionary = new Dictionary<uint, (string, RelData)>();
		Dictionary<uint, (string group, RelData d)> ourSnd = new Dictionary<uint, (string, RelData)>();
		Dictionary<uint, OurBank> banks = new Dictionary<uint, OurBank>();
		string key;
		foreach (GunSoundPayloadGroup group in payload.Groups)
		{
			GunSoundGroupLayout layout = group.Layout;
			string g = group.Group;
			RelFile relFile = LoadRel(group.Dat151, Path.GetFileName(layout.GameRelPath));
			RelFile relFile2 = LoadRel(group.Dat54, Path.GetFileName(layout.SoundsRelPath));
			rep.Check("[" + g + "] dat151 разбирается: только ItemAudioSettings и WeaponSettings", relFile.RelType == RelDatFileType.Dat151 && relFile.RelDatas.Length != 0 && relFile.RelDatas.All((RelData d) => (d is Dat151ItemAudioSettings || d is Dat151WeaponSettings) ? true : false), $"{relFile.RelDatas.Length} записей");
			rep.Check("[" + g + "] dat54 разбирается", relFile2.RelType == RelDatFileType.Dat54DataEntries && relFile2.RelDatas.Length != 0, $"{relFile2.RelDatas.Length} объектов");
			rep.Check("[" + g + "] rel пересобираются CodeWalker'ом побайтно", LoadRel(group.Dat151, "g").Save().AsSpan().SequenceEqual(group.Dat151) && LoadRel(group.Dat54, "s").Save().AsSpan().SequenceEqual(group.Dat54));
			rep.Check("[" + g + "] NameTable dat151 пуста (как у R*)", relFile.NameTableCount == 0);
			RelData[] relDatas = relFile.RelDatas;
			foreach (RelData relData in relDatas)
			{
				if (!dictionary.TryAdd(relData.NameHash, (g, relData)))
				{
					rep.Check($"запись dat151 0x{relData.NameHash.Hash:X8} одна на весь пак", ok: false);
				}
			}
			relDatas = relFile2.RelDatas;
			foreach (RelData relData2 in relDatas)
			{
				if (!ourSnd.TryAdd(relData2.NameHash, (g, relData2)))
				{
					rep.Check($"объект dat54 0x{relData2.NameHash.Hash:X8} один на весь пак", ok: false);
				}
			}
			foreach (KeyValuePair<string, byte[]> item2 in group.Awcs.OrderBy((KeyValuePair<string, byte[]> k) => k.Key, StringComparer.Ordinal))
			{
				item2.Deconstruct(out key, out var value);
				string text = key;
				byte[] array = value;
				string text2 = GunSoundPackLayout.KeyOfAwc(text);
				rep.Check($"[{g}] {text}: имя банка наше, ствол этой группы", text2 != null && group.Guns.Contains(text2) && payload.Banks.TryGetValue(text2, out GunSoundBankReport value2) && value2.Group == g);
				if (text2 == null)
				{
					continue;
				}
				rep.Check($"[{g}] {text}: ≤ {383588:N0} Б", array.Length <= 383588, $"{array.Length:N0} Б");
				rep.Check($"[{g}] {text}: зашифрован целиком (не «ADAT» в открытую)", array.Length >= 4 && BitConverter.ToUInt32(array, 0) != 1413563457);
				AwcFile awcFile = new AwcFile();
				awcFile.Load((byte[])array.Clone(), new RpfBinaryFileEntry
				{
					Name = text
				});
				string what = $"[{g}] {text}: разбирается, формат как у weapon_heavy_rifle.awc";
				int ok;
				if (awcFile.ErrorMessage == null)
				{
					AwcStream[] streams = awcFile.Streams;
					if (streams != null && streams.Length != 0 && awcFile.WholeFileEncrypted && awcFile.Flags == 65289 && awcFile.Version == 1 && !awcFile.MultiChannelFlag)
					{
						ok = (awcFile.Streams.All((AwcStream s) =>
						{
							AwcFormatChunk formatChunk = s.FormatChunk;
							return formatChunk != null && formatChunk.Codec == AwcCodecType.PCM && s.StreamFormat == null;
						}) ? 1 : 0);
						goto IL_0752;
					}
				}
				ok = 0;
				goto IL_0752;
				IL_0752:
				rep.Check(what, (byte)ok != 0, awcFile.ErrorMessage ?? $"{awcFile.Streams?.Length} волн, флаги 0x{awcFile.Flags:X4}");
				if (awcFile.Streams != null)
				{
					banks[H(layout.Container(text2))] = new OurBank(text2, g, awcFile, awcFile.Streams.Select((AwcStream s) => s.Hash.Hash & 0x1FFFFFFF).ToHashSet());
				}
			}
			HashSet<uint> ntHashes = (relFile2.NameTable ?? Array.Empty<string>()).Select(H).ToHashSet();
			List<Dat54SimpleSound> list = (from s in relFile2.RelDatas.OfType<Dat54SimpleSound>()
				where !banks.TryGetValue(s.ContainerName.Hash, out OurBank value13) || value13.Group != g || !ntHashes.Contains(s.ContainerName.Hash) || s.WaveSlotIndex != 0
				select s).ToList();
			rep.Check("[" + g + "] каждый наш SimpleSound смотрит в банк своей группы из NameTable, WaveSlotIndex 0", list.Count == 0, "NameTable=[" + string.Join(",", relFile2.NameTable ?? Array.Empty<string>()) + "]" + ((list.Count > 0) ? (", плохие: " + string.Join(",", list.Select((Dat54SimpleSound s) => $"0x{s.NameHash.Hash:X8}"))) : ""));
		}
		foreach (string g2 in payload.Guns)
		{
			GunSoundBankReport gunSoundBankReport = (payload.Banks.TryGetValue(g2, out GunSoundBankReport value3) ? value3 : null);
			GunSoundWeaponTarget gunSoundWeaponTarget = targets.TryGet(g2);
			rep.Check(g2 + ": банк в паке, в группе " + gunSoundBankReport?.Group, gunSoundBankReport != null && Enumerable.Count(banks.Values, (OurBank x) => x.Key == g2) == 1 && banks.Values.Single((OurBank x) => x.Key == g2).Group == gunSoundBankReport.Group && gunSoundBankReport.Group == GunSoundGroups.Normalize(gunSoundWeaponTarget?.RegistrationGroup));
		}
		List<uint> list2 = ourSnd.Keys.Where(ix.Sounds.ContainsKey).ToList();
		rep.Check("наши звуки не перекрывают ни одного ванильного", list2.Count == 0, string.Join(",", list2.Select((uint x) => $"0x{x:X8}")));
		string hostPack = Enumerable.Reverse(targets.Host.Rel.Split('/', StringSplitOptions.RemoveEmptyEntries)).Skip(1).FirstOrDefault() ?? "";
		int hostOrder = ix.DlcOrder.ToList().FindIndex((string x) => x.Equals(hostPack, StringComparison.OrdinalIgnoreCase));
		rep.Check("хост " + hostPack + " есть в dlclist", hostOrder >= 0, $"#{hostOrder}");
		Dictionary<uint, string> dictionary2 = new Dictionary<uint, string>();
		Dictionary<uint, string> dictionary3 = new Dictionary<uint, string>();
		foreach (string gun in payload.Guns)
		{
			GunSoundWeaponTarget gunSoundWeaponTarget2 = targets.TryGet(gun);
			if (gunSoundWeaponTarget2?.Item != null)
			{
				dictionary2[gunSoundWeaponTarget2.Item.HashValue] = gun;
			}
			dictionary3[H(GunSoundPackLayout.NewSettingsName(gun))] = gun;
		}
		HashSet<uint> hashSet = targets.Weapons.Values.Select((GunSoundWeaponTarget gunSoundWeaponTarget4) => gunSoundWeaponTarget4.SettingsHashValue).ToHashSet();
		foreach (KeyValuePair<uint, (string, RelData)> item3 in dictionary.OrderBy((KeyValuePair<uint, (string group, RelData d)> k) => k.Key))
		{
			item3.Deconstruct(out var key2, out var value4);
			(string, RelData) tuple = value4;
			uint num2 = key2;
			var (value5, _) = tuple;
			if (tuple.Item2 is Dat151WeaponSettings)
			{
				rep.Check($"[{value5}] WeaponSettings 0x{num2:X8} - новая запись выбранного ствола (не ванильное имя)", dictionary3.ContainsKey(num2) && !ix.Game.ContainsKey(num2) && !hashSet.Contains(num2));
				continue;
			}
			bool flag = ix.Game.TryGetValue(num2, out var value6) && value6.Data is Dat151ItemAudioSettings;
			rep.Check($"[{value5}] ItemAudioSettings 0x{num2:X8} - AUDIO_ITEM выбранного ствола", flag && dictionary2.ContainsKey(num2));
			List<GunSoundRelEntry> list3 = (ix.GameDefiners.TryGetValue(num2, out List<GunSoundRelEntry> value7) ? value7.Where((GunSoundRelEntry x) => x.Src.Order > hostOrder).ToList() : new List<GunSoundRelEntry>());
			rep.Check($"[{value5}] item 0x{num2:X8} не перекрывается паком после хоста", list3.Count == 0, string.Join(",", list3.Select((GunSoundRelEntry x) => $"#{x.Src.Order} {x.Src.Pack}")));
		}
		GunSoundRenderer renderer = new GunSoundRenderer(ix);
		foreach (string gun2 in payload.Guns)
		{
			GunSoundWeaponTarget t = targets.TryGet(gun2);
			if (t?.Item == null)
			{
				rep.Check(gun2 + ": есть в целях (с AUDIO_ITEM)", ok: false);
				continue;
			}
			payload.Banks.TryGetValue(gun2, out GunSoundBankReport br);
			if (br == null)
			{
				br = new GunSoundBankReport();
			}
			GunSoundGroupLayout gunSoundGroupLayout = GunSoundPackLayout.For(br.Group);
			uint ourCont = H(gunSoundGroupLayout.Container(gun2));
			uint oldBank = ((!string.IsNullOrEmpty(t.PlayerBank)) ? H(t.PlayerBank) : 0u);
			uint num3 = H(GunSoundPackLayout.NewSettingsName(gun2));
			banks.TryGetValue(ourCont, out OurBank bank);
			rep.Check(gun2 + ": в игре AUDIO_ITEM → player-запись " + t.SettingsHash, ix.TryGetPlayerSettings(t.AudioItem, out var settingsHash, out var _) && settingsHash == t.SettingsHashValue);
			if (!dictionary.TryGetValue(t.Item.HashValue, out var value8) || !(value8.Item2 is Dat151ItemAudioSettings dat151ItemAudioSettings))
			{
				rep.Check(gun2 + ": копия " + t.Item.Name + " в dat151", ok: false);
				continue;
			}
			rep.Check(gun2 + ": копия " + t.Item.Name + " в группе ствола", value8.Item1 == br.Group, value8.Item1 + " / " + br.Group);
			Dat151ItemAudioSettings dat151ItemAudioSettings2 = (ix.Game.TryGetValue(t.Item.HashValue, out var value9) ? (value9.Data as Dat151ItemAudioSettings) : null);
			if (dat151ItemAudioSettings2 == null)
			{
				rep.Check(gun2 + ": ванильный " + t.Item.Name + " в игре", ok: false);
				continue;
			}
			Dat151ItemAudioSettingsItem[] array2 = dat151ItemAudioSettings.Weapons ?? Array.Empty<Dat151ItemAudioSettingsItem>();
			Dat151ItemAudioSettingsItem[] vanEntries = dat151ItemAudioSettings2.Weapons ?? Array.Empty<Dat151ItemAudioSettingsItem>();
			int pIdx = Array.FindIndex(array2, (Dat151ItemAudioSettingsItem x) => x.Category.Hash == 1862763509);
			bool ok2 = array2.Length == vanEntries.Length && dat151ItemAudioSettings.FallBackWeapon.Hash == dat151ItemAudioSettings2.FallBackWeapon.Hash && array2.Select((Dat151ItemAudioSettingsItem x, int i) => i == pIdx || (x.Category.Hash == vanEntries[i].Category.Hash && x.Weapon.Hash == vanEntries[i].Weapon.Hash)).All((bool x) => x);
			rep.Check($"{gun2}: {t.Item.Name}: player → {GunSoundPackLayout.NewSettingsName(gun2)}", pIdx >= 0 && array2[pIdx].Weapon.Hash == num3 && vanEntries[pIdx].Category.Hash == 1862763509 && vanEntries[pIdx].Weapon.Hash == t.SettingsHashValue, (pIdx < 0) ? "нет player" : $"0x{array2[pIdx].Weapon.Hash:X8}");
			rep.Check(gun2 + ": " + t.Item.Name + ": прочие категории и FallBackWeapon как в игре", ok2, $"{array2.Length} записей, fallback 0x{dat151ItemAudioSettings.FallBackWeapon.Hash:X8}");
			byte[] array3 = GunSoundPayloadBuilder.Serialize(dat151ItemAudioSettings);
			byte[] array4 = array3.ToArray();
			if (pIdx >= 0)
			{
				int num4 = array3.Length - (array2.Length - pIdx) * 8 + 4;
				if (num4 > 0 && num4 + 4 <= array4.Length && BinaryPrimitives.ReadUInt32LittleEndian(array4.AsSpan(num4)) == num3)
				{
					BinaryPrimitives.WriteUInt32LittleEndian(array4.AsSpan(num4), t.SettingsHashValue);
				}
			}
			rep.Check($"{gun2}: {t.Item.Name}: байты = победитель {t.Item.Definer.Pack}, кроме ссылки player", array4.AsSpan().SequenceEqual(dat151ItemAudioSettings2.Data));
			if (dictionary.TryGetValue(num3, out var value10))
			{
				RelData item = value10.Item2;
				Dat151WeaponSettings rec = item as Dat151WeaponSettings;
				if (rec != null)
				{
					rep.Check(gun2 + ": новая запись в группе ствола", value10.Item1 == br.Group);
					rep.Check(gun2 + ": ванильная запись " + t.SettingsHash + " в пак не попала", !dictionary.ContainsKey(t.SettingsHashValue));
					Dat151WeaponSettings van = ix.GetWeaponSettings(t.SettingsHashValue);
					if (van == null)
					{
						rep.Check(gun2 + ": ванильная запись в игре", ok: false);
						continue;
					}
					List<string> values = (from p in GunSoundTargetsGenerator.MetaHashFields
						where !((MetaHash)p.GetValue(rec)/*cast due to constrained. prefix*/).Equals((MetaHash)p.GetValue(van))
						select p.Name).ToList();
					List<string> list4 = (from p in typeof(Dat151WeaponSettings).GetProperties()
						where p.DeclaringType == typeof(Dat151WeaponSettings) && p.PropertyType != typeof(MetaHash)
						where !object.Equals(p.GetValue(rec), p.GetValue(van))
						select p.Name).ToList();
					rep.Check(gun2 + ": в копии меняются только ссылки на звуки", list4.Count == 0, "изменены: [" + string.Join(",", values) + "]" + ((list4.Count > 0) ? ("; лишние: [" + string.Join(",", list4) + "]") : ""));
					foreach (PropertyInfo metaHashField in GunSoundTargetsGenerator.MetaHashFields)
					{
						string name = metaHashField.Name;
						uint hash = ((MetaHash)metaHashField.GetValue(rec)).Hash;
						uint hash2 = ((MetaHash)metaHashField.GetValue(van)).Hash;
						List<(uint, uint)> list5 = Leaves(hash, Get);
						int num5 = Enumerable.Count(list5, ((uint cont, uint id) l) => oldBank != 0 && l.cont == oldBank);
						int num6 = Enumerable.Count(list5, ((uint cont, uint id) l) => l.cont != ourCont && banks.ContainsKey(l.cont));
						List<(uint, uint)> list6 = list5.Where(((uint cont, uint id) l) => l.cont == ourCont && (bank == null || !bank.Ids.Contains(l.id))).ToList();
						List<string> list7 = (from x in OurNodes(hash, Get, ourSnd)
							where x != br.Group
							select x).Distinct().ToList();
						if (list7.Count > 0)
						{
							rep.Check(gun2 + "." + name + ": наши звуки - из группы ствола", ok: false, string.Join(",", list7));
						}
						if (name == "BankSound")
						{
							rep.Check(gun2 + ".BankSound → наш банк", list5.Count > 0 && list5.All(((uint cont, uint id) l) => l.cont == ourCont) && list6.Count == 0, $"0x{hash:X8}: {Fmt(list5)}");
							continue;
						}
						if (br.CustomFields.Contains(name))
						{
							uint want = ((name == "SuppressedFireSound") ? br.SuppressedStreamId : br.NormalStreamId);
							rep.Check(gun2 + "." + name + " → свой звук", list5.Count > 0 && list5.All(((uint cont, uint id) l) => l.cont == ourCont && l.id == want) && list6.Count == 0, $"0x{hash:X8} ждём 0x{want:X8}: {Fmt(list5)}");
							continue;
						}
						if (br.NulledFields.Contains(name))
						{
							rep.Check(gun2 + "." + name + " → null_sound (без хвоста)", hash == 3817852694u && hash2 != 0 && hash2 != 3817852694u, $"0x{hash2:X8} → 0x{hash:X8}");
							continue;
						}
						if (br.MixedFields.Contains(name))
						{
							uint want2 = (br.MixStreamIds.TryGetValue(name, out var value11) ? value11 : 0u);
							rep.Check(gun2 + "." + name + " → сводка в нашем банке", list5.Count > 0 && list5.All(((uint cont, uint id) l) => l.cont == ourCont && l.id == want2) && list6.Count == 0, $"0x{hash:X8}: {Fmt(list5)}");
							continue;
						}
						List<(uint, uint)> list8 = (from l in Leaves(hash2, GetVanilla)
							select (oldBank == 0 || l.cont != oldBank) ? l : (ourCont, id: l.id)).ToList();
						bool flag2 = list8.SequenceEqual(list5);
						bool flag3 = br.ClonedFields.Contains(name);
						List<(uint, uint)> list9 = list6.Where(((uint cont, uint id) l) => renderer.GetLeaf(t.PlayerBank ?? "", l.id) != null).ToList();
						bool flag4 = flag2 && num5 == 0 && num6 == 0 && list9.Count == 0 && (!flag3 || hash != hash2) && (flag3 || hash == hash2 || br.MutedFields.Contains(name));
						if (br.Tail == GunSoundTail.None && GunSoundPayloadBuilder.TailFields.Contains(name))
						{
							flag4 &= hash2 == 0 || hash2 == 3817852694u;
						}
						if (flag3 || !flag4)
						{
							rep.Check($"{gun2}.{name} {(flag3 ? "скопировано" : "не тронуто")}: те же волны, что ваниль", flag4, $"0x{hash2:X8} → 0x{hash:X8}, листьев {list5.Count}, в старом банке {num5}, нет в нашем {list9.Count}" + (flag2 ? "" : ("; ваниль " + Fmt(list8) + " / наш " + Fmt(list5))));
						}
						if (list6.Count > list9.Count)
						{
							rep.Info($"{gun2}.{name}: {list6.Count - list9.Count} волн нет ни у нас, ни в ванильном банке (молчат и в игре)");
						}
					}
					if (!(bank != null))
					{
						continue;
					}
					int num7 = 0;
					int num8 = 0;
					int num9 = 0;
					foreach (uint id in br.CopiedStreamIds)
					{
						AwcStream awcStream = bank.Awc.Streams.FirstOrDefault((AwcStream s) => (s.Hash.Hash & 0x1FFFFFFF) == id);
						GunSoundLeafWave leaf = renderer.GetLeaf(t.PlayerBank ?? "", id);
						if (awcStream == null || leaf == null)
						{
							num9++;
							continue;
						}
						if (awcStream.SamplesPerSecond == leaf.SampleRate)
						{
							if (awcStream.GetPcmData().AsSpan().SequenceEqual(leaf.Pcm.AsSpan(0, leaf.Pcm.Length & -2)))
							{
								num7++;
							}
							else
							{
								num9++;
							}
							continue;
						}
						double num10 = (double)leaf.Pcm.Length / 2.0 / (double)leaf.SampleRate;
						double num11 = (double)awcStream.SampleCount / (double)awcStream.SamplesPerSecond;
						if (Math.Abs(num10 - num11) <= Math.Max(0.002, num10 * 0.01))
						{
							num8++;
						}
						else
						{
							num9++;
						}
					}
					rep.Check(gun2 + ": ванильные волны перенесены из " + t.PlayerBank, num9 == 0, $"{br.CopiedStreamIds.Count} волн: {num7} побайтно, {num8} ужаты (банк {((br.SampleRateCap == 0) ? "без ужатия" : (br.SampleRateCap + " Гц"))})");
					(uint, string)[] array5 = new (uint, string)[2]
					{
						(br.NormalStreamId, "без глушителя"),
						(br.SuppressedStreamId, "с глушителем")
					};
					for (int num = 0; num < array5.Length; num++)
					{
						var (id2, text3) = array5[num];
						if (id2 != 0)
						{
							AwcStream awcStream2 = bank.Awc.Streams.FirstOrDefault((AwcStream s) => (s.Hash.Hash & 0x1FFFFFFF) == id2);
							rep.Check(gun2 + ": своя волна «" + text3 + "» в банке", awcStream2 != null && awcStream2.SampleCount > 0, (awcStream2 == null) ? "нет" : $"0x{id2:X8} {awcStream2.SampleCount} отсчётов @{awcStream2.SamplesPerSecond} Гц, {(double)awcStream2.SampleCount * 1000.0 / (double)awcStream2.SamplesPerSecond:0} мс");
						}
					}
					continue;
				}
			}
			rep.Check(gun2 + ": новая запись " + GunSoundPackLayout.NewSettingsName(gun2) + " в dat151", ok: false);
		}
		if (!otherGuns)
		{
			return;
		}
		int num12 = 0;
		List<string> list10 = new List<string>();
		foreach (KeyValuePair<string, GunSoundWeaponTarget> item4 in targets.Weapons.OrderBy((KeyValuePair<string, GunSoundWeaponTarget> k) => k.Key, StringComparer.Ordinal))
		{
			item4.Deconstruct(out key, out var value12);
			string text4 = key;
			GunSoundWeaponTarget gunSoundWeaponTarget3 = value12;
			if (payload.Guns.Contains(text4) || (gunSoundWeaponTarget3.Item != null && dictionary2.ContainsKey(gunSoundWeaponTarget3.Item.HashValue)))
			{
				continue;
			}
			num12++;
			if (gunSoundWeaponTarget3.Item != null && dictionary.ContainsKey(gunSoundWeaponTarget3.Item.HashValue))
			{
				list10.Add(text4 + " (item)");
				continue;
			}
			if (dictionary.ContainsKey(gunSoundWeaponTarget3.SettingsHashValue))
			{
				list10.Add(text4 + " (запись)");
				continue;
			}
			Dat151WeaponSettings weaponSettings = ix.GetWeaponSettings(gunSoundWeaponTarget3.SettingsHashValue);
			if (weaponSettings == null)
			{
				continue;
			}
			string[] array6 = new string[4] { "FireSound", "AutoSound", "SuppressedFireSound", "BankSound" };
			foreach (string text5 in array6)
			{
				if (Leaves(GunSoundRenderer.FieldOf(weaponSettings, text5), Get).Any(((uint cont, uint id) l) => banks.ContainsKey(l.cont)))
				{
					list10.Add(text4 + "." + text5);
				}
			}
		}
		rep.Check("прочие стволы не задеты (item, запись и листья)", list10.Count == 0, $"проверено {num12}" + ((list10.Count > 0) ? (": " + string.Join(", ", list10)) : ""));
		RelData? Get(uint h)
		{
			if (!ourSnd.TryGetValue(h, out (string, RelData) value13))
			{
				if (!ix.Sounds.TryGetValue(h, out var value14))
				{
					return null;
				}
				return value14.Data;
			}
			return value13.Item2;
		}
		RelData? GetVanilla(uint h)
		{
			if (!ix.Sounds.TryGetValue(h, out var value13))
			{
				return null;
			}
			return value13.Data;
		}
	}

	private static string Fmt(IEnumerable<(uint cont, uint id)> leaves)
	{
		List<(uint, uint)> list = leaves.ToList();
		StringBuilder stringBuilder = new StringBuilder();
		foreach (IGrouping<uint, (uint, uint)> item in list.GroupBy(((uint cont, uint id) x) => x.cont).Take(4))
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(6, 3, stringBuilder2);
			handler.AppendLiteral("[0x");
			handler.AppendFormatted(item.Key, "X8");
			handler.AppendLiteral(": ");
			handler.AppendFormatted(string.Join(",", item.Select(((uint cont, uint id) x) => x.id.ToString("X8")).Distinct().Take(6)));
			handler.AppendFormatted((item.Count() > 6) ? ",…" : "");
			handler.AppendLiteral("]");
			stringBuilder2.Append(ref handler);
		}
		if (list.Count != 0)
		{
			return stringBuilder.ToString();
		}
		return "нет листьев";
	}

	private static List<string> OurNodes(uint h, Func<uint, RelData?> get, Dictionary<uint, (string group, RelData d)> ours)
	{
		List<string> res = new List<string>();
		Walk(h, 0, new HashSet<uint>());
		return res;
		void Walk(uint x, int depth, HashSet<uint> seen)
		{
			if (x != 0 && x != 3817852694u && depth <= 32 && seen.Add(x))
			{
				if (ours.TryGetValue(x, out (string, RelData) value))
				{
					res.Add(value.Item1);
				}
				RelData relData = get(x);
				if (relData != null && !(relData is Dat54SimpleSound))
				{
					MetaHash[] array = relData.GetSoundHashes() ?? Array.Empty<MetaHash>();
					foreach (MetaHash metaHash in array)
					{
						Walk(metaHash.Hash, depth + 1, seen);
					}
				}
			}
		}
	}

	internal static List<(uint cont, uint id)> Leaves(uint h, Func<uint, RelData?> get)
	{
		List<(uint, uint)> res = new List<(uint, uint)>();
		Walk(h, 0, new HashSet<uint>());
		return res;
		void Walk(uint x, int depth, HashSet<uint> seen)
		{
			if (x != 0 && x != 3817852694u && depth <= 32 && seen.Add(x))
			{
				RelData relData = get(x);
				if (relData != null)
				{
					if (relData is Dat54SimpleSound dat54SimpleSound)
					{
						res.Add((dat54SimpleSound.ContainerName.Hash, dat54SimpleSound.FileName.Hash & 0x1FFFFFFF));
					}
					else
					{
						MetaHash[] array = relData.GetSoundHashes() ?? Array.Empty<MetaHash>();
						foreach (MetaHash metaHash in array)
						{
							Walk(metaHash.Hash, depth + 1, seen);
						}
					}
				}
			}
		}
	}
}
