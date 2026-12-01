using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Billboards;

public static class BillboardPlanner
{
	public static string CopyName(uint arch)
	{
		return "miami_bb_" + arch.ToString("x8");
	}

	public static uint Joaat(string name)
	{
		return JenkHash.GenHash((name ?? "").ToLowerInvariant());
	}

	public static (BillboardRoute Route, string? Dlc, string? ContainerRel, string? InnerPath) RouteOf(string at)
	{
		if (string.IsNullOrWhiteSpace(at))
		{
			return (Route: BillboardRoute.Overlay, Dlc: null, ContainerRel: null, InnerPath: null);
		}
		int num = at.IndexOf(':');
		if (num <= 0)
		{
			return (Route: BillboardRoute.Overlay, Dlc: null, ContainerRel: null, InnerPath: null);
		}
		string[] array = at.Substring(0, num).Replace('\\', '/').Trim('/')
			.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length != 5 || !array[0].Equals("update", StringComparison.OrdinalIgnoreCase) || !array[1].Equals("x64", StringComparison.OrdinalIgnoreCase) || !array[2].Equals("dlcpacks", StringComparison.OrdinalIgnoreCase) || !array[4].Equals("dlc.rpf", StringComparison.OrdinalIgnoreCase) || !array[3].StartsWith("patchday", StringComparison.OrdinalIgnoreCase))
		{
			return (Route: BillboardRoute.Overlay, Dlc: null, ContainerRel: null, InnerPath: null);
		}
		string[] array2 = at.Substring(num + 1).Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		int num2 = -1;
		for (int i = 0; i < array2.Length - 1; i++)
		{
			if (array2[i].EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				num2 = i;
			}
		}
		if (num2 < 0)
		{
			return (Route: BillboardRoute.Overlay, Dlc: null, ContainerRel: null, InnerPath: null);
		}
		return (Route: BillboardRoute.DlcPatch, Dlc: array[3].ToLowerInvariant(), ContainerRel: string.Join('/', array2.Take(num2 + 1)).ToLowerInvariant(), InnerPath: string.Join('/', array2.Skip(num2 + 1)).ToLowerInvariant());
	}

	private static void Push<TK, TV>(Dictionary<TK, List<TV>> map, TK key, TV value) where TK : notnull
	{
		if (!map.TryGetValue(key, out List<TV> value2))
		{
			value2 = (map[key] = new List<TV>());
		}
		value2.Add(value);
	}

	public static Dictionary<uint, BbCopy> DictionaryCopies(BbProject p, BillboardInventory inv)
	{
		Dictionary<uint, BbCopy> dictionary = new Dictionary<uint, BbCopy>();
		if (1 == 0)
		{
			return dictionary;
		}
		Dictionary<string, List<(BbBoard, BbEntry, string, BbSheet)>> dictionary2 = new Dictionary<string, List<(BbBoard, BbEntry, string, BbSheet)>>(StringComparer.Ordinal);
		List<string> list = new List<string>();
		foreach (BbBoard board in inv.Boards)
		{
			string item = BillboardLooks.PaintKey(BillboardLooks.LookOf(p, board.Id));
			foreach (BbEntry face in board.Faces)
			{
				BbSheet bbSheet = inv.Sheet(face.Sheet);
				if ((object)bbSheet != null && !bbSheet.Big && bbSheet.File.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
				{
					if (!dictionary2.ContainsKey(bbSheet.File))
					{
						list.Add(bbSheet.File);
					}
					Push(dictionary2, bbSheet.File, (board, face, item, bbSheet));
				}
			}
		}
		foreach (string item2 in list)
		{
			List<(BbBoard, BbEntry, string, BbSheet)> list2 = dictionary2[item2];
			HashSet<long> hashSet = new HashSet<long>();
			for (int i = 0; i < list2.Count; i++)
			{
				for (int j = i + 1; j < list2.Count; j++)
				{
					(BbBoard, BbEntry, string, BbSheet) tuple = list2[i];
					(BbBoard, BbEntry, string, BbSheet) tuple2 = list2[j];
					if (!(tuple.Item2.Sheet != tuple2.Item2.Sheet) && ArchKey(tuple.Item2) != ArchKey(tuple2.Item2) && !(tuple.Item3 == tuple2.Item3) && BillboardInventory.Overlaps(tuple.Item2.Clip, tuple2.Item2.Clip))
					{
						hashSet.Add(ArchKey(tuple.Item2));
						hashSet.Add(ArchKey(tuple2.Item2));
					}
				}
			}
			if (hashSet.Count == 0)
			{
				continue;
			}
			Dictionary<long, string> dictionary3 = new Dictionary<long, string>();
			List<long> list3 = new List<long>();
			Dictionary<long, string> splittable = new Dictionary<long, string>();
			foreach (var item3 in list2)
			{
				long num = ArchKey(item3.Item2);
				if (hashSet.Contains(num))
				{
					if (!dictionary3.ContainsKey(num))
					{
						dictionary3[num] = item3.Item3;
						list3.Add(num);
					}
					if (!string.IsNullOrEmpty(item3.Item2.Split))
					{
						splittable[num] = item3.Item2.Split;
					}
				}
			}
			List<long> list4 = list3.Where((long a) => !splittable.ContainsKey(a)).ToList();
			string text;
			if (list4.Count > 0)
			{
				text = dictionary3[list4[0]];
			}
			else
			{
				text = (dictionary3.Values.Contains("stock") ? "stock" : dictionary3[list3[0]]);
			}
			foreach (long ak in list3)
			{
				if (!(dictionary3[ak] == text) && splittable.TryGetValue(ak, out string value) && ak >= 0)
				{
					uint num2 = (uint)ak;
					string at = list2.First(((BbBoard Board, BbEntry Entry, string Key, BbSheet Sheet) tuple3) => ArchKey(tuple3.Entry) == ak).Item4.At;
					dictionary[num2] = new BbCopy(num2, CopyName(num2), item2, at, value);
				}
			}
		}
		return dictionary;
		static long ArchKey(BbEntry e)
		{
			uint? arch = e.Arch;
			if (!arch.HasValue)
			{
				return -1L;
			}
			uint valueOrDefault = arch.GetValueOrDefault();
			return valueOrDefault;
		}
	}

	public static BillboardPlan Plan(BbProject p, BillboardInventory inv)
	{
		ArgumentNullException.ThrowIfNull(p, "p");
		ArgumentNullException.ThrowIfNull(inv, "inv");
		BillboardPlan billboardPlan = new BillboardPlan();
		Dictionary<uint, BbCopy> dictionary = DictionaryCopies(p, inv);
		uint key;
		BbCopy value;
		foreach (KeyValuePair<uint, BbCopy> item5 in dictionary)
		{
			item5.Deconstruct(out key, out value);
			uint key2 = key;
			BbCopy value2 = value;
			billboardPlan.Copies[key2] = value2;
		}
		IReadOnlyList<string> readOnlyList = BillboardLooks.Changed(p, inv);
		billboardPlan.Boards = readOnlyList.Count;
		Dictionary<string, List<BbPlanItem>> bySheet = new Dictionary<string, List<BbPlanItem>>(StringComparer.Ordinal);
		List<string> sheetOrder = new List<string>();
		Dictionary<string, List<(string, BbPlanItem)>> dictionary2 = new Dictionary<string, List<(string, BbPlanItem)>>(StringComparer.Ordinal);
		foreach (string item6 in readOnlyList)
		{
			BbBoard bbBoard = inv.Board(item6);
			if ((object)bbBoard == null)
			{
				continue;
			}
			BbLook bbLook = BillboardLooks.LookOf(p, item6);
			if (!BillboardLooks.Paints(bbLook))
			{
				continue;
			}
			for (int num = 0; num < bbBoard.Faces.Count; num++)
			{
				BbEntry bbEntry = bbBoard.Faces[num];
				BbPlanItem bbPlanItem = new BbPlanItem(bbBoard, bbLook, bbEntry, IsFar: false, num);
				uint? arch = bbEntry.Arch;
				object obj;
				if (arch.HasValue)
				{
					uint valueOrDefault = arch.GetValueOrDefault();
					if (dictionary.TryGetValue(valueOrDefault, out var value3))
					{
						obj = value3;
						goto IL_015f;
					}
				}
				obj = null;
				goto IL_015f;
				IL_015f:
				BbCopy bbCopy = (BbCopy)obj;
				if ((object)bbCopy != null && string.Equals(inv.Sheet(bbEntry.Sheet)?.File, bbCopy.File, StringComparison.Ordinal))
				{
					Push(dictionary2, bbCopy.Name, (bbEntry.Sheet, bbPlanItem));
				}
				else
				{
					ToSheet(bbEntry.Sheet, bbPlanItem);
				}
			}
			for (int i = 0; i < bbBoard.Far.Count; i++)
			{
				if (!bbBoard.Far[i].Shared)
				{
					ToSheet(bbBoard.Far[i].Sheet, new BbPlanItem(bbBoard, bbLook, bbBoard.Far[i], IsFar: true, i));
				}
			}
		}
		Dictionary<string, BbPlannedFile> files = new Dictionary<string, BbPlannedFile>(StringComparer.OrdinalIgnoreCase);
		foreach (string item7 in sheetOrder)
		{
			BbSheet bbSheet = inv.Sheet(item7);
			if ((object)bbSheet != null)
			{
				List<BbPlanItem> items = bySheet[item7];
				if (!bbSheet.Big)
				{
					Add(FileOf(bbSheet.File, bbSheet.File, bbSheet.At, null), bbSheet, hd2: false, items);
				}
				BbHd hd = bbSheet.Hd;
				if ((object)hd != null && !hd.Big)
				{
					Add(FileOf(hd.File, hd.File, hd.At, null), bbSheet, hd2: true, items);
				}
			}
		}
		foreach (KeyValuePair<uint, BbCopy> item8 in dictionary)
		{
			item8.Deconstruct(out key, out value);
			uint arch2 = key;
			BbCopy copy = value;
			BbPlannedFile bbPlannedFile = FileOf(copy.Name + ".ytd", copy.File, copy.At, arch2);
			if (dictionary2.TryGetValue(copy.Name, out var value4))
			{
				Dictionary<string, List<BbPlanItem>> dictionary3 = new Dictionary<string, List<BbPlanItem>>(StringComparer.Ordinal);
				List<string> list = new List<string>();
				foreach (var (text, value5) in value4)
				{
					if (!dictionary3.ContainsKey(text))
					{
						list.Add(text);
					}
					Push(dictionary3, text, value5);
				}
				foreach (string item9 in list)
				{
					BbSheet bbSheet2 = inv.Sheet(item9);
					if ((object)bbSheet2 != null)
					{
						Add(bbPlannedFile, bbSheet2, hd2: false, dictionary3[item9]);
					}
				}
			}
			foreach (BbBoard board in inv.Boards)
			{
				if (board.Faces.Any((BbEntry e) => e.Arch == arch2 && string.Equals(inv.Sheet(e.Sheet)?.File, copy.File, StringComparison.Ordinal)) && !bbPlannedFile.Boards.Contains(board.Id))
				{
					bbPlannedFile.Boards.Add(board.Id);
				}
			}
			if (!billboardPlan.Types.TryGetValue(copy.YtypAt, out List<(uint, uint, uint)> value6))
			{
				value6 = (billboardPlan.Types[copy.YtypAt] = new List<(uint, uint, uint)>());
			}
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(copy.File);
			value6.Add((arch2, Joaat(fileNameWithoutExtension), Joaat(copy.Name)));
		}
		if (p.DerustFrames)
		{
			foreach (BbFrameTexture texture in BillboardFrames.Textures)
			{
				FileOf(texture.File, texture.File, texture.At, null).Derust.Add(texture);
			}
			foreach (KeyValuePair<uint, BbCopy> item10 in dictionary)
			{
				item10.Deconstruct(out key, out value);
				uint value7 = key;
				BbCopy bbCopy2 = value;
				foreach (BbFrameTexture texture2 in BillboardFrames.Textures)
				{
					if (string.Equals(texture2.File, bbCopy2.File, StringComparison.OrdinalIgnoreCase))
					{
						FileOf(bbCopy2.Name + ".ytd", bbCopy2.File, bbCopy2.At, value7).Derust.Add(texture2);
					}
				}
			}
		}
		foreach (string item11 in readOnlyList)
		{
			BbBoard bbBoard2 = inv.Board(item11);
			if ((object)bbBoard2 == null)
			{
				continue;
			}
			BbLook bbLook2 = BillboardLooks.LookOf(p, item11);
			if (!BillboardLooks.Paints(bbLook2))
			{
				continue;
			}
			bool flag = bbLook2.Mode != "standard" && (!(bbLook2.Mode == "image") || !string.IsNullOrEmpty(bbLook2.Image.Asset));
			for (int num2 = 0; num2 < bbBoard2.Quads.Count; num2++)
			{
				BbQuad bbQuad = bbBoard2.Quads[num2];
				if (bbQuad.Uvs == null || flag)
				{
					BbPlannedFile bbPlannedFile2 = FileOf(bbQuad.File, bbQuad.File, bbQuad.At, null);
					bbPlannedFile2.Quads.Add(new BbPlanQuad(bbBoard2, bbLook2, bbQuad, num2));
					if (!bbPlannedFile2.Boards.Contains(item11))
					{
						bbPlannedFile2.Boards.Add(item11);
					}
				}
			}
		}
		foreach (string item12 in readOnlyList)
		{
			BbBoard bbBoard3 = inv.Board(item12);
			if ((object)bbBoard3 == null)
			{
				continue;
			}
			BbLook bbLook3 = BillboardLooks.LookOf(p, item12);
			if (bbLook3.Glow == 100)
			{
				continue;
			}
			foreach (BbGlowShader glowShader in bbBoard3.GlowShaders)
			{
				BbPlannedFile bbPlannedFile3 = FileOf(glowShader.File, glowShader.File, glowShader.At, null);
				bbPlannedFile3.Glow[glowShader.Shader] = BillboardRaster.GlowMultiplier(glowShader.Multiplier, bbLook3);
				if (!bbPlannedFile3.Boards.Contains(item12))
				{
					bbPlannedFile3.Boards.Add(item12);
				}
			}
		}
		foreach (BbPlannedFile item13 in files.Values.OrderBy((BbPlannedFile f) => f.Name, StringComparer.Ordinal))
		{
			if (item13.CopyArch.HasValue)
			{
				item13.Route = BillboardRoute.Txds;
			}
			else
			{
				(BillboardRoute Route, string? Dlc, string? ContainerRel, string? InnerPath) tuple2 = RouteOf(item13.At);
				BillboardRoute item = tuple2.Route;
				string item2 = tuple2.Dlc;
				string item3 = tuple2.ContainerRel;
				string item4 = tuple2.InnerPath;
				item13.Route = item;
				item13.Dlc = item2;
				item13.ContainerRel = item3;
				item13.InnerPath = item4;
			}
			billboardPlan.Files.Add(item13);
			billboardPlan.GlowShaders += item13.Glow.Count;
		}
		return billboardPlan;
		static void Add(BbPlannedFile f, BbSheet sheet, bool hd2, List<BbPlanItem> list3)
		{
			f.Sheets.Add(new BbPlannedSheet(sheet, hd2, list3.AsReadOnly()));
			foreach (BbPlanItem item14 in list3)
			{
				if (!f.Boards.Contains(item14.Board.Id))
				{
					f.Boards.Add(item14.Board.Id);
				}
			}
		}
		BbPlannedFile FileOf(string name, string source, string at, uint? copyArch)
		{
			if (!files.TryGetValue(name, out BbPlannedFile value8))
			{
				Dictionary<string, BbPlannedFile> dictionary4 = files;
				BbPlannedFile bbPlannedFile4 = new BbPlannedFile
				{
					Name = name,
					SourceFile = source,
					At = at,
					CopyArch = copyArch
				};
				value8 = bbPlannedFile4;
				dictionary4[name] = bbPlannedFile4;
			}
			return value8;
		}
		void ToSheet(string sheetId, BbPlanItem value8)
		{
			if (!bySheet.ContainsKey(sheetId))
			{
				sheetOrder.Add(sheetId);
			}
			Push(bySheet, sheetId, value8);
		}
	}
}
