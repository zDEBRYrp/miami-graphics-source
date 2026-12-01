using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class BillboardInventory
{
	public const bool SplitCopies = true;

	private const double OverlapEps = 0.0001;

	private static readonly Lazy<BillboardInventory> _default = new Lazy<BillboardInventory>(LoadDefault, LazyThreadSafetyMode.ExecutionAndPublication);

	private readonly Dictionary<string, BbSheet> _sheetById;

	private readonly Dictionary<string, BbBoard> _boardById;

	private readonly Dictionary<string, int> _boardIndex;

	private readonly Dictionary<string, int> _groupOf;

	private readonly Dictionary<string, (int Index, int Count)> _districtPos;

	private readonly Dictionary<string, List<(BbBoard Board, BbEntry Entry, int Index)>> _facesOnSheet;

	private readonly Dictionary<string, List<(BbBoard Board, BbEntry Entry, int Index)>> _farOnSheet;

	private readonly Dictionary<string, string> _linkedKind = new Dictionary<string, string>();

	private readonly Dictionary<string, IReadOnlyList<string>> _splitMates = new Dictionary<string, IReadOnlyList<string>>();

	private readonly object _memo = new object();

	public static BillboardInventory Default => _default.Value;

	public string SourceSha256 { get; }

	public string Version { get; }

	public IReadOnlyList<BbSheet> Sheets { get; }

	public IReadOnlyList<BbBoard> Boards { get; }

	public IReadOnlyList<BbDistrict> Districts { get; }

	public IReadOnlyList<IReadOnlyList<string>> Groups { get; }

	private BillboardInventory(string sha, IReadOnlyList<BbSheet> sheets, IReadOnlyList<BbBoard> boards)
	{
		SourceSha256 = sha;
		Version = ((sha.Length >= 12) ? sha.Substring(0, 12) : sha) + "-r8";
		Sheets = sheets;
		Boards = boards;
		_sheetById = new Dictionary<string, BbSheet>(StringComparer.Ordinal);
		foreach (BbSheet sheet in sheets)
		{
			_sheetById.TryAdd(sheet.Id, sheet);
		}
		_boardById = new Dictionary<string, BbBoard>(StringComparer.Ordinal);
		_boardIndex = new Dictionary<string, int>(StringComparer.Ordinal);
		for (int i = 0; i < boards.Count; i++)
		{
			if (_boardById.TryAdd(boards[i].Id, boards[i]))
			{
				_boardIndex[boards[i].Id] = i;
			}
		}
		List<string> list = new List<string>();
		Dictionary<string, List<string>> districtIds = new Dictionary<string, List<string>>(StringComparer.Ordinal);
		Dictionary<string, List<string>> districtZones = new Dictionary<string, List<string>>(StringComparer.Ordinal);
		foreach (BbBoard board in boards)
		{
			if (!districtIds.TryGetValue(board.District, out List<string> value))
			{
				value = (districtIds[board.District] = new List<string>());
				districtZones[board.District] = new List<string>();
				list.Add(board.District);
			}
			value.Add(board.Id);
			List<string> list3 = districtZones[board.District];
			if (!list3.Contains(board.Zone))
			{
				list3.Add(board.Zone);
			}
		}
		Districts = list.Select((string d) => new BbDistrict(d, districtZones[d].AsReadOnly(), districtIds[d].AsReadOnly())).ToList().AsReadOnly();
		_districtPos = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
		foreach (BbDistrict district in Districts)
		{
			for (int num = 0; num < district.Ids.Count; num++)
			{
				_districtPos[district.Ids[num]] = (num + 1, district.Ids.Count);
			}
		}
		_facesOnSheet = new Dictionary<string, List<(BbBoard, BbEntry, int)>>(StringComparer.Ordinal);
		_farOnSheet = new Dictionary<string, List<(BbBoard, BbEntry, int)>>(StringComparer.Ordinal);
		foreach (BbBoard board2 in boards)
		{
			for (int num2 = 0; num2 < board2.Faces.Count; num2++)
			{
				Add(_facesOnSheet, board2.Faces[num2].Sheet, (board2, board2.Faces[num2], num2));
			}
			for (int num3 = 0; num3 < board2.Far.Count; num3++)
			{
				Add(_farOnSheet, board2.Far[num3].Sheet, (board2, board2.Far[num3], num3));
			}
		}
		int[] parent = new int[boards.Count];
		for (int num4 = 0; num4 < parent.Length; num4++)
		{
			parent[num4] = num4;
		}
		bool flag = true;
		Dictionary<string, List<(int, double[], uint?, bool)>> dictionary = new Dictionary<string, List<(int, double[], uint?, bool)>>(StringComparer.Ordinal);
		for (int num5 = 0; num5 < boards.Count; num5++)
		{
			BbBoard bbBoard = boards[num5];
			if (_boardIndex[bbBoard.Id] != num5)
			{
				continue;
			}
			foreach (BbEntry face in bbBoard.Faces)
			{
				if (!dictionary.TryGetValue(face.Sheet, out var value2))
				{
					value2 = (dictionary[face.Sheet] = new List<(int, double[], uint?, bool)>());
				}
				bool flag2 = !string.IsNullOrEmpty(face.Split);
				foreach (var item in value2)
				{
					if (item.Item1 != num5 && Overlaps(item.Item2, face.Clip) && (!((flag && item.Item4) & flag2) || item.Item3 == face.Arch))
					{
						parent[Find(num5)] = Find(item.Item1);
					}
				}
				value2.Add((num5, face.Clip, face.Arch, flag2));
			}
		}
		List<List<string>> list5 = new List<List<string>>();
		Dictionary<int, int> dictionary2 = new Dictionary<int, int>();
		_groupOf = new Dictionary<string, int>(StringComparer.Ordinal);
		for (int num6 = 0; num6 < boards.Count; num6++)
		{
			string id = boards[num6].Id;
			if (_boardIndex[id] == num6)
			{
				int key = Find(num6);
				if (!dictionary2.TryGetValue(key, out var value3))
				{
					value3 = (dictionary2[key] = list5.Count);
					list5.Add(new List<string>());
				}
				list5[value3].Add(id);
				_groupOf[id] = value3;
			}
		}
		Groups = ((IEnumerable<List<string>>)list5).Select((Func<List<string>, IReadOnlyList<string>>)((List<string> g) => g.AsReadOnly())).ToList().AsReadOnly();
		int Find(int num7)
		{
			while (parent[num7] != num7)
			{
				parent[num7] = parent[parent[num7]];
				num7 = parent[num7];
			}
			return num7;
		}
	}

	private static void Add<T>(Dictionary<string, List<T>> map, string key, T value)
	{
		if (!map.TryGetValue(key, out List<T> value2))
		{
			value2 = (map[key] = new List<T>());
		}
		value2.Add(value);
	}

	internal static bool Overlaps(double[] a, double[] b)
	{
		if (Math.Min(a[2], b[2]) - Math.Max(a[0], b[0]) > 0.0001)
		{
			return Math.Min(a[3], b[3]) - Math.Max(a[1], b[1]) > 0.0001;
		}
		return false;
	}

	public BbSheet? Sheet(string id)
	{
		if (id == null || !_sheetById.TryGetValue(id, out BbSheet value))
		{
			return null;
		}
		return value;
	}

	public BbBoard? Board(string id)
	{
		if (id == null || !_boardById.TryGetValue(id, out BbBoard value))
		{
			return null;
		}
		return value;
	}

	public int IndexOf(string boardId)
	{
		if (boardId == null || !_boardIndex.TryGetValue(boardId, out var value))
		{
			return -1;
		}
		return value;
	}

	public int GroupOf(string id)
	{
		if (id == null || !_groupOf.TryGetValue(id, out var value))
		{
			return -1;
		}
		return value;
	}

	public IReadOnlyList<string> Linked(string id)
	{
		int num = GroupOf(id);
		if (num < 0)
		{
			return new string[1] { id };
		}
		return Groups[num];
	}

	public string LinkedKind(string id)
	{
		lock (_memo)
		{
			if (_linkedKind.TryGetValue(id, out string value))
			{
				return value;
			}
		}
		IReadOnlyList<string> readOnlyList = Linked(id);
		BbBoard bbBoard = Board(id);
		string text;
		if (readOnlyList.Count < 2 || bbBoard == null)
		{
			text = "none";
		}
		else
		{
			bool flag = true;
			foreach (string item in readOnlyList)
			{
				if (item == id)
				{
					continue;
				}
				BbBoard bbBoard2 = Board(item);
				if (!(bbBoard2 == null))
				{
					double num = Hypot(bbBoard2.Position[0] - bbBoard.Position[0], bbBoard2.Position[1] - bbBoard.Position[1]);
					if (bbBoard2.Model != bbBoard.Model || !(num < 6.0))
					{
						flag = false;
						break;
					}
				}
			}
			text = (flag ? "sides" : "sheet");
		}
		lock (_memo)
		{
			_linkedKind[id] = text;
			return text;
		}
	}

	public IReadOnlyList<string> SplitMates(string id)
	{
		lock (_memo)
		{
			if (_splitMates.TryGetValue(id, out IReadOnlyList<string> value))
			{
				return value;
			}
		}
		List<string> list = new List<string>();
		List<BbEntry> splits = Board(id)?.Faces.Where((BbEntry f) => !string.IsNullOrEmpty(f.Split)).ToList() ?? new List<BbEntry>();
		if (1 != 0 && splits.Count > 0)
		{
			foreach (BbBoard board in Boards)
			{
				if (!(board.Id == id) && board.Faces.Any((BbEntry n) => splits.Any((BbEntry a) => a.Sheet == n.Sheet && a.Arch != n.Arch && Overlaps(a.Clip, n.Clip))))
				{
					list.Add(board.Id);
				}
			}
		}
		IReadOnlyList<string> readOnlyList = list.AsReadOnly();
		lock (_memo)
		{
			_splitMates[id] = readOnlyList;
			return readOnlyList;
		}
	}

	public bool BigHd(string id)
	{
		return Board(id)?.Faces.Any((BbEntry f) =>
		{
			BbSheet? bbSheet = Sheet(f.Sheet);
			return (object)bbSheet != null && bbSheet.Hd?.Big == true;
		}) ?? false;
	}

	public (int W, int H) Recommended(string id)
	{
		BbBoard bbBoard = Board(id);
		int num = 0;
		int num2 = 0;
		if (bbBoard != null)
		{
			foreach (BbEntry face in bbBoard.Faces)
			{
				BbSheet bbSheet = Sheet(face.Sheet);
				if (!(bbSheet == null))
				{
					BbHd hd = bbSheet.Hd;
					int sheetW = (((object)hd != null && hd.Width > 0) ? hd.Width : bbSheet.Width);
					BbHd hd2 = bbSheet.Hd;
					int sheetH = (((object)hd2 != null && hd2.Height > 0) ? hd2.Height : bbSheet.Height);
					var (num3, num4) = BillboardRaster.Pixels(face, sheetW, sheetH);
					if ((long)num3 * (long)num4 > (long)num * (long)num2)
					{
						num = num3;
						num2 = num4;
					}
				}
			}
		}
		if ((object)bbBoard != null && bbBoard.Rewrap && num > 0)
		{
			double num5 = Aspect(bbBoard);
			int num6 = Math.Max(num, num2);
			if (num5 >= 1.0)
			{
				num = num6;
				num2 = (int)JsRound((double)num6 / num5);
			}
			else
			{
				num = (int)JsRound((double)num6 * num5);
				num2 = num6;
			}
		}
		if (num == 0)
		{
			double num7 = ((bbBoard != null) ? Aspect(bbBoard) : 1.0);
			if (num7 >= 1.0)
			{
				num = 1024;
				num2 = (int)JsRound(1024.0 / num7);
			}
			else
			{
				num = (int)JsRound(1024.0 * num7);
				num2 = 1024;
			}
		}
		double num8 = Math.Min(1.0, 2048.0 / (double)Math.Max(num, num2));
		return (W: Math.Max(1, (int)JsRound((double)num * num8)), H: Math.Max(1, (int)JsRound((double)num2 * num8)));
	}

	public (int Index, int Count) DistrictPosition(string id)
	{
		if (id == null || !_districtPos.TryGetValue(id, out (int, int) value))
		{
			return (Index: 0, Count: 0);
		}
		return value;
	}

	public IReadOnlyList<(BbBoard Board, BbEntry Entry, int Index)> FacesOnSheet(string sheetId)
	{
		if (sheetId == null || !_facesOnSheet.TryGetValue(sheetId, out List<(BbBoard, BbEntry, int)> value))
		{
			return Array.Empty<(BbBoard, BbEntry, int)>();
		}
		return value;
	}

	public IReadOnlyList<(BbBoard Board, BbEntry Entry, int Index)> FarOnSheet(string sheetId)
	{
		if (sheetId == null || !_farOnSheet.TryGetValue(sheetId, out List<(BbBoard, BbEntry, int)> value))
		{
			return Array.Empty<(BbBoard, BbEntry, int)>();
		}
		return value;
	}

	public static double Aspect(BbBoard b)
	{
		return Side(0) / Side(1);
		double Side(int i)
		{
			double num = ((b.Size != null && b.Size.Length > i) ? b.Size[i] : double.NaN);
			if (double.IsNaN(num) || num == 0.0)
			{
				num = 1.0;
			}
			return Math.Max(0.05, num);
		}
	}

	internal static double JsRound(double v)
	{
		return Math.Floor(v + 0.5);
	}

	private static double Hypot(double x, double y)
	{
		return Math.Sqrt(x * x + y * y);
	}

	private static BillboardInventory LoadDefault()
	{
		Assembly assembly = typeof(BillboardInventory).Assembly;
		string name = assembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("billboards.inventory.json", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("Опись билбордов не встроена в сборку (Resources/billboards/inventory.json)");
		using Stream stream = assembly.GetManifestResourceStream(name);
		using StreamReader streamReader = new StreamReader(stream);
		return Parse(streamReader.ReadToEnd());
	}

	public static BillboardInventory Parse(string json)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(json);
		JsonElement rootElement = jsonDocument.RootElement;
		string sha = Str(rootElement, "sourceSha256");
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		List<BbBoard> list = new List<BbBoard>();
		if (rootElement.TryGetProperty("boards", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				IReadOnlyList<BbEntry> faces = Entries(item, "faces");
				IReadOnlyList<BbEntry> readOnlyList = Entries(item, "far");
				foreach (BbEntry item2 in readOnlyList)
				{
					hashSet.Add(item2.Sheet);
				}
				List<BbGlowShader> list2 = new List<BbGlowShader>();
				if (item.TryGetProperty("glowShaders", out var value2) && value2.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item3 in value2.EnumerateArray())
					{
						list2.Add(new BbGlowShader(Str(item3, "file"), Str(item3, "at"), Int(item3, "shader"), Num(item3, "multiplier", 1.0)));
					}
				}
				BbScene scene = null;
				if (item.TryGetProperty("scene", out var value3) && value3.ValueKind == JsonValueKind.Object)
				{
					scene = new BbScene(Str(value3, "file"), Int(value3, "part"));
				}
				list.Add(new BbBoard(Str(item, "id"), Str(item, "label"), Str(item, "district"), Str(item, "zone"), Nums(item, "position"), Num(item, "facing", 0.0), Nums(item, "size"), Str(item, "model"), Bool(item, "glow"), list2.AsReadOnly(), faces, readOnlyList, scene)
				{
					Quads = Quads(item),
					Rewrap = Bool(item, "rewrap"),
					RewrapFront = Bool(item, "rewrapFront"),
					Kind = KindOf(Str(item, "kind"))
				});
			}
		}
		List<BbSheet> list3 = new List<BbSheet>();
		if (rootElement.TryGetProperty("sheets", out var value4) && value4.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item4 in value4.EnumerateArray())
			{
				BbHd hd = null;
				if (item4.TryGetProperty("hd", out var value5) && value5.ValueKind == JsonValueKind.Object)
				{
					hd = new BbHd(Str(value5, "file"), Str(value5, "at"), Int(value5, "width"), Int(value5, "height"), Bool(value5, "big"));
				}
				string text = Str(item4, "id");
				list3.Add(new BbSheet(text, Str(item4, "name"), Str(item4, "file"), Str(item4, "at"), Str(item4, "format"), Int(item4, "width"), Int(item4, "height"), hd, Str(item4, "colour"), Bool(item4, "big"), hashSet.Contains(text)));
			}
		}
		return new BillboardInventory(sha, list3.AsReadOnly(), list.AsReadOnly());
	}

	private static string KindOf(string kind)
	{
		bool flag;
		switch (kind)
		{
		case "roof":
		case "banner":
		case "vertical":
		case "giant":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return "board";
		}
		return kind;
	}

	private static IReadOnlyList<BbQuad> Quads(JsonElement board)
	{
		if (!board.TryGetProperty("quads", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<BbQuad>();
		}
		List<BbQuad> list = new List<BbQuad>();
		foreach (JsonElement item in value.EnumerateArray())
		{
			uint? model = ((item.TryGetProperty("model", out var value2) && value2.ValueKind == JsonValueKind.Number) ? new uint?((uint)value2.GetInt64()) : ((uint?)null));
			List<int[]> list2 = new List<int[]>();
			if (item.TryGetProperty("tris", out var value3) && value3.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item2 in value3.EnumerateArray())
				{
					if (item2.ValueKind == JsonValueKind.Array && item2.GetArrayLength() == 3)
					{
						list2.Add((from x in item2.EnumerateArray()
							select x.GetInt32()).ToArray());
					}
				}
			}
			double[] array = Nums(item, "uv");
			List<double[]> list3 = null;
			if (item.TryGetProperty("uvs", out var value4) && value4.ValueKind == JsonValueKind.Array)
			{
				list3 = new List<double[]>();
				foreach (JsonElement item3 in value4.EnumerateArray())
				{
					if (item3.ValueKind == JsonValueKind.Array && item3.GetArrayLength() == 6)
					{
						list3.Add((from x in item3.EnumerateArray()
							select (x.ValueKind != JsonValueKind.Number) ? 0.0 : x.GetDouble()).ToArray());
					}
				}
				if (list3.Count != list2.Count)
				{
					continue;
				}
			}
			if ((list3 != null || array.Length >= 4) && list2.Count != 0)
			{
				list.Add(new BbQuad(Int(item, "level"), Str(item, "file"), Str(item, "at"), model, Int(item, "geo"), Str(item, "tex"), list2.AsReadOnly(), array)
				{
					Uvs = list3?.AsReadOnly(),
					Lod = Int(item, "lod")
				});
			}
		}
		return list.AsReadOnly();
	}

	private static IReadOnlyList<BbEntry> Entries(JsonElement board, string name)
	{
		List<BbEntry> list = new List<BbEntry>();
		if (!board.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return list.AsReadOnly();
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			double[] array = Nums(item, "clip");
			if (array.Length < 4)
			{
				array = new double[4] { 0.0, 0.0, 1.0, 1.0 };
			}
			double[][] array2 = new double[3][];
			if (item.TryGetProperty("map", out var value2) && value2.ValueKind == JsonValueKind.Array)
			{
				int num = 0;
				foreach (JsonElement item2 in value2.EnumerateArray())
				{
					if (num >= 3)
					{
						break;
					}
					double[] array3 = new double[2];
					int num2 = 0;
					if (item2.ValueKind == JsonValueKind.Array)
					{
						foreach (JsonElement item3 in item2.EnumerateArray())
						{
							if (num2 >= 2)
							{
								break;
							}
							array3[num2++] = ((item3.ValueKind == JsonValueKind.Number) ? item3.GetDouble() : 0.0);
						}
					}
					array2[num++] = array3;
				}
			}
			for (int i = 0; i < 3; i++)
			{
				double[][] array4 = array2;
				int num3 = i;
				if (array4[num3] == null)
				{
					array4[num3] = new double[2];
				}
			}
			uint? arch = null;
			if (item.TryGetProperty("arch", out var value3) && value3.ValueKind == JsonValueKind.Number)
			{
				long value5;
				if (value3.TryGetUInt32(out var value4))
				{
					arch = value4;
				}
				else if (value3.TryGetInt64(out value5))
				{
					arch = (uint)value5;
				}
			}
			string text = ((item.TryGetProperty("split", out var value6) && value6.ValueKind == JsonValueKind.String) ? value6.GetString() : null);
			int? level = ((item.TryGetProperty("level", out var value7) && value7.ValueKind == JsonValueKind.Number) ? new int?(value7.GetInt32()) : ((int?)null));
			list.Add(new BbEntry(Str(item, "sheet"), array, array2, arch, string.IsNullOrEmpty(text) ? null : text, level)
			{
				Shared = Bool(item, "shared")
			});
		}
		return list.AsReadOnly();
	}

	private static string Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString() ?? "";
	}

	private static int Int(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return 0;
		}
		return (int)Math.Round(value.GetDouble());
	}

	private static double Num(JsonElement e, string name, double fallback)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return fallback;
		}
		return value.GetDouble();
	}

	private static bool Bool(JsonElement e, string name)
	{
		if (e.TryGetProperty(name, out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	private static double[] Nums(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<double>();
		}
		List<double> list = new List<double>();
		foreach (JsonElement item in value.EnumerateArray())
		{
			list.Add((item.ValueKind == JsonValueKind.Number) ? item.GetDouble() : 0.0);
		}
		return list.ToArray();
	}
}
