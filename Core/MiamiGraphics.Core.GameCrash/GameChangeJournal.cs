using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.GameCrash;

public static class GameChangeJournal
{
	private sealed record Line(DateTime T, string Cmd, string Area, string? Name);

	private const long TrimAtBytes = 262144L;

	private const int KeepLines = 600;

	private static readonly object Gate = new object();

	private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

	public static string DefaultPath => Path.Combine(AppIdentity.DataRoot, "state", "game_changes.jsonl");

	public static void Record(string command, string? name = null, DateTime? atUtc = null, string? path = null)
	{
		try
		{
			string text = GameChangeAreas.Of(command);
			if (text.Length == 0)
			{
				return;
			}
			string text2 = (string.IsNullOrWhiteSpace(name) ? null : name.Trim());
			if (text2 != null && text2.Length > 80)
			{
				text2 = text2.Substring(0, 80);
			}
			string text3 = JsonSerializer.Serialize(new Line(atUtc ?? DateTime.UtcNow, command, text, text2));
			string text4 = path ?? DefaultPath;
			lock (Gate)
			{
				Directory.CreateDirectory(Path.GetDirectoryName(text4));
				File.AppendAllText(text4, text3 + "\n", Utf8NoBom);
				if (new FileInfo(text4).Length > 262144)
				{
					string[] array = File.ReadAllLines(text4, Utf8NoBom);
					AtomicFile.WriteAllText(text4, string.Join("\n", array.Skip(Math.Max(0, array.Length - 600))) + "\n");
				}
			}
		}
		catch
		{
		}
	}

	public static string? LabelFromPayload(JsonElement? payload)
	{
		try
		{
			if (!payload.HasValue)
			{
				goto IL_001b;
			}
			JsonElement valueOrDefault = payload.GetValueOrDefault();
			if (valueOrDefault.ValueKind != JsonValueKind.Object)
			{
				goto IL_001b;
			}
			string[] array = new string[5] { "name", "title", "reduxName", "displayName", "itemName" };
			foreach (string propertyName in array)
			{
				if (!valueOrDefault.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.String)
				{
					continue;
				}
				string text = value.GetString();
				if (text != null)
				{
					int length = text.Length;
					if (length > 0 && length <= 80)
					{
						return text;
					}
				}
			}
			goto end_IL_0000;
			IL_001b:
			return null;
			end_IL_0000:;
		}
		catch
		{
		}
		return null;
	}

	public static List<GameChange> Read(DateTime sinceUtc, string? path = null)
	{
		List<GameChange> list = new List<GameChange>();
		string path2 = path ?? DefaultPath;
		string[] array;
		try
		{
			if (!File.Exists(path2))
			{
				return list;
			}
			lock (Gate)
			{
				array = File.ReadAllLines(path2, Utf8NoBom);
			}
		}
		catch
		{
			return list;
		}
		string[] array2 = array;
		foreach (string text in array2)
		{
			if (string.IsNullOrWhiteSpace(text))
			{
				continue;
			}
			try
			{
				Line line = JsonSerializer.Deserialize<Line>(text);
				if (!(line == null) && !(line.T < sinceUtc) && !string.IsNullOrEmpty(line.Cmd))
				{
					DateTime atUtc = DateTime.SpecifyKind(line.T, DateTimeKind.Utc);
					list.Add(new GameChange(atUtc, "mg-change", string.IsNullOrEmpty(line.Area) ? GameChangeAreas.Of(line.Cmd) : line.Area, line.Name ?? "", line.Cmd, GameChangeAreas.IsRemoval(line.Cmd)));
				}
			}
			catch
			{
			}
		}
		return list.OrderBy((GameChange c) => c.AtUtc).ToList();
	}

	public static List<GameChange> Coalesce(IEnumerable<GameChange> changes, TimeSpan? gap = null)
	{
		TimeSpan timeSpan = gap ?? TimeSpan.FromMinutes(15.0);
		List<GameChange> list = new List<GameChange>();
		foreach (GameChange item in changes.OrderBy((GameChange c) => c.AtUtc))
		{
			object obj;
			if (list.Count <= 0)
			{
				obj = null;
			}
			else
			{
				obj = list[list.Count - 1];
			}
			GameChange gameChange = (GameChange)obj;
			if (gameChange != null && gameChange.Kind == item.Kind && gameChange.Area == item.Area && gameChange.Removal == item.Removal && item.AtUtc - gameChange.AtUtc <= timeSpan)
			{
				list[list.Count - 1] = item with
				{
					Name = (string.IsNullOrEmpty(item.Name) ? gameChange.Name : item.Name)
				};
			}
			else
			{
				list.Add(item);
			}
		}
		return list;
	}
}
