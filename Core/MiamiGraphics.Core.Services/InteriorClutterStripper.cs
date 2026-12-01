using System;
using System.Collections.Generic;
using System.Linq;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services;

public static class InteriorClutterStripper
{
	public sealed record Result(byte[]? Data, int Before, int After, IReadOnlyList<string> RemovedNames, string? ErrorMessage = null);

	public static IReadOnlyList<uint> HashesOf(byte[] ytypData)
	{
		try
		{
			YtypFile ytypFile = new YtypFile();
			ytypFile.Load(ytypData);
			return (ytypFile.AllArchetypes ?? Array.Empty<Archetype>()).OfType<MloArchetype>().SelectMany((MloArchetype m) => m.entities ?? Array.Empty<MCEntityDef>()).Select((Func<MCEntityDef, uint>)((MCEntityDef e) => e._Data.archetypeName))
				.Distinct()
				.ToList();
		}
		catch
		{
			return Array.Empty<uint>();
		}
	}

	public static Result Strip(byte[] vanillaYtyp, IReadOnlyDictionary<uint, string> names)
	{
		YtypFile ytypFile;
		try
		{
			ytypFile = new YtypFile();
			ytypFile.Load(vanillaYtyp);
		}
		catch (Exception ex)
		{
			return new Result(null, 0, 0, Array.Empty<string>(), "файл интерьера не разобрался: " + ex.GetType().Name);
		}
		List<MloArchetype> list = (ytypFile.AllArchetypes ?? Array.Empty<Archetype>()).OfType<MloArchetype>().ToList();
		if (list.Count == 0)
		{
			return new Result(null, 0, 0, Array.Empty<string>(), "в файле нет интерьеров");
		}
		List<string> list2 = new List<string>();
		int num = 0;
		int num2 = 0;
		foreach (MloArchetype item in list)
		{
			MCEntityDef[] array = item.entities ?? Array.Empty<MCEntityDef>();
			num += array.Length;
			int[] array2 = new int[array.Length];
			List<MCEntityDef> list3 = new List<MCEntityDef>(array.Length);
			for (int i = 0; i < array.Length; i++)
			{
				names.TryGetValue(array[i]._Data.archetypeName, out string value);
				if (InteriorClutterRules.IsClutter(value))
				{
					list2.Add(value);
					array2[i] = -1;
				}
				else
				{
					array2[i] = list3.Count;
					list3.Add(array[i]);
				}
			}
			item.entities = list3.ToArray();
			for (int j = 0; j < item.entities.Length; j++)
			{
				item.entities[j].Index = j;
			}
			num2 += list3.Count;
			MCMloRoomDef[] array3 = item.rooms ?? Array.Empty<MCMloRoomDef>();
			foreach (MCMloRoomDef obj in array3)
			{
				obj.AttachedObjects = RemapAttachments(obj.AttachedObjects, array2);
			}
			MCMloPortalDef[] array4 = item.portals ?? Array.Empty<MCMloPortalDef>();
			foreach (MCMloPortalDef obj2 in array4)
			{
				obj2.AttachedObjects = RemapAttachments(obj2.AttachedObjects, array2);
			}
		}
		if (list2.Count == 0)
		{
			return new Result(null, num, num2, list2, "убирать нечего");
		}
		byte[] array5;
		try
		{
			array5 = ytypFile.Save();
		}
		catch (Exception ex2)
		{
			return new Result(null, num, num2, Array.Empty<string>(), "файл не пересобрался: " + ex2.GetType().Name + ": " + ex2.Message);
		}
		string text = FindDanglingAttachments(array5);
		if (text != null)
		{
			return new Result(null, num, num2, Array.Empty<string>(), text);
		}
		return new Result(array5, num, num2, list2.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase).ToList());
	}

	internal static uint[] RemapAttachments(uint[]? attached, int[] map)
	{
		if (attached == null || attached.Length == 0)
		{
			return Array.Empty<uint>();
		}
		List<uint> list = new List<uint>(attached.Length);
		foreach (uint num in attached)
		{
			if (num < map.Length)
			{
				int num2 = map[num];
				if (num2 >= 0)
				{
					list.Add((uint)num2);
				}
			}
		}
		return list.ToArray();
	}

	private static string? FindDanglingAttachments(byte[] ytypData)
	{
		try
		{
			YtypFile ytypFile = new YtypFile();
			ytypFile.Load(ytypData);
			foreach (MloArchetype item in (ytypFile.AllArchetypes ?? Array.Empty<Archetype>()).OfType<MloArchetype>())
			{
				int count = item.entities?.Length ?? 0;
				int num = (item.rooms ?? Array.Empty<MCMloRoomDef>()).SelectMany((MCMloRoomDef r) => r.AttachedObjects ?? Array.Empty<uint>()).Count((uint i) => i >= count) + (item.portals ?? Array.Empty<MCMloPortalDef>()).SelectMany((MCMloPortalDef pt) => pt.AttachedObjects ?? Array.Empty<uint>()).Count((uint i) => i >= count);
				if (num > 0)
				{
					return $"интерьер {item.Name}: {num} привязок ссылаются за конец списка из {count} объектов - такой файл роняет игру, не отдаём";
				}
			}
			return null;
		}
		catch (Exception ex)
		{
			return "собранный файл не перечитался: " + ex.GetType().Name + ": " + ex.Message;
		}
	}
}
