using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.Fx;
using MiamiGraphics.Core.Services.TracerPreview;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public static class TracerOwnService
{
	public sealed class CoreJournal
	{
		public string Path { get; set; } = "";

		public string Op { get; set; } = "";

		public string SystemSha { get; set; } = "";

		public List<TracerLodGate.ByteEdit> Edits { get; set; } = new List<TracerLodGate.ByteEdit>();

		public List<string> Effects { get; set; } = new List<string>();
	}

	public sealed class State
	{
		public string? Mode { get; set; }

		public long At { get; set; }

		public List<CoreJournal> Journal { get; set; } = new List<CoreJournal>();
	}

	public sealed record LiveCore(string Path, string Kind, byte[] Bytes);

	public sealed record CoreProbe(string Path, string Kind, string Tracer, bool Ours, bool CanClose);

	public sealed record Probe(bool Found, string Mode, bool Ours, bool CanClose, IReadOnlyList<CoreProbe> Cores, bool Readable = true);

	public sealed class Result
	{
		public bool Success { get; init; }

		public string ErrorMessage { get; init; } = "";

		public int Written { get; init; }

		public List<string> Skipped { get; init; } = new List<string>();

		public State State { get; init; } = new State();
	}

	public sealed record StagedCore(LiveCore Core, string File, bool Changed);

	public sealed record Staging(List<StagedCore> Cores, List<CoreJournal> Journal, List<string> Skipped, bool Reverted);

	public const string ModeAll = "all";

	public const string ModeOthers = "others";

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public static State Load(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				State state = JsonSerializer.Deserialize<State>(File.ReadAllText(path));
				if (state != null)
				{
					State state2 = state;
					if (state2.Journal == null)
					{
						List<CoreJournal> list = (state2.Journal = new List<CoreJournal>());
					}
					string mode = state.Mode;
					if ((!(mode == "all") && !(mode == "others")) || 1 == 0)
					{
						state.Mode = null;
					}
					return state;
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[TracerOwn] состояние не прочитано: " + ex.Message);
		}
		return new State();
	}

	public static void Save(string path, State st)
	{
		if (st.Mode == null && st.Journal.Count == 0)
		{
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
				return;
			}
			catch
			{
				return;
			}
		}
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string text = path + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(st, Json));
		File.Move(text, path, overwrite: true);
	}

	public static List<LiveCore> ReadLiveCores(string updateRpf)
	{
		List<LiveCore> list = new List<LiveCore>();
		Dictionary<string, byte[]> dictionary = PatchCustomizationSupport.ExtractManyFromArchive(updateRpf, LiveFxWorkspace.CorePaths);
		string[] corePaths = LiveFxWorkspace.CorePaths;
		foreach (string text in corePaths)
		{
			if (dictionary.TryGetValue(text, out var value) && value.Length != 0)
			{
				list.Add(new LiveCore(text, FxLiveBase.KindOf(text), value));
			}
		}
		byte[] array = PatchCustomizationSupport.TryExtractLiveFileBytes(updateRpf, "content.xml");
		if (array != null && array.Length > 0)
		{
			HashSet<string> hashSet = new HashSet<string>(TracerCoreResolver.QualityArchives.Select(FxLiveBase.Norm), StringComparer.OrdinalIgnoreCase);
			foreach (string item in HitFxGraftService.OverlayCoreCandidates(array, LiveFxWorkspace.PlainEntries(updateRpf)))
			{
				if (!hashSet.Contains(FxLiveBase.Norm(item)))
				{
					byte[] array2 = PatchCustomizationSupport.TryExtractLiveFileBytes(updateRpf, item + "/core.ypt");
					if (array2 != null && array2.Length > 0)
					{
						list.Add(new LiveCore(FxLiveBase.Norm(item) + "/core.ypt", "overlay", array2));
					}
				}
			}
		}
		return list;
	}

	public static T? Active<T>(IReadOnlyList<T> cores, Func<T, string> kindOf, int quality) where T : class
	{
		T val = cores.FirstOrDefault((T c) => kindOf(c) == "overlay");
		if (val != null)
		{
			return val;
		}
		string kind;
		if (quality <= 0)
		{
			kind = "lo";
		}
		else
		{
			kind = ((quality >= 2) ? "hi" : "ptfx");
		}
		return cores.FirstOrDefault((T c) => kindOf(c) == kind) ?? cores.FirstOrDefault((T c) => kindOf(c) == "ptfx");
	}

	public static Probe Detect(string updateRpf, int quality, State st)
	{
		List<LiveCore> list = ReadLiveCores(updateRpf);
		if (list.Count == 0 && LiveFxWorkspace.PlainEntries(updateRpf).Count == 0)
		{
			Console.WriteLine("[TracerOwn] update.rpf не открылся - ядра не проверены");
			return new Probe(Found: false, "unknown", Ours: false, CanClose: false, Array.Empty<CoreProbe>(), Readable: false);
		}
		List<CoreProbe> list2 = new List<CoreProbe>();
		foreach (LiveCore item in list)
		{
			string tracer = "unknown";
			bool canClose = false;
			try
			{
				TracerLodGate.TracerKind tracerKind = TracerLodGate.Classify(item.Bytes);
				tracer = ModeOf(tracerKind);
				canClose = tracerKind switch
				{
					TracerLodGate.TracerKind.Normal => TracerLodGate.CanClose(item.Bytes), 
					TracerLodGate.TracerKind.EnemyOnly => true, 
					_ => false, 
				};
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[TracerOwn] {item.Path}: не разобрался ({ex.Message})");
			}
			list2.Add(new CoreProbe(item.Path, item.Kind, tracer, IsOurs(st, item), canClose));
		}
		CoreProbe coreProbe = Active(list2, (CoreProbe p) => p.Kind, quality);
		if (!(coreProbe == null))
		{
			return new Probe(Found: true, coreProbe.Tracer, coreProbe.Ours, coreProbe.CanClose, list2);
		}
		return new Probe(Found: false, "unknown", Ours: false, CanClose: false, list2);
	}

	private static string ModeOf(TracerLodGate.TracerKind k)
	{
		return k switch
		{
			TracerLodGate.TracerKind.EnemyOnly => "others", 
			TracerLodGate.TracerKind.Normal => "all", 
			TracerLodGate.TracerKind.None => "none", 
			_ => "unknown", 
		};
	}

	private static bool IsOurs(State st, LiveCore c)
	{
		CoreJournal coreJournal = st.Journal.FirstOrDefault((CoreJournal x) => string.Equals(x.Path, c.Path, StringComparison.OrdinalIgnoreCase));
		if (coreJournal == null || coreJournal.Edits.Count == 0)
		{
			return false;
		}
		try
		{
			return TracerLodGate.JournalMatches(c.Bytes, coreJournal.Edits);
		}
		catch
		{
			return false;
		}
	}

	public static Staging Stage(IReadOnlyList<LiveCore> cores, string? mode, State st, string dir)
	{
		List<StagedCore> list = new List<StagedCore>();
		List<CoreJournal> list2 = new List<CoreJournal>();
		List<string> list3 = new List<string>();
		bool reverted = false;
		foreach (LiveCore c in cores)
		{
			string text = Path.Combine(dir, RpfDiffEngine.DiskSafePath(c.Path).Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			File.WriteAllBytes(text, c.Bytes);
			CoreJournal coreJournal = st.Journal.FirstOrDefault((CoreJournal x) => string.Equals(x.Path, c.Path, StringComparison.OrdinalIgnoreCase));
			bool flag = false;
			if (coreJournal != null && TracerLodGate.Revert(text, coreJournal.Edits))
			{
				reverted = true;
				flag = true;
				Console.WriteLine($"[TracerOwn] {c.Path}: откат прошлой правки ({coreJournal.Op})");
			}
			if (mode != null)
			{
				string op = ((mode == "all") ? "open" : "close");
				TracerLodGate.GateChange gateChange = ((mode == "all") ? TracerLodGate.OpenJournaled(text) : TracerLodGate.Close(text));
				if (gateChange.Edits.Count > 0)
				{
					list2.Add(new CoreJournal
					{
						Path = c.Path,
						Op = op,
						SystemSha = gateChange.SystemSha,
						Edits = gateChange.Edits,
						Effects = gateChange.Effects
					});
				}
				TracerLodGate.TracerKind tracerKind = TracerLodGate.Classify(File.ReadAllBytes(text));
				if (ModeOf(tracerKind) != mode)
				{
					list3.Add($"{c.Path}: {tracerKind}");
				}
			}
			byte[] array = File.ReadAllBytes(text);
			bool flag2 = !array.AsSpan().SequenceEqual(c.Bytes);
			if ((flag2 & flag) && TracerLodGate.ContentSha(array) == TracerLodGate.ContentSha(c.Bytes))
			{
				flag2 = false;
			}
			list.Add(new StagedCore(c, text, flag2));
		}
		return new Staging(list, list2, list3, reverted);
	}

	public static Result Apply(string gtaRoot, string? mode, State st)
	{
		bool flag;
		switch (mode)
		{
		case null:
		case "all":
		case "others":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.generic", ("message", "mode " + mode)),
				State = st
			};
		}
		string text = FxLiveBase.ResolveUpdateRpf(gtaRoot);
		if (!File.Exists(text))
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.updateRpfNotFound"),
				State = st
			};
		}
		List<LiveCore> list = ReadLiveCores(text);
		if (list.Count == 0)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.tracerOwn.noCores"),
				State = st
			};
		}
		string text2 = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "tracer_own_" + Guid.NewGuid().ToString("N"));
		string text3 = Path.Combine(text2, "patch_files");
		Directory.CreateDirectory(text3);
		int num = 0;
		try
		{
			Staging staging = Stage(list, mode, st, text3);
			List<CoreJournal> journal = staging.Journal;
			List<string> skipped = staging.Skipped;
			List<KeyValuePair<string, byte[]>> list2 = PlanWrites(staging);
			num = list2.Count;
			if (list2.Count > 0)
			{
				string text4 = WriteInPlace(text, list2, staging);
				if (text4 != null)
				{
					return new Result
					{
						Success = false,
						ErrorMessage = text4,
						State = st
					};
				}
			}
			State state = new State
			{
				Mode = mode,
				At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
				Journal = journal
			};
			Console.WriteLine($"[TracerOwn] выбор {mode ?? "как в редуксе"}: ядер записано {num}, правок {journal.Count}" + ((skipped.Count > 0) ? (", не вышло: " + string.Join("; ", skipped)) : ""));
			return new Result
			{
				Success = true,
				Written = num,
				Skipped = skipped,
				State = state
			};
		}
		catch (Exception ex)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = ex.Message,
				State = st
			};
		}
		finally
		{
			try
			{
				Directory.Delete(text2, recursive: true);
			}
			catch
			{
			}
		}
	}

	internal static List<KeyValuePair<string, byte[]>> PlanWrites(Staging staging)
	{
		return (from s in staging.Cores
			where s.Changed
			select new KeyValuePair<string, byte[]>(s.Core.Path, File.ReadAllBytes(s.File))).ToList();
	}

	internal static string? WriteInPlace(string updateRpf, IReadOnlyList<KeyValuePair<string, byte[]>> files, Staging staging)
	{
		RpfUndoLog rpfUndoLog;
		try
		{
			rpfUndoLog = RpfUndoLog.Begin(updateRpf);
		}
		catch (Exception ex)
		{
			Console.WriteLine("[TracerOwn] журнал отката не начат: " + ex.Message);
			return Loc.T("error.fx.writeFailed", ("message", ex.Message));
		}
		string text = null;
		try
		{
			if (PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpf, files, out int _, out List<string> skippedPaths))
			{
				text = ((skippedPaths.Count <= 0) ? TracerOwnCore.Mismatch(updateRpf, staging) : string.Join(", ", skippedPaths));
			}
			else
			{
				text = "ArchiveFix";
			}
		}
		catch (Exception ex2)
		{
			text = ex2.Message;
		}
		if (text == null)
		{
			rpfUndoLog.Commit();
			return null;
		}
		try
		{
			rpfUndoLog.Rollback();
		}
		catch (Exception ex3)
		{
			Console.WriteLine("[TracerOwn] откат не удался: " + ex3.Message);
			return Loc.T("error.fx.rollbackFailed");
		}
		Console.WriteLine("[TracerOwn] запись не прошла, откачено: " + text);
		return Loc.T("error.fx.writeFailed", ("message", text));
	}
}
