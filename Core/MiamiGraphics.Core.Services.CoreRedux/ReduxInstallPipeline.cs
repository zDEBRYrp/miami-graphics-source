using System;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class ReduxInstallPipeline
{
	public static async Task<ReduxInjectOutcome> RunAsync(CoreReduxRequest? coreRequest, CoreReduxResult? coreSkipped, Func<Task<string?>> prepareLegacy, Func<Task<(bool Ok, string? Error)>> legacyInject, Func<string> blockedMessage, Action<string>? log = null, Action<string, float>? coreProgress = null, CancellationToken ct = default(CancellationToken), Func<CoreReduxRequest, Action<string, float>?, CancellationToken, Task<CoreReduxResult>>? coreInstall = null)
	{
		CoreReduxResult core = coreSkipped;
		bool prepared = false;
		if ((object)coreRequest != null)
		{
			if (coreInstall == null)
			{
				coreInstall = CoreReduxInstaller.TryInstallAsync;
			}
			try
			{
				core = await coreInstall(coreRequest, coreProgress, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				CoreReduxSwitch.Trip("core.exception");
				core = new CoreReduxResult
				{
					Kind = CoreReduxKind.Blocked,
					Attempted = true,
					ReasonKey = "core.exception",
					Message = CoreReduxInstaller.Scrub("core.exception: " + ex2.GetType().Name + ": " + ex2.Message)
				};
			}
			if (core.Kind == CoreReduxKind.Installed)
			{
				Say(log, "[MgCore] redux: ядро поставило (" + core.Message + ")" + ((core.Warnings.Count > 0) ? ("; предупреждения: " + string.Join(", ", core.Warnings)) : ""));
				return new ReduxInjectOutcome(Ok: true, "core", null, core, LegacyPrepared: false);
			}
			if (core.Kind == CoreReduxKind.Blocked)
			{
				Say(log, "[MgCore] redux: отказ ядра, файл не в прежнем состоянии - поверх не пишем: " + core.Message);
				return new ReduxInjectOutcome(Ok: false, "core", blockedMessage(), core, LegacyPrepared: false);
			}
			Say(log, "[MgCore] redux: ядро не поставило, ставим прежним путём: " + core.ReasonKey + (string.IsNullOrEmpty(core.Message) ? "" : (" (" + core.Message + ")")));
			string text = await prepareLegacy().ConfigureAwait(continueOnCapturedContext: false);
			prepared = true;
			if (text != null)
			{
				return new ReduxInjectOutcome(Ok: false, "legacy", text, core, LegacyPrepared: true);
			}
		}
		var (flag, text2) = await legacyInject().ConfigureAwait(continueOnCapturedContext: false);
		return new ReduxInjectOutcome(flag, "legacy", flag ? null : text2, core, prepared);
	}

	public static bool NeedsQuotaCheck(long? alreadyCheckedBytes, long needBytes)
	{
		if (alreadyCheckedBytes.HasValue)
		{
			long valueOrDefault = alreadyCheckedBytes.GetValueOrDefault();
			return valueOrDefault < needBytes;
		}
		return true;
	}

	private static void Say(Action<string>? log, string line)
	{
		try
		{
			Console.WriteLine(line);
		}
		catch
		{
		}
		try
		{
			log?.Invoke(line);
		}
		catch
		{
		}
	}
}
