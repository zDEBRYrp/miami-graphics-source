using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxBloodTable
{
	private readonly List<string> _lines;

	private readonly List<(string Table, int Line)> _rows = new List<(string, int)>();

	private readonly Dictionary<int, int> _entry = new Dictionary<int, int>();

	private readonly Dictionary<int, int> _exit = new Dictionary<int, int>();

	public static readonly int[] BulletColumns = new int[9] { 5, 6, 7, 9, 10, 11, 12, 20, 21 };

	public const int FxColumns = 3;

	public IReadOnlyCollection<int> EntryIds => _entry.Keys;

	public IReadOnlyCollection<int> ExitIds => _exit.Keys;

	public int TableRows => _rows.Count;

	private FxBloodTable(List<string> lines)
	{
		_lines = lines;
		string text = null;
		string text2 = null;
		for (int i = 0; i < _lines.Count; i++)
		{
			string text3 = _lines[i].Trim();
			if (text3.Length == 0)
			{
				continue;
			}
			if (text3.StartsWith("BLOODFX_TABLE_", StringComparison.Ordinal))
			{
				text = (text3.EndsWith("_START", StringComparison.Ordinal) ? text3 : null);
			}
			else if (text3.StartsWith("BLOODFX_ENTRY_INFO_START", StringComparison.Ordinal))
			{
				text2 = "entry";
			}
			else if (text3.StartsWith("BLOODFX_EXIT_INFO_START", StringComparison.Ordinal))
			{
				text2 = "exit";
			}
			else if (text3.StartsWith("BLOODFX_ENTRY_INFO_END", StringComparison.Ordinal) || text3.StartsWith("BLOODFX_EXIT_INFO_END", StringComparison.Ordinal))
			{
				text2 = null;
			}
			else
			{
				if (text3[0] == '#')
				{
					continue;
				}
				List<(int, int)> list = Tokens(_lines[i]);
				if (list.Count != 0)
				{
					string text4 = _lines[i].Substring(list[0].Item1, list[0].Item2);
					int result;
					if (text != null && char.IsLetter(text4[0]) && list.Count > 1)
					{
						_rows.Add((text, i));
					}
					else if (text2 != null && list.Count >= 12 && int.TryParse(text4, NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
					{
						((text2 == "entry") ? _entry : _exit).TryAdd(result, i);
					}
				}
			}
		}
	}

	public static FxBloodTable Parse(string text)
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
		return new FxBloodTable(list);
	}

	public static FxBloodTable Parse(byte[] bytes)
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

	public string RowPart(int row)
	{
		return Token(_rows[row].Line, 0);
	}

	public string RowTable(int row)
	{
		return _rows[row].Table;
	}

	public int Cell(int row, int col)
	{
		string text = Token(_rows[row].Line, col + 1);
		if (text == null || !int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return -1;
		}
		return result;
	}

	public int RowCells(int row)
	{
		return Tokens(_lines[_rows[row].Line]).Count - 1;
	}

	public void SetCell(int row, int col, int id)
	{
		string text = Token(_rows[row].Line, col + 1);
		if (text != null)
		{
			SetToken(_rows[row].Line, col + 1, id.ToString(CultureInfo.InvariantCulture).PadLeft(text.Length, '0'));
		}
	}

	public bool HasEntry(int id)
	{
		return _entry.ContainsKey(id);
	}

	public bool HasExit(int id)
	{
		return _exit.ContainsKey(id);
	}

	public string? Fx(bool exit, int id, int col)
	{
		if (!(exit ? _exit : _entry).TryGetValue(id, out var value))
		{
			return null;
		}
		int count = Tokens(_lines[value]).Count;
		string text = Token(value, count - 9 + col);
		if (text != null && !(text == "-"))
		{
			return text;
		}
		return null;
	}

	public void SetFx(bool exit, int id, int col, string? name)
	{
		if ((exit ? _exit : _entry).TryGetValue(id, out var value))
		{
			int count = Tokens(_lines[value]).Count;
			SetToken(value, count - 9 + col, string.IsNullOrEmpty(name) ? "-" : name);
		}
	}

	public List<int> Orphans()
	{
		HashSet<int> used = new HashSet<int>();
		for (int i = 0; i < _rows.Count; i++)
		{
			for (int j = 0; j < RowCells(i); j++)
			{
				int num = Cell(i, j);
				if (num > 0)
				{
					used.Add(num);
				}
			}
		}
		return (from x in _entry.Keys
			where !used.Contains(x) && _exit.ContainsKey(x)
			orderby x
			select x).ToList();
	}

	public void CopyRecord(bool exit, int src, int dst)
	{
		Dictionary<int, int> dictionary = (exit ? _exit : _entry);
		if (dictionary.TryGetValue(src, out var value) && dictionary.TryGetValue(dst, out var value2))
		{
			string text = _lines[value];
			List<(int, int)> list = Tokens(text);
			string text2 = Token(value2, 0);
			string text3;
			if (text.EndsWith("\r\n", StringComparison.Ordinal))
			{
				text3 = "\r\n";
			}
			else
			{
				text3 = (text.EndsWith("\n", StringComparison.Ordinal) ? "\n" : "");
			}
			string text4 = text.Substring(0, text.Length - text3.Length);
			string text5;
			if (_lines[value2].EndsWith("\r\n", StringComparison.Ordinal))
			{
				text5 = "\r\n";
			}
			else
			{
				text5 = (_lines[value2].EndsWith("\n", StringComparison.Ordinal) ? "\n" : "");
			}
			_lines[value2] = text4.Substring(0, list[0].Item1) + text2 + text4.Substring(list[0].Item1 + list[0].Item2) + text5;
		}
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
		if (index < 0 || index >= list.Count)
		{
			return null;
		}
		return _lines[line].Substring(list[index].Item1, list[index].Item2);
	}

	private void SetToken(int line, int index, string value)
	{
		string text = _lines[line];
		List<(int, int)> list = Tokens(text);
		if (index >= 0 && index < list.Count)
		{
			var (num, num2) = list[index];
			_lines[line] = text.Substring(0, num) + value + text.Substring(num + num2);
		}
	}
}
