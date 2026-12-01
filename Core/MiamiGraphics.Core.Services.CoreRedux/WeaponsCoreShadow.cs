using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.GunSounds;
using SharpGLTF.Schema2;
using SharpGLTF.Validation;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class WeaponsCoreShadow
{
	public sealed class Ticket
	{
		internal string Op = "";

		internal string Name = "";

		internal string Dir = "";

		internal string Out = "";

		internal long Bytes;

		internal Task<Outcome> Core;

		internal string? PrevSha;

		internal bool HadPrev;

		internal string? OutDir;

		internal bool Released;
	}

	internal sealed class Outcome
	{
		public string? Result;

		public string? Key;

		public string? Detail;

		public long Ms = -1L;

		public JsonElement Json;

		public string Version = "";

		public MgCore? Core;
	}

	private delegate Task<MgCoreResult> CoreCall(MgCore core, string keys, CancellationToken ct);

	internal sealed class GunpackSnapshot
	{
		public string WeaponsRpf = "";

		public string Counts = "";

		public string Unrecognized = "";

		public List<string> Categories = new List<string>();

		public Dictionary<string, string> Zips = new Dictionary<string, string>(StringComparer.Ordinal);

		public int Previews;

		public List<string> BrokenGlb = new List<string>();

		public List<string> InvalidGlb = new List<string>();

		public int Compact;

		public int Files;

		public static GunpackSnapshot OfMg(GunpackInfo info, string dir)
		{
			GunpackSnapshot gunpackSnapshot = new GunpackSnapshot();
			string path = Path.Combine(dir, info.WeaponsRpfName);
			gunpackSnapshot.WeaponsRpf = $"{info.WeaponsRpfName}|{info.WeaponsRpfSize}|{(File.Exists(path) ? FileSha(path) : "-")}";
			gunpackSnapshot.Counts = $"{info.TotalFiles}|{info.AttachmentFilesSkipped}";
			gunpackSnapshot.Files = info.TotalFiles;
			gunpackSnapshot.Unrecognized = string.Join(",", info.UnrecognizedFiles);
			foreach (GunCategory category in info.Categories)
			{
				gunpackSnapshot.Categories.Add($"{category.BaseName}|{category.WeaponPrefix}|{category.DisplayName}|{category.ZipFileName}|{string.Join(",", category.Files)}");
				string text = Path.Combine(dir, "guns", category.ZipFileName);
				if (File.Exists(text))
				{
					gunpackSnapshot.Zips[category.ZipFileName] = ZipDigest(text);
				}
				if (!string.IsNullOrEmpty(category.GltfZipFileName))
				{
					gunpackSnapshot.Previews++;
				}
			}
			return gunpackSnapshot;
		}

		public static GunpackSnapshot OfCore(JsonElement r, string dir)
		{
			GunpackSnapshot gunpackSnapshot = new GunpackSnapshot();
			JsonElement property = r.GetProperty("info");
			string value = Str(property, "WeaponsRpfName");
			string value2 = (r.TryGetProperty("weapons_rpf_sha256", out var value3) ? (value3.GetString() ?? "").ToLowerInvariant() : "-");
			gunpackSnapshot.WeaponsRpf = $"{value}|{Num(property, "WeaponsRpfSize")}|{value2}";
			gunpackSnapshot.Counts = $"{Num(property, "TotalFiles")}|{Num(property, "AttachmentFilesSkipped")}";
			gunpackSnapshot.Files = (int)Num(property, "TotalFiles");
			gunpackSnapshot.Unrecognized = string.Join(",", Arr(property, "UnrecognizedFiles"));
			if (property.TryGetProperty("Categories", out var value4) && value4.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item2 in value4.EnumerateArray())
				{
					string text = Str(item2, "ZipFileName");
					gunpackSnapshot.Categories.Add($"{Str(item2, "BaseName")}|{Str(item2, "WeaponPrefix")}|{Str(item2, "DisplayName")}|{text}|{string.Join(",", Arr(item2, "Files"))}");
					string text2 = Path.Combine(dir, "guns", text);
					if (File.Exists(text2))
					{
						gunpackSnapshot.Zips[text] = ZipDigest(text2);
					}
				}
			}
			if (r.TryGetProperty("previews", out var value5) && value5.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item3 in value5.EnumerateArray())
				{
					if (item3.TryGetProperty("error", out var _))
					{
						continue;
					}
					string text3 = Str(item3, "glb");
					string text4 = (Path.IsPathRooted(text3) ? text3 : Path.Combine(dir, text3));
					try
					{
						ModelRoot.Load(text4);
						gunpackSnapshot.Previews++;
					}
					catch (Exception ex)
					{
						string item = Path.GetFileName(text3) + " (" + ex.GetType().Name + ": " + Clip(ex.Message) + ")";
						(bool, string) tuple = CompactGlb.Check(text4);
						if (tuple.Item1)
						{
							if (tuple.Item2 == null)
							{
								gunpackSnapshot.Previews++;
								gunpackSnapshot.Compact++;
							}
							else
							{
								gunpackSnapshot.BrokenGlb.Add(Path.GetFileName(text3) + " (" + tuple.Item2 + ")");
							}
							continue;
						}
						try
						{
							if (ModelRoot.Load(text4, new ReadSettings
							{
								Validation = ValidationMode.Skip
							}).LogicalMeshes.Count == 0)
							{
								throw new InvalidDataException("нет сеток");
							}
							gunpackSnapshot.Previews++;
							gunpackSnapshot.InvalidGlb.Add(item);
						}
						catch
						{
							gunpackSnapshot.BrokenGlb.Add(item);
						}
					}
				}
			}
			return gunpackSnapshot;
			static List<string> Arr(JsonElement e, string n)
			{
				if (!e.TryGetProperty(n, out var value7) || value7.ValueKind != JsonValueKind.Array)
				{
					return new List<string>();
				}
				return (from x in value7.EnumerateArray()
					select x.GetString() ?? "").ToList();
			}
			static long Num(JsonElement e, string n)
			{
				if (!e.TryGetProperty(n, out var value7) || value7.ValueKind != JsonValueKind.Number)
				{
					return 0L;
				}
				return value7.GetInt64();
			}
			static string Str(JsonElement e, string n)
			{
				if (!e.TryGetProperty(n, out var value7) || value7.ValueKind != JsonValueKind.String)
				{
					return "";
				}
				return value7.GetString() ?? "";
			}
		}

		private static string ZipDigest(string zip)
		{
			using ZipArchive zipArchive = ZipFile.OpenRead(zip);
			return string.Join(";", zipArchive.Entries.Select((ZipArchiveEntry e) =>
			{
				using Stream source = e.Open();
				return e.FullName + ":" + Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant().Substring(0, 16);
			}));
		}
	}

	internal static class CompactGlb
	{
		public static (bool Compact, string? Error) Check(string path)
		{
			try
			{
				byte[] array = File.ReadAllBytes(path);
				if (array.Length < 20 || BitConverter.ToUInt32(array, 0) != 1179937895 || BitConverter.ToUInt32(array, 4) != 2)
				{
					return (Compact: false, Error: null);
				}
				if (BitConverter.ToUInt32(array, 8) != array.Length)
				{
					return (Compact: true, Error: "длина в шапке не равна файлу");
				}
				int num = BitConverter.ToInt32(array, 12);
				if (BitConverter.ToUInt32(array, 16) != 1313821514 || 20 + num > array.Length)
				{
					return (Compact: true, Error: "нет чанка JSON");
				}
				using JsonDocument jsonDocument = JsonDocument.Parse(array.AsMemory(20, num));
				JsonElement rootElement = jsonDocument.RootElement;
				if (!rootElement.TryGetProperty("extensionsRequired", out var value) || !value.EnumerateArray().Any((JsonElement e) => e.GetString() == "EXT_meshopt_compression"))
				{
					return (Compact: false, Error: null);
				}
				long num2 = 0L;
				int num3 = 20 + num;
				if (num3 + 8 <= array.Length && BitConverter.ToUInt32(array, num3 + 4) == 5130562)
				{
					num2 = BitConverter.ToUInt32(array, num3);
				}
				if (num3 + 8 + num2 > array.Length)
				{
					return (Compact: true, Error: "чанк BIN за концом файла");
				}
				List<long> list = (from x in rootElement.GetProperty("buffers").EnumerateArray()
					select x.GetProperty("byteLength").GetInt64()).ToList();
				if (list.Count == 0 || list[0] > num2)
				{
					return (Compact: true, Error: $"буфер 0 ({((list.Count > 0) ? list[0] : 0)}) больше BIN ({num2})");
				}
				int num4 = 0;
				foreach (JsonElement item in rootElement.GetProperty("bufferViews").EnumerateArray())
				{
					int @int = item.GetProperty("buffer").GetInt32();
					long num5 = (item.TryGetProperty("byteOffset", out var value2) ? value2.GetInt64() : 0);
					long int2 = item.GetProperty("byteLength").GetInt64();
					if (@int < 0 || @int >= list.Count || num5 + int2 > list[@int])
					{
						return (Compact: true, Error: $"вид {num4} за пределами буфера {@int}");
					}
					if (item.TryGetProperty("extensions", out var value3) && value3.TryGetProperty("EXT_meshopt_compression", out var value4))
					{
						int int3 = value4.GetProperty("buffer").GetInt32();
						long num6 = (value4.TryGetProperty("byteOffset", out var value5) ? value5.GetInt64() : 0);
						if (int3 < 0 || int3 >= list.Count || num6 + value4.GetProperty("byteLength").GetInt64() > list[int3])
						{
							return (Compact: true, Error: $"сжатые данные вида {num4} за пределами буфера {int3}");
						}
					}
					num4++;
				}
				if (!rootElement.TryGetProperty("meshes", out var value6) || value6.GetArrayLength() == 0)
				{
					return (Compact: true, Error: "нет сеток");
				}
				int num7 = num4;
				foreach (JsonElement item2 in rootElement.GetProperty("accessors").EnumerateArray())
				{
					if (item2.TryGetProperty("bufferView", out var value7) && (value7.GetInt32() < 0 || value7.GetInt32() >= num7))
					{
						return (Compact: true, Error: "аксессор ссылается на несуществующий вид");
					}
				}
				return (Compact: true, Error: null);
			}
			catch (Exception ex)
			{
				return (Compact: true, Error: ex.GetType().Name + ": " + ex.Message);
			}
		}
	}

	internal const int MaxPending = 3;

	public const string WeaponRpfName = "miami_weapon.rpf";

	public const string SelectedRpfName = "miami_guns_selected.rpf";

	private static readonly object Gate = new object();

	private static string? _tripped;

	private static readonly List<Task> Running = new List<Task>();

	private static int _pending;

	private static string? _rootOverride;

	private static string? _keysOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60.0);

	internal static long MaxInput { get; set; } = 268435456L;

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_weapons_shadow");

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

	public static string? OffReason()
	{
		object obj = WeaponsCoreShadowSwitch.DisabledReason();
		if (obj == null)
		{
			if (TrippedBy != null)
			{
				return "weapons.tripped";
			}
			obj = null;
		}
		return (string?)obj;
	}

	public static Ticket? StartMutate(byte[] source, IEnumerable<string> remove, IReadOnlyDictionary<string, byte[]> add, IReadOnlyDictionary<string, byte[]>? stubs, bool addMissing)
	{
		long bytes = source.LongLength + add.Values.Sum((Func<byte[], long>)((byte[] v) => v?.Length ?? 0));
		return Start("weapons.mutate", "miami_weapon.rpf", bytes, (Ticket t) =>
		{
			string src = Path.Combine(t.Dir, "in", "miami_weapon.rpf");
			Directory.CreateDirectory(Path.GetDirectoryName(src));
			File.WriteAllBytes(src, source);
			List<(string Name, string File)> addList = WriteFiles(t.Dir, "add", add);
			string stubsDir = null;
			if (stubs != null && stubs.Count > 0)
			{
				stubsDir = Path.Combine(t.Dir, "stubs");
				Directory.CreateDirectory(stubsDir);
				foreach (KeyValuePair<string, byte[]> stub in stubs)
				{
					var (text2, array2) = stub;
					if (text2 == null)
					{
						text2 = "";
					}
					string fileName = Path.GetFileName(text2);
					if (fileName.Length != 0 && array2 != null && array2.Length > 0 && fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
					{
						File.WriteAllBytes(Path.Combine(stubsDir, fileName), array2);
					}
				}
			}
			t.Out = Path.Combine(t.Dir, "out", "miami_weapon.rpf");
			Directory.CreateDirectory(Path.GetDirectoryName(t.Out));
			List<string> removeList = remove.ToList();
			return (MgCore core, string keys, CancellationToken ct) => core.WeaponsMutate(src, t.Out, keys, removeList, addList, stubsDir, addMissing, ct);
		});
	}

	public static Ticket? StartSelected(IReadOnlyDictionary<string, byte[]> guns, string overlayDir, string templatePath, bool addStubs)
	{
		long bytes = guns.Values.Sum((Func<byte[], long>)((byte[] v) => v?.Length ?? 0));
		return Start("weapons.selected", "miami_guns_selected.rpf", bytes, (Ticket t) =>
		{
			string tpl = Path.Combine(t.Dir, "tpl", Path.GetFileName(templatePath));
			Directory.CreateDirectory(Path.GetDirectoryName(tpl));
			File.Copy(templatePath, tpl, overwrite: true);
			List<(string Name, string File)> list = WriteFiles(t.Dir, "guns", guns);
			t.Out = Path.Combine(t.Dir, "out", "miami_guns_selected.rpf");
			Directory.CreateDirectory(Path.GetDirectoryName(t.Out));
			return (MgCore core, string keys, CancellationToken ct) => core.WeaponsSelected(tpl, t.Out, keys, list, overlayDir, addStubs, ct);
		});
	}

	public static Ticket? StartDlcRebuild(string templatePath, string targetPath, IReadOnlyList<(string Name, byte[]? Bytes)> children)
	{
		List<(string Name, byte[] Bytes)> payload = children.Where(((string Name, byte[] Bytes) c) =>
		{
			byte[] item = c.Bytes;
			return item != null && item.Length > 0 && !string.IsNullOrWhiteSpace(c.Name);
		}).ToList();
		long bytes = (File.Exists(targetPath) ? new FileInfo(targetPath).Length : 0) + ((IEnumerable<(string, byte[])>)payload).Sum((Func<(string, byte[]), long>)(((string Name, byte[] Bytes) c) => c.Bytes.Length));
		return Start("weapons.dlc_rebuild", Path.GetFileName(targetPath), bytes, (Ticket t) =>
		{
			string tpl = Path.Combine(t.Dir, "tpl", Path.GetFileName(templatePath));
			Directory.CreateDirectory(Path.GetDirectoryName(tpl));
			File.Copy(templatePath, tpl, overwrite: true);
			t.Out = Path.Combine(t.Dir, "core", Path.GetFileName(targetPath));
			Directory.CreateDirectory(Path.GetDirectoryName(t.Out));
			if (File.Exists(targetPath))
			{
				File.Copy(targetPath, t.Out, overwrite: true);
				t.HadPrev = true;
				t.PrevSha = FileSha(t.Out);
			}
			List<(string Name, string File)> list = new List<(string, string)>();
			string text = Path.Combine(t.Dir, "children");
			Directory.CreateDirectory(text);
			foreach (var item3 in payload)
			{
				string item = item3.Name;
				byte[] item2 = item3.Bytes;
				string fileName = Path.GetFileName(item);
				string text2 = Path.Combine(text, fileName);
				File.WriteAllBytes(text2, item2);
				list.Add((item, text2));
			}
			return (MgCore core, string keys, CancellationToken ct) => core.WeaponsDlcRebuild(tpl, t.Out, keys, list, null, ct);
		}, syncPrepare: true);
	}

	public static Ticket? StartGunpackParse(string sourceDlc, string? name)
	{
		long num = (File.Exists(sourceDlc) ? new FileInfo(sourceDlc).Length : 0);
		if (num == 0L)
		{
			return null;
		}
		return Start("weapons.gunpack_parse", Path.GetFileName(sourceDlc), num, (Ticket t) =>
		{
			string src = Path.Combine(t.Dir, "in", Path.GetFileName(sourceDlc));
			Directory.CreateDirectory(Path.GetDirectoryName(src));
			File.Copy(sourceDlc, src, overwrite: true);
			t.OutDir = Path.Combine(t.Dir, "out");
			return (MgCore core, string keys, CancellationToken ct) => core.WeaponsGunpackParse(src, keys, name, t.OutDir, previews: true, ct);
		}, syncPrepare: true);
	}

	public static void FinishBytes(Ticket? t, byte[]? mgOut, string? mgError, long mgMs)
	{
		if (t == null)
		{
			return;
		}
		Track(t, t.Core.ContinueWith((Task<Outcome> c) =>
		{
			CompareArchives(t, c.Result, () =>
			{
				if (mgOut != null && mgOut.Length > 0)
				{
					string text = Path.Combine(t.Dir, "mg", t.Name);
					Directory.CreateDirectory(Path.GetDirectoryName(text));
					File.WriteAllBytes(text, mgOut);
					return text;
				}
				return (string?)null;
			}, mgError, mgMs);
		}, TaskScheduler.Default));
	}

	public static void FinishDlcRebuild(Ticket? t, string targetPath, string? mgError, long mgMs)
	{
		if (t == null)
		{
			return;
		}
		string mgCopy = null;
		if (mgError == null)
		{
			try
			{
				mgCopy = Path.Combine(t.Dir, "mg", Path.GetFileName(targetPath));
				Directory.CreateDirectory(Path.GetDirectoryName(mgCopy));
				File.Copy(targetPath, mgCopy, overwrite: true);
			}
			catch (Exception ex)
			{
				mgCopy = null;
				mgError = "copy: " + ex.GetType().Name;
			}
		}
		Track(t, t.Core.ContinueWith((Task<Outcome> c) =>
		{
			CompareArchives(t, c.Result, () => mgCopy, mgError, mgMs);
		}, TaskScheduler.Default));
	}

	public static void FinishGunpackParse(Ticket? t, GunpackParserService.ParseResult? mg, long mgMs)
	{
		if (t == null)
		{
			return;
		}
		GunpackSnapshot snap = null;
		string text = null;
		try
		{
			if (mg != null && mg.Success && mg.Info != null && mg.GunpackDir != null)
			{
				snap = GunpackSnapshot.OfMg(mg.Info, mg.GunpackDir);
			}
		}
		catch (Exception ex)
		{
			text = ex.GetType().Name + ": " + ex.Message;
		}
		string mgError;
		if (mg == null)
		{
			mgError = "null";
		}
		else
		{
			mgError = (mg.Success ? text : mg.Message);
		}
		Track(t, t.Core.ContinueWith((Task<Outcome> c) =>
		{
			CompareGunpack(t, c.Result, snap, mgError, mgMs);
		}, TaskScheduler.Default));
	}

	public static Task DrainAsync()
	{
		lock (Gate)
		{
			return Task.WhenAll(Running.ToArray());
		}
	}

	private static Ticket? Start(string op, string name, long bytes, Func<Ticket, CoreCall> prepare, bool syncPrepare = false)
	{
		try
		{
			if (OffReason() != null)
			{
				return null;
			}
			if (bytes > MaxInput)
			{
				Write(new WeaponsShadowRecord
				{
					Op = op,
					Name = name,
					Bytes = bytes,
					Result = "skipped",
					Key = "weapons.input_too_big"
				});
				return null;
			}
			string keys = KeysDir();
			if (keys == null)
			{
				Write(new WeaponsShadowRecord
				{
					Op = op,
					Name = name,
					Bytes = bytes,
					Result = "skipped",
					Key = "weapons.no_keys"
				});
				return null;
			}
			if (Interlocked.Increment(ref _pending) > 3)
			{
				Interlocked.Decrement(ref _pending);
				Write(new WeaponsShadowRecord
				{
					Op = op,
					Name = name,
					Bytes = bytes,
					Result = "skipped_busy"
				});
				return null;
			}
			Ticket t = new Ticket
			{
				Op = op,
				Name = name,
				Bytes = bytes
			};
			t.Dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
			if (syncPrepare)
			{
				CoreCall call;
				try
				{
					Directory.CreateDirectory(t.Dir);
					call = prepare(t);
				}
				catch (Exception ex)
				{
					Release(t);
					Cleanup(t);
					Write(new WeaponsShadowRecord
					{
						Op = op,
						Name = name,
						Bytes = bytes,
						Result = "skipped",
						Key = "weapons.prepare",
						Detail = ex.GetType().Name + ": " + ex.Message
					});
					return null;
				}
				t.Core = Task.Run(() => RunAsync(call, keys));
				return t;
			}
			t.Core = Task.Run(async () =>
			{
				CoreCall call2;
				try
				{
					Directory.CreateDirectory(t.Dir);
					call2 = prepare(t);
				}
				catch (Exception ex2)
				{
					return new Outcome
					{
						Result = "error",
						Key = "weapons.prepare",
						Detail = ex2.GetType().Name + ": " + ex2.Message
					};
				}
				return await RunAsync(call2, keys).ConfigureAwait(continueOnCapturedContext: false);
			});
			return t;
		}
		catch
		{
			return null;
		}
	}

	private static string? KeysDir()
	{
		if (_keysOverride != null)
		{
			return _keysOverride;
		}
		try
		{
			return GunSoundKeys.FindKeysDir();
		}
		catch
		{
			return null;
		}
	}

	private static async Task<Outcome> RunAsync(CoreCall call, string keys)
	{
		Outcome o = new Outcome();
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				o.Result = "core_unavailable";
				o.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				o.Detail = mgCoreLoadResult.Message;
				Trip(o.Key, mgCoreLoadResult.Message);
				return o;
			}
			o.Core = core;
			o.Version = CoreReduxDll.BuildOf(core);
			Stopwatch sw = Stopwatch.StartNew();
			MgCoreResult mgCoreResult;
			using (CancellationTokenSource cts = new CancellationTokenSource(Timeout))
			{
				try
				{
					mgCoreResult = await call(core, keys, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (OperationCanceledException)
				{
					o.Ms = sw.ElapsedMilliseconds;
					o.Result = "timeout";
					o.Key = "weapons.timeout";
					return o;
				}
			}
			o.Ms = sw.ElapsedMilliseconds;
			if (!mgCoreResult.Ok)
			{
				o.Result = "core_refused";
				o.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
				o.Detail = mgCoreResult.Error?.Message;
				return o;
			}
			o.Json = mgCoreResult.Result.Clone();
			return o;
		}
		catch (Exception ex2)
		{
			o.Result = "error";
			o.Key = "weapons.core_exception";
			o.Detail = ex2.GetType().Name + ": " + ex2.Message;
			return o;
		}
	}

	private static WeaponsShadowRecord Base(Ticket t, Outcome o, string? mgError, long mgMs)
	{
		return new WeaponsShadowRecord
		{
			Op = t.Op,
			Name = t.Name,
			Bytes = t.Bytes,
			CoreMs = o.Ms,
			MgMs = mgMs,
			CoreVersion = o.Version,
			Key = o.Key,
			Detail = o.Detail,
			MgError = mgError
		};
	}

	private static bool Refusals(WeaponsShadowRecord rec, Outcome o, bool mgOk)
	{
		if (!mgOk)
		{
			string result = o.Result;
			string result2;
			if (result == "core_refused")
			{
				result2 = "both_refused";
			}
			else
			{
				result2 = ((result != null) ? o.Result : "mg_failed");
			}
			rec.Result = result2;
			return true;
		}
		if (o.Result != null)
		{
			rec.Result = o.Result;
			return true;
		}
		return false;
	}

	private static void CompareArchives(Ticket t, Outcome o, Func<string?> mgFile, string? mgError, long mgMs)
	{
		WeaponsShadowRecord weaponsShadowRecord = Base(t, o, mgError, mgMs);
		try
		{
			string text = ((mgError == null) ? mgFile() : null);
			if (Refusals(weaponsShadowRecord, o, text != null && File.Exists(text)))
			{
				return;
			}
			string text2 = t.Out;
			if (!File.Exists(text2))
			{
				weaponsShadowRecord.Result = "error";
				weaponsShadowRecord.Key = "weapons.no_core_output";
				return;
			}
			List<RpfEntryDigest.Entry> mg = RpfEntryDigest.Of(text);
			List<RpfEntryDigest.Entry> list = RpfEntryDigest.Of(text2);
			RpfEntryDigest.Comparison comparison = RpfEntryDigest.Compare(mg, list);
			weaponsShadowRecord.Entries = comparison.Entries;
			weaponsShadowRecord.CoreEntries = list.Count;
			weaponsShadowRecord.FormNotes = comparison.FormNotes;
			weaponsShadowRecord.Result = (comparison.Equal ? "equal" : "diff");
			if (!comparison.Equal)
			{
				weaponsShadowRecord.Diffs = comparison.Diffs.Take(20).ToList();
				weaponsShadowRecord.Detail = comparison.Detail;
			}
			if (t.Op == "weapons.dlc_rebuild")
			{
				weaponsShadowRecord.Undo = Undo(t, o);
			}
		}
		catch (Exception ex)
		{
			weaponsShadowRecord.Result = "error";
			weaponsShadowRecord.Key = "weapons.compare";
			weaponsShadowRecord.Detail = ex.GetType().Name + ": " + ex.Message;
		}
		finally
		{
			Release(t);
			Cleanup(t);
			Write(weaponsShadowRecord);
		}
	}

	private static string Undo(Ticket t, Outcome o)
	{
		try
		{
			if (o.Core == null)
			{
				return "no_core";
			}
			string backup = ((o.Json.ValueKind == JsonValueKind.Object && o.Json.TryGetProperty("backup", out var value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null);
			MgCoreResult result = o.Core.WeaponsDlcUndo(t.Out, backup).GetAwaiter().GetResult();
			if (!result.Ok)
			{
				return "refused:" + (result.Error?.Key ?? $"code_{result.Code}");
			}
			if (!t.HadPrev)
			{
				return File.Exists(t.Out) ? "left_file" : "ok";
			}
			if (!File.Exists(t.Out))
			{
				return "missing";
			}
			return (FileSha(t.Out) == t.PrevSha) ? "ok" : "sha_differs";
		}
		catch (Exception ex)
		{
			return "error:" + ex.GetType().Name;
		}
	}

	private static void CompareGunpack(Ticket t, Outcome o, GunpackSnapshot? mg, string? mgError, long mgMs)
	{
		WeaponsShadowRecord weaponsShadowRecord = Base(t, o, mgError, mgMs);
		try
		{
			if (Refusals(weaponsShadowRecord, o, mg != null && mgError == null))
			{
				return;
			}
			GunpackSnapshot gunpackSnapshot = GunpackSnapshot.OfCore(o.Json, t.OutDir);
			List<string> diffs = new List<string>();
			List<string> lines = new List<string>();
			Cmp("weapons_rpf", mg.WeaponsRpf, gunpackSnapshot.WeaponsRpf);
			Cmp("counts", mg.Counts, gunpackSnapshot.Counts);
			Cmp("unrecognized", mg.Unrecognized, gunpackSnapshot.Unrecognized);
			Cmp("categories", string.Join("\n", mg.Categories), string.Join("\n", gunpackSnapshot.Categories));
			foreach (string item in mg.Zips.Keys.Union(gunpackSnapshot.Zips.Keys).OrderBy((string x) => x, StringComparer.Ordinal))
			{
				Cmp("zip:" + item, mg.Zips.GetValueOrDefault(item) ?? "-", gunpackSnapshot.Zips.GetValueOrDefault(item) ?? "-");
			}
			Cmp("previews", mg.Previews.ToString(), gunpackSnapshot.Previews.ToString());
			if (gunpackSnapshot.InvalidGlb.Count > 0)
			{
				diffs.Add("glb_invalid");
				lines.Add($"GLB ядра не по стандарту glTF ({gunpackSnapshot.InvalidGlb.Count}), читается без проверки: " + string.Join(", ", gunpackSnapshot.InvalidGlb.Take(2)));
			}
			if (gunpackSnapshot.BrokenGlb.Count > 0)
			{
				diffs.Add("glb_unreadable");
				lines.Add($"GLB ядра не читается ({gunpackSnapshot.BrokenGlb.Count}): " + string.Join(", ", gunpackSnapshot.BrokenGlb.Take(2)));
			}
			weaponsShadowRecord.Entries = mg.Files;
			weaponsShadowRecord.CoreEntries = gunpackSnapshot.Files;
			weaponsShadowRecord.Previews = gunpackSnapshot.Previews;
			weaponsShadowRecord.CompactGlb = gunpackSnapshot.Compact;
			weaponsShadowRecord.Result = ((diffs.Count == 0) ? "equal" : "diff");
			if (diffs.Count > 0)
			{
				weaponsShadowRecord.Diffs = diffs.Take(20).ToList();
				weaponsShadowRecord.Detail = string.Join("; ", lines.Take(4)) + ((lines.Count > 4) ? $"; ещё {lines.Count - 4}" : "");
			}
			void Cmp(string what, string a, string b)
			{
				if (!(a == b))
				{
					diffs.Add(what);
					lines.Add($"{what}: MG {Clip(a)} / ядро {Clip(b)}");
				}
			}
		}
		catch (Exception ex)
		{
			weaponsShadowRecord.Result = "error";
			weaponsShadowRecord.Key = "weapons.compare";
			weaponsShadowRecord.Detail = ex.GetType().Name + ": " + ex.Message;
		}
		finally
		{
			Release(t);
			Cleanup(t);
			Write(weaponsShadowRecord);
		}
	}

	private static string Clip(string s)
	{
		s = s.Replace('\n', '|');
		if (s.Length <= 120)
		{
			return s;
		}
		return s.Substring(0, 120) + "…";
	}

	private static List<(string Name, string File)> WriteFiles(string dir, string sub, IReadOnlyDictionary<string, byte[]> files)
	{
		List<(string, string)> list = new List<(string, string)>();
		string text = Path.Combine(dir, sub);
		Directory.CreateDirectory(text);
		int num = 0;
		foreach (var (text3, array2) in files)
		{
			if (!string.IsNullOrEmpty(text3) && array2 != null && array2.Length > 0)
			{
				string text4 = Path.Combine(text, num++.ToString("D4") + ".bin");
				File.WriteAllBytes(text4, array2);
				list.Add((text3, text4));
			}
		}
		return list;
	}

	internal static string FileSha(string path)
	{
		using FileStream source = File.OpenRead(path);
		return Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
	}

	private static void Track(Ticket t, Task task)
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

	private static void Release(Ticket t)
	{
		lock (Gate)
		{
			if (t.Released)
			{
				return;
			}
			t.Released = true;
		}
		Interlocked.Decrement(ref _pending);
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
				Console.WriteLine("[MgCore] weapons: тень оружия выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Cleanup(Ticket t)
	{
		try
		{
			if (t.Dir.Length > 0)
			{
				Directory.Delete(t.Dir, recursive: true);
			}
		}
		catch
		{
		}
	}

	private static void Write(WeaponsShadowRecord rec)
	{
		CoreShadowJournal.Weapons.Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null, string? keys = null)
	{
		lock (Gate)
		{
			_tripped = null;
		}
		Interlocked.Exchange(ref _pending, 0);
		_rootOverride = root;
		_keysOverride = keys;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromSeconds(60.0);
		MaxInput = 268435456L;
	}
}
