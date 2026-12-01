using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.GunSounds;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class FxInstallCore : IDisposable
{
	public sealed class FxInstallUndoFailed : Exception
	{
		public FxInstallUndoFailed()
			: base("откат записи ядра не вышел")
		{
		}
	}

	private sealed class SyncProgress(Action<MgCoreProgress> on) : IMgCoreBlockingProgress, IProgress<MgCoreProgress>
	{
		public void Report(MgCoreProgress value)
		{
			on(value);
		}
	}

	public const string Op = "rpf.apply";

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static Func<string?> _keys = DefaultKeys;

	internal static Action<MgCoreProgress>? ProgressForTests;

	internal static string? LastUndoError;

	private readonly MgCore _core;

	private readonly string _rpf;

	private readonly string _work;

	private readonly Stopwatch _sw;

	private bool _done;

	public string Journal => JournalFor(_rpf);

	public JsonElement Report { get; private set; }

	public static string JournalFor(string updateRpf)
	{
		return Path.Combine(TracerOwnCore.StateDirFor(updateRpf), Path.GetFileName(updateRpf).ToLowerInvariant() + ".fxinstall.undo");
	}

	private FxInstallCore(MgCore core, string rpf, string work, Stopwatch sw)
	{
		_core = core;
		_rpf = rpf;
		_work = work;
		_sw = sw;
	}

	public static string? RecoverPending(string updateRpf)
	{
		string text = JournalFor(updateRpf);
		if (File.Exists(text + ".ok"))
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
				File.Delete(text + ".ok");
			}
			catch
			{
			}
			return "nothing";
		}
		if (!File.Exists(text))
		{
			return "nothing";
		}
		try
		{
			MgCore core = _load().Core;
			if (core == null)
			{
				return null;
			}
			if (!core.RpfUndo(updateRpf, text).GetAwaiter().GetResult()
				.Ok && !core.RpfRecover(updateRpf, text).GetAwaiter().GetResult()
				.Ok)
			{
				return null;
			}
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
			return "rolled_back";
		}
		catch
		{
			return null;
		}
	}

	public static FxInstallCore? TryWrite(string updateRpf, IReadOnlyList<KeyValuePair<string, byte[]>> files, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			if (!CorePrimary.On("fx_install"))
			{
				return null;
			}
		}
		catch
		{
			return null;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string text = "error";
		string text2 = "fx.install_exception";
		string coreMessage = null;
		string text3 = Path.Combine(Path.GetTempPath(), "mg_fxinstall_" + Guid.NewGuid().ToString("N").Substring(0, 12));
		MgCore mgCore = null;
		string text4 = JournalFor(updateRpf);
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				text = "unavailable";
				text2 = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				coreMessage = mgCoreLoadResult.Message;
				return null;
			}
			mgCore = core;
			if (RecoverPending(updateRpf) == null)
			{
				text = "refused";
				text2 = "fx.install_recover";
				return null;
			}
			if (!RpfUndoLog.RecoverPending(updateRpf) && File.Exists(updateRpf + ".undo"))
			{
				text = "refused";
				text2 = "fx.install_csharp_journal";
				return null;
			}
			Directory.CreateDirectory(text3);
			Directory.CreateDirectory(Path.GetDirectoryName(text4));
			List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
			int num = 0;
			foreach (var (text6, array2) in files)
			{
				string text7 = Path.Combine(text3, num++.ToString("D4") + ".bin");
				File.WriteAllBytes(text7, array2);
				list.Add(new Dictionary<string, object>
				{
					["op"] = "add",
					["path"] = text6.Replace('\\', '/').TrimStart('/'),
					["payload"] = new Dictionary<string, object> { ["file"] = text7 },
					["sha256"] = Convert.ToHexString(SHA256.HashData(array2)).ToLowerInvariant()
				});
			}
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["rpf"] = updateRpf,
				["journal"] = text4,
				["plan"] = new Dictionary<string, object> { ["ops"] = list },
				["name"] = "update.rpf"
			};
			string text8 = _keys();
			if (text8 != null)
			{
				dictionary["keys"] = text8;
			}
			Action<MgCoreProgress> progressForTests = ProgressForTests;
			SyncProgress progress = ((progressForTests != null) ? new SyncProgress(progressForTests) : null);
			MgCoreResult mgCoreResult;
			try
			{
				mgCoreResult = mgCore.RunAsync("rpf.apply", dictionary, progress, ct).GetAwaiter().GetResult();
			}
			catch (OperationCanceledException)
			{
				mgCoreResult = MgCoreResult.Failure(100, "fx.install_cancelled", "отмена");
			}
			if (!mgCoreResult.Ok)
			{
				text = "refused";
				text2 = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
				coreMessage = mgCoreResult.Error?.Message;
				if (!Recover(mgCore, updateRpf, text4))
				{
					text2 += "+recover_failed";
					throw new FxInstallUndoFailed();
				}
				return null;
			}
			FxInstallCore result = new FxInstallCore(mgCore, updateRpf, text3, stopwatch)
			{
				Report = mgCoreResult.Result.Clone()
			};
			text3 = "";
			text = "";
			return result;
		}
		catch (FxInstallUndoFailed)
		{
			throw;
		}
		catch (Exception ex2)
		{
			text = "error";
			text2 = "fx.install_exception";
			coreMessage = ex2.GetType().Name;
			if (mgCore != null)
			{
				Recover(mgCore, updateRpf, text4);
			}
			return null;
		}
		finally
		{
			if (text3.Length > 0)
			{
				try
				{
					Directory.Delete(text3, recursive: true);
				}
				catch
				{
				}
			}
			if (text.Length > 0)
			{
				CorePrimary.Log("fx_install", "rpf.apply", text, text2, stopwatch.ElapsedMilliseconds, null, coreMessage);
			}
		}
	}

	public void Commit()
	{
		if (!_done)
		{
			_done = true;
			CoreJournalRecovery.Confirm(Journal);
			Cleanup();
			CorePrimary.Log("fx_install", "rpf.apply", "core", null, _sw.ElapsedMilliseconds);
		}
	}

	public bool Rollback(string key = "fx.install_verify", string? detail = null)
	{
		if (_done)
		{
			return true;
		}
		_done = true;
		bool flag = Undo(_core, _rpf, Journal);
		Cleanup();
		CorePrimary.Log("fx_install", "rpf.apply", "refused", flag ? key : (key + "+undo_failed"), _sw.ElapsedMilliseconds, null, detail);
		return flag;
	}

	public void Dispose()
	{
		if (!_done)
		{
			Rollback("fx.install_aborted");
		}
	}

	private void Cleanup()
	{
		try
		{
			if (Directory.Exists(_work))
			{
				Directory.Delete(_work, recursive: true);
			}
		}
		catch
		{
		}
	}

	private static bool Undo(MgCore core, string rpf, string journal)
	{
		if (!File.Exists(journal))
		{
			return true;
		}
		try
		{
			MgCoreResult result = core.RpfUndo(rpf, journal).GetAwaiter().GetResult();
			if (!result.Ok)
			{
				LastUndoError = result.Error?.Key;
				MgCoreResult result2 = core.RpfRecover(rpf, journal).GetAwaiter().GetResult();
				if (!result2.Ok)
				{
					LastUndoError = LastUndoError + " / recover " + result2.Error?.Key;
					return false;
				}
			}
			try
			{
				File.Delete(journal);
			}
			catch
			{
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static bool Recover(MgCore core, string rpf, string journal)
	{
		if (!File.Exists(journal))
		{
			return true;
		}
		try
		{
			MgCoreResult result = core.RpfRecover(rpf, journal).GetAwaiter().GetResult();
			if (!result.Ok)
			{
				LastUndoError = "recover " + result.Error?.Key;
				return false;
			}
			try
			{
				File.Delete(journal);
			}
			catch
			{
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static string? DefaultKeys()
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

	internal static void ResetForTests(Func<MgCoreLoadResult>? load = null, Func<string?>? keys = null)
	{
		ProgressForTests = null;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		_keys = keys ?? new Func<string>(DefaultKeys);
	}
}
