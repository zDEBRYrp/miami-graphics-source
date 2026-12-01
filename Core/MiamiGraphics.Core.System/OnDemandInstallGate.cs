using System;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.System;

public sealed class OnDemandInstallGate
{
	public readonly record struct Attempt(bool Success, long DownloadedBytes, string? Error);

	public readonly record struct Outcome(bool Success, bool AlreadyInstalled, long DownloadedBytes, string? Error, bool Remembered);

	public const string LostAfterInstall = "the folder installed in this session no longer passes the launcher check (see the session log)";

	private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

	private readonly object _lock = new object();

	private string? _refusal;

	private bool _installedHere;

	public string? Refusal
	{
		get
		{
			lock (_lock)
			{
				return _refusal;
			}
		}
	}

	public async Task<Outcome> EnsureAsync(Func<bool> isInstalled, Func<CancellationToken, Task<Attempt>> install, Action<string>? onRefused = null, CancellationToken ct = default(CancellationToken))
	{
		Outcome? outcome = Quick(isInstalled, onRefused);
		if (outcome.HasValue)
		{
			return outcome.GetValueOrDefault();
		}
		await _gate.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			outcome = Quick(isInstalled, onRefused);
			if (outcome.HasValue)
			{
				return outcome.GetValueOrDefault();
			}
			Attempt attempt = await install(ct).ConfigureAwait(continueOnCapturedContext: false);
			if (attempt.Success)
			{
				lock (_lock)
				{
					_installedHere = true;
				}
				return new Outcome(Success: true, AlreadyInstalled: false, attempt.DownloadedBytes, null, Remembered: false);
			}
			if (attempt.DownloadedBytes > 0)
			{
				Remember(string.IsNullOrWhiteSpace(attempt.Error) ? "unknown error" : attempt.Error, onRefused);
			}
			return new Outcome(Success: false, AlreadyInstalled: false, attempt.DownloadedBytes, attempt.Error, Remembered: false);
		}
		finally
		{
			_gate.Release();
		}
	}

	private Outcome? Quick(Func<bool> isInstalled, Action<string>? onRefused)
	{
		if (isInstalled())
		{
			return new Outcome(Success: true, AlreadyInstalled: true, 0L, null, Remembered: false);
		}
		string refusal;
		bool flag;
		lock (_lock)
		{
			refusal = _refusal;
			flag = refusal == null && _installedHere;
		}
		if (flag)
		{
			Remember("the folder installed in this session no longer passes the launcher check (see the session log)", onRefused);
			refusal = Refusal;
		}
		if (refusal != null)
		{
			return new Outcome(Success: false, AlreadyInstalled: false, 0L, refusal, Remembered: true);
		}
		return null;
	}

	private void Remember(string why, Action<string>? onRefused)
	{
		bool flag;
		lock (_lock)
		{
			flag = _refusal == null;
			if (flag)
			{
				_refusal = why;
			}
		}
		if (flag)
		{
			onRefused?.Invoke(why);
		}
	}
}
