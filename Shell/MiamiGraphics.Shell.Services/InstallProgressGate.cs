using System;
using System.Collections.Generic;
using System.Threading;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

internal sealed class InstallProgressGate : IDisposable
{
	internal delegate void Sender(string key, string name, string phase, int percent, string? errorMessage, string? detailMessage);

	private sealed class Row
	{
		public string Name = string.Empty;

		public string Phase = string.Empty;

		public int Percent;

		public string? Detail;

		public long StepStartedMs;

		public long LastRealMs;

		public long LastSentMs;

		public bool HasSent;

		public bool Dirty;
	}

	private static readonly TimeSpan SilenceBeforeHeartbeat = TimeSpan.FromSeconds(2.0);

	private static readonly TimeSpan MinEmitInterval = TimeSpan.FromMilliseconds(250.0);

	private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(250.0);

	private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(1.0);

	private static readonly TimeSpan AbandonAfter = TimeSpan.FromMinutes(20.0);

	private static readonly TimeSpan TerminalCooldown = TimeSpan.FromSeconds(15.0);

	private readonly Dictionary<string, Row> _rows = new Dictionary<string, Row>(StringComparer.Ordinal);

	private readonly Dictionary<string, long> _terminatedAt = new Dictionary<string, long>(StringComparer.Ordinal);

	private readonly object _gate = new object();

	private readonly Sender _send;

	private readonly Timer _watchdog;

	private bool _disposed;

	private IDisposable? _quotaHold;

	private IDisposable? _quotaPending;

	public InstallProgressGate(Sender send)
	{
		_send = send;
		_watchdog = new Timer((object? _) =>
		{
			Tick();
		}, null, (int)TickInterval.TotalMilliseconds, (int)TickInterval.TotalMilliseconds);
	}

	private void SyncQuotaHold()
	{
		bool flag = false;
		bool flag2 = false;
		foreach (KeyValuePair<string, Row> row in _rows)
		{
			if (string.Equals(row.Value.Phase, "queued", StringComparison.OrdinalIgnoreCase))
			{
				flag2 = true;
			}
			else
			{
				flag = true;
			}
			if (flag & flag2)
			{
				break;
			}
		}
		if (flag)
		{
			if (_quotaHold == null)
			{
				_quotaHold = DataQuota.Hold("установка");
			}
		}
		else if (_quotaHold != null)
		{
			try
			{
				_quotaHold.Dispose();
			}
			catch
			{
			}
			_quotaHold = null;
		}
		if (flag | flag2)
		{
			if (_quotaPending == null)
			{
				_quotaPending = DataQuota.HoldPending("очередь установок");
			}
		}
		else if (_quotaPending != null)
		{
			try
			{
				_quotaPending.Dispose();
			}
			catch
			{
			}
			_quotaPending = null;
		}
	}

	public bool AnyLiveExcept(params string[] keys)
	{
		lock (_gate)
		{
			foreach (string key in _rows.Keys)
			{
				if (Array.IndexOf(keys, key) < 0)
				{
					return true;
				}
			}
		}
		return false;
	}

	private static long NowMs()
	{
		return Environment.TickCount64;
	}

