using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.GunSounds;
using RageLib.Archives;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class OptCoreShadow
{
	public sealed class Ticket
	{
		internal string Kind = "";

		internal string Dir = "";

		internal readonly Stopwatch Mg = Stopwatch.StartNew();

		internal readonly List<(string Kind, string[] Paths)> Edits = new List<(string, string[])>();

		internal bool EditUnknown;

		internal WorldShadowRecord? Early;

		internal Task<(JsonElement? Plan, WorldShadowRecord? Early)>? Core;

		internal string CoreVersion = "";

		internal long CoreMs = -1L;

		internal readonly List<(string Path, byte[]? Bytes)> Ops = new List<(string, byte[])>();

		internal string Name = "";
	}

	private static readonly object Gate = new object();

	private static readonly List<Task> Running = new List<Task>();

	private static readonly SemaphoreSlim IndexGate = new SemaphoreSlim(1);

	private static string? _tripped;

	private static string? _rootOverride;

	private static string? _handle;

	private static string? _handleGame;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	[ThreadStatic]
	private static List<(string Kind, string[] Paths)>? _tap;

	internal static TimeSpan PlanWait { get; set; } = TimeSpan.FromSeconds(20.0);

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(10.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_opt_shadow");

	public static string? TrippedBy
	{
		get
		{
			lock (Gate)
			{
				return _tripped;
			}
		}
	}

	public static bool Off
	{
		get
		{
			if (OptCoreShadowSwitch.DisabledReason() == null)
			{
				return TrippedBy != null;
			}
			return true;
		}
	}

	internal static void TapEdit(string kind, IReadOnlyCollection<string> paths)
	{
		_tap?.Add((kind, paths.ToArray()));
	}

	public static Ticket? Begin(string kind)
	{
		try
		{
			if (Off)
			{
				return null;
			}
			return new Ticket
			{
				Kind = kind,
				Dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12))
			};
		}
		catch
		{
			return null;
		}
	}

	public static void RunEdit(Ticket? t, Action<XDocument>? edit, XDocument doc)
	{
		if (edit == null)
		{
			return;
		}
		if (t == null)
		{
			edit(doc);
			return;
		}
		List<(string, string[])> tap = _tap;
		_tap = t.Edits;
		try
		{
			edit(doc);
		}
		finally
		{
			_tap = tap;
		}
		if (t.Edits.Count == 0)
		{
			t.EditUnknown = true;
		}
	}

	public static void Plan(Ticket? t, IArchiveDirectory root, string contentName, byte[] contentRaw, bool touchMiami, byte[]? main, byte[]? tex, IReadOnlyList<KeyValuePair<string, byte[]>>? redux, IReadOnlyList<KeyValuePair<string, byte[]>>? my, MiamiOptPackService.Restore? restore)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			t.Name = t.Kind + ((main != null) ? " main" : "") + ((tex != null) ? " tex" : "") + ((redux != null && redux.Count > 0) ? $" redux={redux.Count}" : "") + ((my != null && my.Count > 0) ? $" my={my.Count}" : "") + ((t.Edits.Count > 0) ? (" edit=" + string.Join(",", t.Edits.Select(((string Kind, string[] Paths) e) => e.Kind))) : "") + (((object)restore == null) ? "" : $" restore(pack={((restore.Pack == null) ? "off" : "on")}, top={restore.Top.Count})");
			if (t.EditUnknown)
			{
				t.Early = Rec(t, "not_ported", "opt.edit_unknown", "правка content.xml не через ReduxOptService");
				return;
			}
			List<string> kinds = t.Edits.Select(((string Kind, string[] Paths) e) => e.Kind).Distinct().ToList();
			if (kinds.Count > 1)
			{
				t.Early = Rec(t, "not_ported", "opt.edit_mixed", "в одной правке и снятие, и возврат");
				return;
			}
			ShadowRpfSnapshot.Node snap = Snapshot(root, contentName, contentRaw, restore);
			string[] editPaths = t.Edits.SelectMany(((string Kind, string[] Paths) e) => e.Paths).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
			object obj;
			if (t.Kind == "redux")
			{
				obj = redux;
			}
			else
			{
				obj = ((t.Kind == "my") ? my : null);
			}
			List<KeyValuePair<string, byte[]>> packs = ((obj != null) ? ((IEnumerable<KeyValuePair<string, byte[]>>)obj).ToList() : null);
			List<KeyValuePair<string, byte[]>> top = (((object)restore != null) ? restore.Top.ToList() : null);
			byte[] restorePack = restore?.Pack;
			t.Core = Task.Run(async () =>
			{
				try
				{
					MgCoreLoadResult mgCoreLoadResult = _load();
					MgCore core = mgCoreLoadResult.Core;
					if (core == null)
					{
						WorldShadowRecord worldShadowRecord = Rec(t, "core_unavailable", CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason), mgCoreLoadResult.Message);
						Trip(worldShadowRecord.Key, mgCoreLoadResult.Message);
						return ((JsonElement? Plan, WorldShadowRecord? Early))(Plan: null, Early: worldShadowRecord);
					}
					t.CoreVersion = CoreReduxDll.BuildOf(core);
					Directory.CreateDirectory(t.Dir);
					Dictionary<string, object> dictionary = new Dictionary<string, object>
					{
						["rpf"] = ShadowRpfSnapshot.Write(Path.Combine(t.Dir, "snap", "update.rpf"), snap),
						["journal"] = Path.Combine(t.Dir, "journal"),
						["kind"] = t.Kind,
						["dry_run"] = true
					};
					string text = KeysDir();
					if (text != null)
					{
						dictionary["keys"] = text;
					}
					if (t.Kind == "set")
					{
						dictionary["main"] = ((main == null) ? null : Put(t.Dir, "main.rpf", main));
						dictionary["tex"] = ((tex == null) ? null : Put(t.Dir, "tex.rpf", tex));
					}
					else
					{
						string kind = t.Kind;
						if ((kind == "redux" || kind == "my") ? true : false)
						{
							int n = 0;
							dictionary["packs"] = ((IEnumerable<KeyValuePair<string, byte[]>>)(packs ?? new List<KeyValuePair<string, byte[]>>())).Select((Func<KeyValuePair<string, byte[]>, object>)((KeyValuePair<string, byte[]> p) => new Dictionary<string, object>
							{
								["name"] = p.Key,
								["file"] = Put(t.Dir, $"p{n++}.rpf", p.Value)
							})).ToArray();
						}
					}
					if (editPaths.Length != 0)
					{
						dictionary["edit"] = new Dictionary<string, object> { [kinds[0]] = editPaths };
					}
					if (top != null)
					{
						int n2 = 0;
						dictionary["restore"] = new Dictionary<string, object>
						{
							["pack"] = ((restorePack == null) ? null : Put(t.Dir, "restore.rpf", restorePack)),
							["top"] = ((IEnumerable<KeyValuePair<string, byte[]>>)top).Select((Func<KeyValuePair<string, byte[]>, object>)((KeyValuePair<string, byte[]> p) => new Dictionary<string, object>
							{
								["path"] = p.Key,
								["file"] = Put(t.Dir, $"top{n2++}.bin", p.Value)
							})).ToArray()
						};
					}
					using CancellationTokenSource cts = new CancellationTokenSource(PlanWait);
					Stopwatch sw = Stopwatch.StartNew();
					MgCoreResult mgCoreResult;
					try
					{
						mgCoreResult = await core.RunAsync("opt.set", dictionary, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (OperationCanceledException)
					{
						t.CoreMs = sw.ElapsedMilliseconds;
						return ((JsonElement? Plan, WorldShadowRecord? Early))(Plan: null, Early: Rec(t, "timeout", "opt.shadow_late", $"тень не успела за {PlanWait.TotalSeconds:0} с"));
					}
					t.CoreMs = sw.ElapsedMilliseconds;
					if (!mgCoreResult.Ok)
					{
						return ((JsonElement? Plan, WorldShadowRecord? Early))(Plan: null, Early: Rec(t, "core_refused", mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}", mgCoreResult.Error?.Message));
					}
					return ((JsonElement? Plan, WorldShadowRecord? Early))(Plan: mgCoreResult.Result.Clone(), Early: null);
				}
				catch (Exception ex3)
				{
					return ((JsonElement? Plan, WorldShadowRecord? Early))(Plan: null, Early: Rec(t, "error", "opt.exception", ex3.GetType().Name + ": " + ex3.Message));
				}
			});
		}
		catch (Exception ex)
		{
			t.Early = Rec(t, "error", "opt.exception", ex.GetType().Name + ": " + ex.Message);
		}
	}

	internal static ShadowRpfSnapshot.Node Snapshot(IArchiveDirectory root, string contentName, byte[] contentRaw, MiamiOptPackService.Restore? restore)
	{
		ShadowRpfSnapshot.Node node = new ShadowRpfSnapshot.Node();
		ShadowRpfSnapshot.ListInto(node, root);
		node.File(contentName, contentRaw);
		IArchiveDirectory[] directories = root.GetDirectories();
		string[] array = new string[3] { "miami_opt", "miami_opt_redux", "miami_opt_my" };
		foreach (string folder in array)
		{
			IArchiveDirectory archiveDirectory = directories.FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(folder, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory != null)
			{
				ShadowRpfSnapshot.ListInto(node.Dir(archiveDirectory.Name), archiveDirectory);
			}
		}
		if ((object)restore != null)
		{
			foreach (string item in restore.Top.Select((KeyValuePair<string, byte[]> p) => p.Key))
			{
				string[] parts = (from p in item.Split('/', '\\')
					where p.Length > 0
					select p).ToArray();
				if (parts.Length == 0)
				{
					continue;
				}
				IArchiveDirectory archiveDirectory2 = root;
				ShadowRpfSnapshot.Node node2 = node;
				array = parts[..^1];
				foreach (string part in array)
				{
					archiveDirectory2 = archiveDirectory2.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
					if (archiveDirectory2 == null)
					{
						break;
					}
					node2 = node2.Dir(archiveDirectory2.Name);
				}
				IArchiveFile archiveFile = archiveDirectory2?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
				if (archiveFile != null && node2.Child(archiveFile.Name) == null)
				{
					node2.Kids.Add(new ShadowRpfSnapshot.Node
					{
						Name = archiveFile.Name,
						Bytes = Array.Empty<byte>()
					});
				}
			}
		}
		return node;
	}

	public static void Note(Ticket? t, string path, byte[]? bytes)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			t.Ops.Add((path.Replace('\\', '/').Trim('/'), bytes));
		}
		catch
		{
		}
	}

	public static void After(Ticket? t, string? mgError)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			long mgMs = t.Mg.ElapsedMilliseconds;
			List<(string Path, byte[] Bytes)> ops = t.Ops.ToList();
			Track(Task.Run(async () =>
			{
				WorldShadowRecord rec = null;
				try
				{
					WorldShadowRecord worldShadowRecord = t.Early;
					JsonElement? jsonElement = null;
					if (worldShadowRecord == null && t.Core != null)
					{
						(jsonElement, worldShadowRecord) = await t.Core.ConfigureAwait(continueOnCapturedContext: false);
					}
					rec = worldShadowRecord ?? Rec(t, "", null, null);
					rec.MgMs = mgMs;
					if (mgError != null)
					{
						rec.MgError = mgError;
					}
					if (worldShadowRecord != null)
					{
						if (mgError != null && worldShadowRecord.Result == "core_refused")
						{
							rec.Result = "both_refused";
						}
					}
					else if (mgError != null)
					{
						rec.Result = "mg_failed";
					}
					else if (!jsonElement.HasValue)
					{
						rec.Result = "error";
						rec.Key = "opt.no_plan";
					}
					else
					{
						List<string> list = Compare(ops, jsonElement.Value, rec);
						rec.Result = ((list.Count == 0) ? "equal" : "diff");
						if (list.Count > 0)
						{
							rec.Detail = string.Join("; ", list.Take(12)) + ((list.Count > 12) ? $"; и ещё {list.Count - 12}" : "");
						}
					}
				}
				catch (Exception ex)
				{
					if (rec == null)
					{
						rec = Rec(t, "", null, null);
					}
					rec.Result = "error";
					rec.Key = "opt.exception";
					rec.Detail = ex.GetType().Name + ": " + ex.Message;
				}
				finally
				{
					TryDelete(t.Dir);
					if (rec != null)
					{
						Write(rec);
					}
				}
			}));
		}
		catch
		{
		}
	}

	private static WorldShadowRecord Rec(Ticket t, string result, string? key, string? detail)
	{
		return new WorldShadowRecord
		{
			Area = "opt",
			Op = "opt.set",
			Name = t.Name,
			Result = result,
			Key = key,
			Detail = detail,
			CoreMs = t.CoreMs,
			CoreVersion = t.CoreVersion
		};
	}

	internal static List<string> Compare(List<(string Path, byte[]? Bytes)> mg, JsonElement result, WorldShadowRecord rec)
	{
		List<string> list = new List<string>();
		Dictionary<string, (string, byte[])> dictionary = new Dictionary<string, (string, byte[])>(StringComparer.OrdinalIgnoreCase);
		foreach (var item3 in mg)
		{
			string item = item3.Path;
			byte[] item2 = item3.Bytes;
			dictionary[item] = (item, item2);
		}
		Dictionary<string, (string, string, string)> dictionary2 = new Dictionary<string, (string, string, string)>(StringComparer.OrdinalIgnoreCase);
		if (!result.TryGetProperty("plan", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			list.Add("в ответе ядра нет plan");
			return list;
		}
		foreach (JsonElement item4 in value.EnumerateArray())
		{
			string text = item4.GetProperty("op").GetString();
			string text2 = (item4.GetProperty("path").GetString() ?? "").Replace('\\', '/').Trim('/');
			switch (text)
			{
			case "put":
			{
				dictionary2[text2] = (text2, item4.TryGetProperty("sha256", out var value3) ? value3.GetString() : null, (item4.TryGetProperty("text", out var value4) && value4.ValueKind == JsonValueKind.String) ? value4.GetString() : null);
				break;
			}
			case "delete":
				dictionary2[text2] = (text2, null, null);
				break;
			case "rename":
			{
				string text3 = item4.GetProperty("new_name").GetString() ?? "";
				string text4 = (text2.Contains('/') ? text2.Substring(0, text2.LastIndexOf('/') + 1) : "");
				(string, string, string) tuple = (dictionary2.TryGetValue(text2, out var value2) ? value2 : (text2, null, null));
				dictionary2[text2] = (text2, null, null);
				dictionary2[text4 + text3] = (text4 + text3, tuple.Item2 ?? "renamed", null);
				break;
			}
			}
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (string item5 in dictionary.Keys.Union(dictionary2.Keys, StringComparer.OrdinalIgnoreCase).OrderBy((string p) => p, StringComparer.OrdinalIgnoreCase))
		{
			bool flag = dictionary.TryGetValue(item5, out var value5);
			bool flag2 = dictionary2.TryGetValue(item5, out var value6);
			bool flag3 = flag && value5.Item2 != null;
			bool flag4 = flag2 && value6.Item2 != null;
			if (flag3)
			{
				num++;
			}
			else if (flag)
			{
				num2++;
			}
			if (!flag)
			{
				list.Add(item5 + ": C# не трогал, ядро " + (flag4 ? "пишет" : "снимает"));
			}
			else if (!flag2)
			{
				list.Add(item5 + ": ядро не трогает, C# " + (flag3 ? "пишет" : "снимает"));
			}
			else if (flag3 != flag4)
			{
				list.Add($"{item5}: C# {(flag3 ? "пишет" : "снимает")}, ядро {(flag4 ? "пишет" : "снимает")}");
			}
			else
			{
				if (!flag3)
				{
					continue;
				}
				string text5 = value5.Item1.Split('/')[^1];
				string text6 = value6.Item1.Split('/')[^1];
				if (!string.Equals(text5, text6, StringComparison.Ordinal))
				{
					list.Add($"{item5}: имя C# «{text5}», ядро «{text6}»");
				}
				if (item5.EndsWith("content.xml", StringComparison.OrdinalIgnoreCase) && value6.Item3 != null)
				{
					string text7 = XmlSame(Decode(value5.Item2), value6.Item3);
					if (text7 != null)
					{
						list.Add("content.xml: " + text7);
					}
					else
					{
						num3++;
					}
				}
				else if (!string.Equals(Sha(value5.Item2), value6.Item2, StringComparison.OrdinalIgnoreCase))
				{
					list.Add($"{item5}: sha256 C# {Cut(Sha(value5.Item2))}, ядро {Cut(value6.Item2)}");
				}
				else
				{
					num3++;
				}
			}
		}
		rec.Mg = $"пишет {num}, снимает {num2}";
		rec.Core = $"план {value.GetArrayLength()}";
		rec.Note = $"путей {dictionary.Count}, совпало {num3}";
		return list;
	}

	private static string Decode(byte[] b)
	{
		string text = Encoding.UTF8.GetString(b);
		if (text.Length <= 0 || text[0] != '\ufeff')
		{
			return text;
		}
		string text2 = text;
		return text2.Substring(1, text2.Length - 1);
	}

	internal static string? XmlSame(string a, string b)
	{
		List<string> list;
		try
		{
			list = Canon(XDocument.Parse(a));
		}
		catch (Exception ex)
		{
			return "C# не разобрать: " + ex.Message;
		}
		List<string> list2;
		try
		{
			list2 = Canon(XDocument.Parse(b));
		}
		catch (Exception ex2)
		{
			return "ядро не разобрать: " + ex2.Message;
		}
		int num = Math.Min(list.Count, list2.Count);
		for (int i = 0; i < num; i++)
		{
			if (list[i] != list2[i])
			{
				return $"узел {i}: C# {Short(list[i])}, ядро {Short(list2[i])}";
			}
		}
		if (list.Count != list2.Count)
		{
			return $"узлов C# {list.Count}, ядро {list2.Count}";
		}
		return null;
	}

	private static List<string> Canon(XDocument d)
	{
		List<string> list = new List<string>();
		if (d.Root != null)
		{
			Walk(d.Root, "");
		}
		return list;
		void Walk(XNode node, string at)
		{
			if (!(node is XElement xElement))
			{
				if (!(node is XText xText))
				{
					if (node is XComment xComment)
					{
						list.Add(at + "#comment " + Regex.Replace(Regex.Replace(xComment.Value, ">\\s+<", "><"), "\\s+", " ").Trim());
					}
				}
				else if (!string.IsNullOrWhiteSpace(xText.Value))
				{
					list.Add(at + "#text " + xText.Value.Trim());
				}
				return;
			}
			string text = at + "/" + xElement.Name.LocalName;
			list.Add(string.Concat(text, string.Concat(from x in xElement.Attributes()
				orderby x.Name.ToString()
				select $" {x.Name}=\"{x.Value}\"")));
			foreach (XNode item in xElement.Nodes())
			{
				Walk(item, text);
			}
		}
	}

	private static string Short(string s)
	{
		if (s.Length <= 140)
		{
			return s;
		}
		return s.Substring(0, 140) + "…";
	}

	public static void RestorePack(string gtaRoot, string updateRpf, IReadOnlyList<string> names, IReadOnlyList<string> top, byte[]? mgPack, IReadOnlyDictionary<string, byte[]> mgTop, IReadOnlyCollection<string> mgBackup, long mgMs)
	{
		try
		{
			if (Off)
			{
				return;
			}
			List<string> nameList = names.ToList();
			List<string> topList = top.ToList();
			string packSha = ((mgPack == null) ? null : Sha(mgPack));
			Dictionary<string, string> topSha = mgTop.ToDictionary((KeyValuePair<string, byte[]> p) => p.Key, (KeyValuePair<string, byte[]> p) => Sha(p.Value), StringComparer.OrdinalIgnoreCase);
			HashSet<string> backup = new HashSet<string>(mgBackup.Select((string p) => p.Replace('\\', '/')), StringComparer.OrdinalIgnoreCase);
			string name = $"names={nameList.Count} top={topList.Count}";
			Track(Task.Run(async () =>
			{
				WorldShadowRecord rec = new WorldShadowRecord
				{
					Area = "opt",
					Op = "opt.restore_pack",
					Name = name,
					MgMs = mgMs
				};
				string dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
				try
				{
					MgCoreLoadResult mgCoreLoadResult = _load();
					MgCore core = mgCoreLoadResult.Core;
					if (core == null)
					{
						rec.Result = "core_unavailable";
						rec.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
						rec.Detail = mgCoreLoadResult.Message;
						Trip(rec.Key, mgCoreLoadResult.Message);
					}
					else
					{
						rec.CoreVersion = CoreReduxDll.BuildOf(core);
						using CancellationTokenSource cts = new CancellationTokenSource(Timeout);
						Stopwatch sw = Stopwatch.StartNew();
						(string, (string, string)?) tuple = await Handle(core, gtaRoot, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
						(string, string)? item = tuple.Item2;
						if (item.HasValue)
						{
							rec.CoreMs = sw.ElapsedMilliseconds;
							rec.Result = "core_refused";
							rec.Key = tuple.Item2.Value.Item1;
							rec.Detail = tuple.Item2.Value.Item2;
							return;
						}
						long openMs = sw.ElapsedMilliseconds;
						Directory.CreateDirectory(dir);
						Dictionary<string, object> dictionary = new Dictionary<string, object>
						{
							["handle"] = tuple.Item1,
							["names"] = nameList.ToArray(),
							["top"] = topList.ToArray(),
							["out_dir"] = Path.Combine(dir, "out"),
							["rpf"] = updateRpf,
							["backup_dir"] = Path.Combine(dir, "backup"),
							["dry_run"] = true
						};
						string text = KeysDir();
						if (text != null)
						{
							dictionary["keys"] = text;
						}
						MgCoreResult mgCoreResult;
						try
						{
							mgCoreResult = await core.RunAsync("opt.restore_pack", dictionary, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (OperationCanceledException)
						{
							rec.CoreMs = sw.ElapsedMilliseconds;
							rec.Result = "timeout";
							rec.Key = "opt.timeout";
							return;
						}
						rec.CoreMs = sw.ElapsedMilliseconds;
						if (!mgCoreResult.Ok)
						{
							rec.Result = "core_refused";
							rec.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
							rec.Detail = mgCoreResult.Error?.Message;
							return;
						}
						List<string> list = new List<string>();
						JsonElement result = mgCoreResult.Result;
						JsonElement? jsonElement = ((result.TryGetProperty("pack", out var value) && value.ValueKind == JsonValueKind.Object) ? new JsonElement?(value) : ((JsonElement?)null));
						string text2 = jsonElement?.GetProperty("sha256").GetString();
						if (packSha == null != (text2 == null))
						{
							list.Add("пак: C# " + ((packSha == null) ? "нет" : "есть") + ", ядро " + ((text2 == null) ? "нет" : "есть"));
						}
						else if (packSha != null && !string.Equals(packSha, text2, StringComparison.OrdinalIgnoreCase))
						{
							list.Add($"пак sha256 C# {Cut(packSha)}, ядро {Cut(text2)} (файлов ядра {jsonElement?.GetProperty("files").GetInt32()})");
						}
						Dictionary<string, (string, bool)> dictionary2 = new Dictionary<string, (string, bool)>(StringComparer.OrdinalIgnoreCase);
						if (result.TryGetProperty("top", out var value2) && value2.ValueKind == JsonValueKind.Array)
						{
							foreach (JsonElement item2 in value2.EnumerateArray())
							{
								dictionary2[item2.GetProperty("path").GetString()] = (item2.GetProperty("sha256").GetString(), item2.GetProperty("backup").GetBoolean());
							}
						}
						foreach (string item3 in topSha.Keys.Union(dictionary2.Keys, StringComparer.OrdinalIgnoreCase))
						{
							bool flag = topSha.TryGetValue(item3, out var value3);
							bool flag2 = dictionary2.TryGetValue(item3, out var value4);
							if (!flag || !flag2)
							{
								list.Add("корень " + item3 + ": " + (flag ? "только C#" : "только ядро"));
							}
							else
							{
								if (!string.Equals(value3, value4.Item1, StringComparison.OrdinalIgnoreCase))
								{
									list.Add($"корень {item3}: sha256 C# {Cut(value3)}, ядро {Cut(value4.Item1)}");
								}
								if (backup.Contains(item3) != value4.Item2)
								{
									list.Add($"бэкап {item3}: C# {(backup.Contains(item3) ? "да" : "нет")}, ядро {(value4.Item2 ? "да" : "нет")}");
								}
							}
						}
						int value5 = ((result.TryGetProperty("missing", out var value6) && value6.ValueKind == JsonValueKind.Array) ? value6.GetArrayLength() : 0);
						rec.Mg = $"пак {((packSha == null) ? "-" : Cut(packSha))}, корень {topSha.Count}, бэкап {backup.Count}";
						rec.Core = $"пак {((text2 == null) ? "-" : Cut(text2))} ({jsonElement?.GetProperty("files").GetInt32() ?? 0} файлов), корень {dictionary2.Count}, без ванили {value5}";
						rec.Note = $"индекс {openMs} мс";
						rec.Result = ((list.Count == 0) ? "equal" : "diff");
						if (list.Count > 0)
						{
							rec.Detail = string.Join("; ", list.Take(12));
						}
					}
				}
				catch (Exception ex2)
				{
					rec.Result = "error";
					rec.Key = "opt.exception";
					rec.Detail = ex2.GetType().Name + ": " + ex2.Message;
				}
				finally
				{
					TryDelete(dir);
					Write(rec);
				}
			}));
		}
		catch
		{
		}
	}

	private static async Task<(string? Handle, (string Key, string? Detail)? Error)> Handle(MgCore core, string gtaRoot, CancellationToken ct)
	{
		await IndexGate.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			if (_handle != null && string.Equals(_handleGame, gtaRoot, StringComparison.OrdinalIgnoreCase))
			{
				return (Handle: _handle, Error: null);
			}
			string text = Path.Combine(Root, "index-cache");
			Directory.CreateDirectory(text);
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["game"] = gtaRoot,
				["cache"] = text,
				["textures"] = false
			};
			string text2 = KeysDir();
			if (text2 != null)
			{
				dictionary["keys"] = text2;
			}
			MgCoreResult mgCoreResult = await core.RunAsync("index.open", dictionary, null, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (!mgCoreResult.Ok)
			{
				return (Handle: null, Error: (mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}", mgCoreResult.Error?.Message));
			}
			_handle = mgCoreResult.Result.GetProperty("handle").GetString();
			_handleGame = gtaRoot;
			return (Handle: _handle, Error: null);
		}
		finally
		{
			IndexGate.Release();
		}
	}

	private static string? KeysDir()
	{
		try
		{
			return GunSoundKeys.FindKeysDir();
		}
		catch
		{
			return null;
		}
	}

	private static string Put(string dir, string name, byte[] bytes)
	{
		string text = Path.Combine(dir, name);
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		File.WriteAllBytes(text, bytes);
		return text;
	}

	private static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	private static string Cut(string s)
	{
		if (s.Length <= 12)
		{
			return s;
		}
		return s.Substring(0, 12);
	}

	private static void TryDelete(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch
		{
		}
	}

	private static void Track(Task task)
	{
		lock (Gate)
		{
			Running.Add(task);
		}
		task.ContinueWith((Task _) =>
		{
			lock (Gate)
			{
				Running.Remove(task);
			}
		}, TaskScheduler.Default);
	}

	public static Task DrainAsync()
	{
		lock (Gate)
		{
			return Task.WhenAll(Running.ToArray());
		}
	}

	private static void Trip(string key, string? detail)
	{
		bool flag;
		lock (Gate)
		{
			flag = _tripped == null;
			if (flag)
			{
				_tripped = key;
			}
		}
		if (flag)
		{
			try
			{
				Console.WriteLine("[MgCore] opt: тень паков оптимизации выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Write(WorldShadowRecord rec)
	{
		CoreShadowJournal.Opt.Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		lock (Gate)
		{
			_tripped = null;
		}
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		_handle = null;
		_handleGame = null;
		PlanWait = TimeSpan.FromSeconds(20.0);
		Timeout = TimeSpan.FromMinutes(10.0);
	}
}
