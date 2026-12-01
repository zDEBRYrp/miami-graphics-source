using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxWeaponFxTable
{
	private readonly List<string> _lines;

	private readonly Dictionary<string, int> _rows = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<int, List<int>> _infos = new Dictionary<int, List<int>>();

	public static readonly int[] BulletColumns = FxBloodTable.BulletColumns;

	public IReadOnlyCollection<string> Materials => _rows.Keys;

	public IReadOnlyCollection<int> InfoIds => _infos.Keys;

	private FxWeaponFxTable(List<string> lines)
	{
		_lines = lines;
		string text = null;
		for (int i = 0; i < _lines.Count; i++)
		{
			string text2 = _lines[i].Trim();
			bool flag;
			switch (text2)
			{
			case "WEAPONFX_TABLE_START":
				text = "t";
				continue;
			case "WEAPONFX_INFO_START":
				text = "i";
				continue;
			case "WEAPONFX_TABLE_END":
			case "WEAPONFX_INFO_END":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				text = null;
			}
			else
			{
				if (text2.Length == 0 || text2[0] == '#' || text == null)
				{
					continue;
				}
				List<(int, int)> list = Tokens(_lines[i]);
				string text3 = _lines[i].Substring(list[0].Item1, list[0].Item2);
				int result;
				if (text == "t" && char.IsLetter(text3[0]) && list.Count > 1)
				{
					_rows.TryAdd(text3, i);
				}
				else if (text == "i" && list.Count >= 8 && int.TryParse(text3, NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
				{
					if (!_infos.TryGetValue(result, out List<int> value))
					{
						value = (_infos[result] = new List<int>());
					}
					value.Add(i);
				}
			}
		}
	}

	public static FxWeaponFxTable Parse(string text)
	{
		List<string> list = new List<string>();
		int num = 0;
		for (int i = 0; i < text.Length; i++)
		{
			if (text[i] == '\n')
			{
				list.Add(text.Substring(num, i - num + 1));
				num = i + 1;
			}
		}
		if (num < text.Length)
		{
			list.Add(text.Substring(num));
		}
		return new FxWeaponFxTable(list);
	}

	public static FxWeaponFxTable Parse(byte[] bytes)
	{
		return Parse(Encoding.Latin1.GetString(bytes));
	}

	public override string ToString()
	{
		return string.Concat(_lines);
	}

	public byte[] ToBytes()
	{
		return Encoding.Latin1.GetBytes(ToString());
	}

	public int Cell(string material, int col)
	{
		if (!_rows.TryGetValue(material, out var value))
		{
			return -1;
		}
		string text = Token(value, col + 1);
		if (text == null || !int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return -1;
		}
		return result;
	}

	public IReadOnlyList<string?> Fx(int id)
	{
		if (!_infos.TryGetValue(id, out List<int> value))
		{
			return Array.Empty<string>();
		}
		return value.Select((int l) =>
		{
			string text = Tail(l, 4);
			return (text == null || !(text != "-")) ? null : text;
		}).ToList();
	}

	public IReadOnlyList<double> Scale(int id)
	{
		if (!_infos.TryGetValue(id, out List<int> value))
		{
			return Array.Empty<double>();
		}
		return value.Select((int l) => (!double.TryParse(Tail(l, 2), NumberStyles.Float, CultureInfo.InvariantCulture, out var result)) ? 1.0 : result).ToList();
	}

	public void SetFx(int id, string effect)
	{
		if (!_infos.TryGetValue(id, out List<int> value))
		{
			return;
		}
		foreach (int item in value)
		{
			string text = Tail(item, 4);
			if (text != null && text != "-")
			{
				SetTail(item, 4, effect);
			}
		}
	}

	public void ScaleFx(int id, double k)
	{
		if (!_infos.TryGetValue(id, out List<int> value))
		{
			return;
		}
		foreach (int item in value)
		{
			if (double.TryParse(Tail(item, 2), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				SetTail(item, 2, Math.Round(result * k, 2).ToString("0.0#", CultureInfo.InvariantCulture));
			}
		}
	}

	public HashSet<int> BulletInfos(IEnumerable<string> materials)
	{
		HashSet<int> hashSet = new HashSet<int>();
		foreach (string material in materials)
		{
			int[] bulletColumns = BulletColumns;
			foreach (int col in bulletColumns)
			{
				int num = Cell(material, col);
				if (num > 0 && _infos.ContainsKey(num))
				{
					hashSet.Add(num);
				}
			}
		}
		return hashSet;
	}

	public Dictionary<int, HashSet<string>> InfoOwners()
	{
		Dictionary<int, HashSet<string>> dictionary = new Dictionary<int, HashSet<string>>();
		foreach (string key in _rows.Keys)
		{
			int[] bulletColumns = BulletColumns;
			foreach (int col in bulletColumns)
			{
				int num = Cell(key, col);
				if (num > 0)
				{
					if (!dictionary.TryGetValue(num, out var value))
					{
						value = (dictionary[num] = new HashSet<string>(StringComparer.OrdinalIgnoreCase));
					}
					value.Add(key);
				}
			}
		}
		return dictionary;
	}

	private static List<(int Start, int Len)> Tokens(string line)
	{
		List<(int, int)> list = new List<(int, int)>();
		int i = 0;
		while (i < line.Length)
		{
			for (; i < line.Length && char.IsWhiteSpace(line[i]); i++)
			{
			}
			if (i >= line.Length)
			{
				break;
			}
			int num = i;
			for (; i < line.Length && !char.IsWhiteSpace(line[i]); i++)
			{
			}
			list.Add((num, i - num));
		}
		return list;
	}

	private string? Token(int line, int index)
	{
		List<(int, int)> list = Tokens(_lines[line]);
		if (index >= 0 && index < list.Count)
		{
			return _lines[line].Substring(list[index].Item1, list[index].Item2);
		}
		return null;
	}

	private string? Tail(int line, int fromEnd)
	{
		return Token(line, Tokens(_lines[line]).Count - fromEnd);
	}

	private void SetTail(int line, int fromEnd, string value)
	{
		string text = _lines[line];
		List<(int, int)> list = Tokens(text);
		int num = list.Count - fromEnd;
		if (num >= 0)
		{
			var (num2, num3) = list[num];
			_lines[line] = text.Substring(0, num2) + value + text.Substring(num2 + num3);
		}
	}
}