	private static bool IsTerminal(string phase)
	{
		if (!string.Equals(phase, "done", StringComparison.OrdinalIgnoreCase) && !string.Equals(phase, "error", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(phase, "cancelled", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public int Admit(string key, string name, string phase, int percent, string? errorMessage, string? detailMessage)
	{
		if (key == null)
		{
			key = string.Empty;
		}
		if (phase == null)
		{
			phase = string.Empty;
		}
		bool flag = IsTerminal(phase);
		long num = NowMs();
		bool flag2 = true;
		int num2;
		lock (_gate)
		{
			if (flag)
			{
				_rows.Remove(key);
				_terminatedAt[key] = num;
				num2 = percent;
			}
			else
			{
				bool flag3 = percent <= 0 && (string.Equals(phase, "starting", StringComparison.OrdinalIgnoreCase) || string.Equals(phase, "queued", StringComparison.OrdinalIgnoreCase));
				if (_terminatedAt.TryGetValue(key, out var value))
				{
					if (!flag3 && (double)(num - value) < TerminalCooldown.TotalMilliseconds)
					{
						return -1;
					}
					_terminatedAt.Remove(key);
				}
				if (!_rows.TryGetValue(key, out Row value2))
				{
					value2 = new Row
					{
						StepStartedMs = num
					};
					_rows[key] = value2;
				}
				int num3 = ((percent < 0) ? value2.Percent : percent);
				if (num3 < value2.Percent)
				{
					num3 = value2.Percent;
				}
				bool flag4 = !string.Equals(value2.Phase, phase, StringComparison.Ordinal);
				bool flag5 = !string.Equals(value2.Detail, detailMessage, StringComparison.Ordinal);
				bool num4 = flag4 | flag5;
				bool flag6 = num4 || num3 != value2.Percent;
				value2.Name = name ?? string.Empty;
				value2.Phase = phase;
				value2.Percent = num3;
				value2.Detail = detailMessage;
				value2.LastRealMs = num;
				if (num4)
				{
					value2.StepStartedMs = num;
				}
				flag2 = (!value2.HasSent | flag4) || errorMessage != null || (flag6 && (double)(num - value2.LastSentMs) >= MinEmitInterval.TotalMilliseconds);
				if (flag2)
				{
					value2.HasSent = true;
					value2.LastSentMs = num;
					value2.Dirty = false;
				}
				else if (flag6)
				{
					value2.Dirty = true;
				}
				num2 = num3;
			}
			SyncQuotaHold();
		}
		if (flag2)
		{
			_send(key, name ?? string.Empty, phase, num2, errorMessage, detailMessage);
		}
		return num2;
	}

	private void Tick()
	{
		if (_disposed)
		{
			return;
		}
		long num = NowMs();
		lock (_gate)
		{
			if (_terminatedAt.Count > 0)
			{
				List<string> list = null;
				foreach (KeyValuePair<string, long> item in _terminatedAt)
				{
					if ((double)(num - item.Value) >= TerminalCooldown.TotalMilliseconds)
					{
						(list ?? (list = new List<string>())).Add(item.Key);
					}
				}
				if (list != null)
				{
					foreach (string item2 in list)
					{
						_terminatedAt.Remove(item2);
					}
				}
			}
			List<string> list2 = null;
			foreach (KeyValuePair<string, Row> row in _rows)
			{
				Row value = row.Value;
				long num2 = num - value.LastRealMs;
				if ((double)num2 > AbandonAfter.TotalMilliseconds)
				{
					(list2 ?? (list2 = new List<string>())).Add(row.Key);
				}
				else if (value.Dirty && (double)(num - value.LastSentMs) >= MinEmitInterval.TotalMilliseconds)
				{
					value.Dirty = false;
					value.HasSent = true;
					value.LastSentMs = num;
					try
					{
						_send(row.Key, value.Name, value.Phase, value.Percent, null, value.Detail);
					}
					catch (Exception)
					{
					}
				}
				else if (!((double)num2 < SilenceBeforeHeartbeat.TotalMilliseconds) && !string.Equals(value.Phase, "queued", StringComparison.OrdinalIgnoreCase) && !((double)(num - value.LastSentMs) < HeartbeatInterval.TotalMilliseconds))
				{
					value.LastSentMs = num;
					try
					{
						_send(row.Key, value.Name, value.Phase, value.Percent, null, WithElapsed(value.Detail ?? PhaseText(value.Phase), num - value.StepStartedMs));
					}
					catch (Exception)
					{
					}
				}
			}
			if (list2 == null)
			{
				return;
			}
			foreach (string item3 in list2)
			{
				_rows.Remove(item3);
			}
			SyncQuotaHold();
		}
	}

	private static string PhaseText(string phase)
	{
		return phase switch
		{
			"starting" => Loc.T("phase.starting"), 
			"downloading" => Loc.T("phase.downloading"), 
			"downloading_new" => Loc.T("phase.downloading"), 
			"downloading_pack" => Loc.T("phase.downloadingPack"), 
			"downloading_packs" => Loc.T("phase.downloadingPacks"), 
			"downloading_template" => Loc.T("phase.downloadingTemplate"), 
			"downloading_empty_template" => Loc.T("phase.downloadingTemplate"), 
			"verifying" => Loc.T("phase.verifying"), 
			"extracting" => Loc.T("phase.extracting"), 
			"computing_diff" => Loc.T("phase.computingDiff"), 
			"restoring_old_state" => Loc.T("phase.restoringOldState"), 
			"installing_new" => Loc.T("phase.installingNew"), 
			"applying_user_changes" => Loc.T("phase.applyingUserChanges"), 
			"injecting" => Loc.T("phase.injecting"), 
			"installing" => Loc.T("phase.installing"), 
			"registering" => Loc.T("phase.registering"), 
			"merging_guns" => Loc.T("phase.mergingGuns"), 
			"building_rpf" => Loc.T("phase.buildingRpf"), 
			"removing_from_dlc" => Loc.T("phase.removingFromDlc"), 
			"restoring" => Loc.T("phase.restoring"), 
			"preparing" => Loc.T("phase.preparing"), 
			"resolving_version" => Loc.T("phase.resolvingVersion"), 
			"updating_state" => Loc.T("phase.updatingState"), 
			"weaponmeta" => Loc.T("phase.weaponMeta"), 
			_ => Loc.T("phase.working"), 
		};
	}

	internal static string WithElapsed(string? detail, long elapsedMs)
	{
		TimeSpan timeSpan = TimeSpan.FromMilliseconds(Math.Max(0L, elapsedMs));
		string text = ((timeSpan.TotalHours >= 1.0) ? $"{(int)timeSpan.TotalHours}:{timeSpan.Minutes:00}:{timeSpan.Seconds:00}" : $"{timeSpan.Minutes}:{timeSpan.Seconds:00}");
		string text2 = (string.IsNullOrWhiteSpace(detail) ? Loc.T("phase.working") : detail.TrimEnd());
		if (!text2.EndsWith("...", StringComparison.Ordinal) && !text2.EndsWith("…", StringComparison.Ordinal))
		{
			return text2 + " - " + text;
		}
		return text2 + " " + text;
	}

	public void Dispose()
	{
		_disposed = true;
		try
		{
			_watchdog.Dispose();
		}
		catch
		{
		}
		lock (_gate)
		{
			_rows.Clear();
			_terminatedAt.Clear();
			SyncQuotaHold();
		}
	}
}
