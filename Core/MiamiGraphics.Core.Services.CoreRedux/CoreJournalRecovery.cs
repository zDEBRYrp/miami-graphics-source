using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class CoreJournalRecovery
{
	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	public const string ConfirmedSuffix = ".ok";

	internal static void ResetForTests(Func<MgCoreLoadResult>? load = null)
	{
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
	}

	public static void Confirm(string journal)
	{
		try
		{
			if (File.Exists(journal))
			{
				File.Delete(journal);
			}
		}
		catch
		{
			try
			{
				File.WriteAllText(journal + ".ok", DateTime.UtcNow.ToString("O"));
			}
			catch
			{
			}
		}
	}

	public static bool Pending(string updateRpf)
	{
		if (!InstallPending(updateRpf) && !Unconfirmed(TracerOwnCore.JournalFor(updateRpf)) && !Unconfirmed(FxInstallCore.JournalFor(updateRpf)) && !Unconfirmed(MinimapApplyCore.JournalFor(updateRpf)))
		{
			return Unconfirmed(TailInPlaceCore.JournalFor(updateRpf));
		}
		return true;
	}

	private static bool Unconfirmed(string journal)
	{
		if (File.Exists(journal))
		{
			return !File.Exists(journal + ".ok");
		}
		return false;
	}

	private static bool InstallPending(string updateRpf)
	{
		if (!CoreReduxState.HasLeftovers(updateRpf))
		{
			return File.Exists(CoreReduxState.JournalFor(updateRpf));
		}
		return true;
	}

	public static IReadOnlyList<string> Run(string updateRpf)
	{
		List<string> list = new List<string>();
		try
		{
			if (!File.Exists(updateRpf) || !Pending(updateRpf))
			{
				return list;
			}
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				list.Add("журналы ядра не откачены: ядро не загрузилось (" + CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason) + "), оставлены до следующего запуска");
				return list;
			}
			string fullPath = Path.GetFullPath(updateRpf);
			if (InstallPending(fullPath))
			{
				try
				{
					MgCoreResult result = core.RunAsync("install.recover", new Dictionary<string, object>
					{
						["rpf"] = fullPath,
						["undo"] = Path.GetFullPath(CoreReduxState.JournalFor(fullPath))
					}).GetAwaiter().GetResult();
					if (!result.Ok)
					{
						list.Add("установка ядром: install.recover не прошёл (" + (result.Error?.Key ?? ("core.code_" + result.Code)) + ")");
					}
					else
					{
						string text = Outcome(result.Result);
						if (text != null && text != "nothing")
						{
							list.Add("установка ядром: оборванное изменение доведено (" + text + ")");
						}
					}
				}
				catch (Exception ex)
				{
					list.Add("установка ядром: install.recover упал (" + ex.GetType().Name + ")");
				}
			}
			(string, string)[] array = new (string, string)[4]
			{
				("выбор трейсеров ядром", TracerOwnCore.JournalFor(fullPath)),
				("запись «Мастерской эффектов» ядром", FxInstallCore.JournalFor(fullPath)),
				("«Применить» миникарты ядром", MinimapApplyCore.JournalFor(fullPath)),
				("фича на месте ядром (дым, трейсеры)", TailInPlaceCore.JournalFor(fullPath))
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (text2, text3) = array[i];
				if (File.Exists(text3 + ".ok"))
				{
					try
					{
						if (File.Exists(text3))
						{
							File.Delete(text3);
						}
						File.Delete(text3 + ".ok");
					}
					catch
					{
					}
				}
				else if (File.Exists(text3))
				{
					string text4 = ((text3 == MinimapApplyCore.JournalFor(fullPath)) ? MinimapApplyCore.Undo(core, fullPath, text3) : RollBack(core, fullPath, text3));
					list.Add((text4 == null) ? (text2 + ": файл возвращён по журналу ядра после прерванной записи") : (text2 + ": журнал ядра не применён (" + text4 + "), оставлен"));
				}
			}
		}
		catch (Exception ex2)
		{
			list.Add("откат журналов ядра упал (" + ex2.GetType().Name + ")");
		}
		return list;
	}

	public static string? RollBack(MgCore core, string rpf, string journal)
	{
		if (!File.Exists(journal))
		{
			return null;
		}
		string text;
		try
		{
			MgCoreResult result = core.RpfUndo(rpf, journal).GetAwaiter().GetResult();
			if (result.Ok)
			{
				text = null;
			}
			else
			{
				MgCoreResult result2 = core.RpfRecover(rpf, journal).GetAwaiter().GetResult();
				text = (result2.Ok ? null : ((result.Error?.Key ?? "undo") + " / " + (result2.Error?.Key ?? "recover")));
			}
		}
		catch (Exception ex)
		{
			text = ex.GetType().Name;
		}
		if (text == null)
		{
			try
			{
				File.Delete(journal);
			}
			catch
			{
			}
		}
		return text;
	}

	private static string? Outcome(JsonElement res)
	{
		if (res.ValueKind != JsonValueKind.Object || !res.TryGetProperty("outcome", out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}
}
